using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Fanganronpa.Core;
using Fanganronpa.Core.Llm;
using Fanganronpa.Data;

namespace Fanganronpa.Tests;

/// <summary>
/// Verifica il loop dei turni <b>senza rete</b>: niente server Rizzo-Flow, niente modello,
/// niente chiavi. Il loop riceve due funzioni, e qui gliene passiamo due finte e
/// deterministiche.
///
/// <para>Le cose che contano: che nessuno finisca in una stanza dove non poteva andare,
/// che un incontro lo ricordino <b>solo</b> i presenti, e che un guasto del modello non
/// faccia saltare il turno a tutti.</para>
/// </summary>
public static class LoopChecks
{
    private static int _failures;

    private static void Check(bool ok, string what)
    {
        if (ok) return;
        GD.Print($"!! FALLITO: {what}");
        _failures++;
    }

    public static int Run()
    {
        _failures = 0;
        GD.Print("== Loop dei turni (offline)");

        var pkg = PackageLoader.ScanPackages().FirstOrDefault(p => p.Id == "dr-thh");
        if (pkg == null) { GD.Print("   (pacchetto dr-thh assente, salto)"); return 0; }

        CheckMovement(pkg);
        CheckUnreachable(pkg);
        CheckEncounters(pkg);
        CheckFollow(pkg);
        CheckCloudFailure(pkg);
        CheckWhisper(pkg);
        CheckStillTurns(pkg);
        CheckRegistroVivo(pkg);
        CheckBattute(pkg);
        CheckRizzoBudget(pkg);
        CheckOptionIds(pkg);
        CheckTettoOpzioni();
        CheckAfterThoughts(pkg);
        CheckAnnuncio(pkg);
        CheckOrario(pkg);
        CheckRegistro(pkg);

        GD.Print(_failures == 0 ? "   loop: tutto ok" : $"   loop: {_failures} problemi");
        return _failures;
    }

    /// <summary>
    /// Un annuncio arriva a tutti i vivi e <b>solo</b> a loro, e la partita si apre da
    /// sola con le regole. Il morto è il caso che conta: se ricordasse un annuncio
    /// successivo alla propria morte, al processo avrebbe un alibi che nessuno gli ha
    /// dato, e l'errore non si vedrebbe da nessuna parte.
    /// </summary>
    private static void CheckAnnuncio(CharacterPackage pkg)
    {
        var s = NewSession(pkg);

        var apertura = s.LastThought;
        Check(apertura != null && apertura.IsAnnouncement,
            "la partita si apre con un annuncio");
        Check(apertura?.Speaker == "Monokuma", "e a parlare è Monokuma");
        Check(s.Participants.All(p =>
                s.Memory.For(p.Character.Id).Facts.Any(f => f.Kind == FactKind.Regola)),
            "le regole sono nella memoria di tutti");

        var morto = s.Participants[0];
        var vivo = s.Participants[1];
        morto.Alive = false;

        s.Announce("Puhuhuhu! Qualcuno ha trovato qualcosa.");

        Check(s.Memory.For(vivo.Character.Id).Facts.Any(f => f.Kind == FactKind.Annuncio),
            "chi è vivo sente l'annuncio");
        Check(!s.Memory.For(morto.Character.Id).Facts.Any(f => f.Kind == FactKind.Annuncio),
            "chi è morto no");
        Check(s.ThoughtLog[^1].IsAnnouncement && s.ThoughtLog[^1].Who == null,
            "e l'annuncio finisce nella cronaca senza un partecipante che lo dica");
    }

    /// <summary>
    /// L'orologio e i due annunci a tempo. Il turno 1 è mezzogiorno e ogni turno è un'ora;
    /// alle 22:00 e alle 07:00 il preside parla a tutti. È un annuncio normale: cronaca e
    /// memoria, come quelli mandati a mano.
    /// </summary>
    private static void CheckOrario(CharacterPackage pkg)
    {
        var s = NewSession(pkg);

        Check(s.ClockHour == 12, "la partita comincia alle 12:00");
        s.Turn = 11;
        Check(s.ClockHour == 22, "l'undicesimo turno è le 22:00");

        int prima = s.ThoughtLog.Count;
        s.AnnounceClock();
        Check(s.ThoughtLog.Count == prima + 1
              && s.ThoughtLog[^1].IsAnnouncement
              && s.ThoughtLog[^1].Text == Monokuma.Nightfall,
            "alle 22:00 Monokuma manda tutti a dormire");
        Check(s.Memory.For(s.Participants[0].Character.Id).Facts.Any(f =>
                  f.Kind == FactKind.Annuncio && f.Text.Contains("22:00")),
            "e l'annuncio entra nella memoria di tutti");

        s.Turn = 20;
        Check(s.ClockHour == 7, "il ventesimo turno è le 07:00");
        s.AnnounceClock();
        Check(s.ThoughtLog[^1].Text == Monokuma.Morning, "alle 07:00 dà il buongiorno");

        s.Turn = 10;
        int dopo = s.ThoughtLog.Count;
        s.AnnounceClock();
        Check(s.ThoughtLog.Count == dopo, "alle altre ore non annuncia niente");

        s.QueueFree();
    }

    /// <summary>
    /// I due registri su file. Quello che conta: che la cronaca abbia le battute, gli
    /// annunci e i pensieri (marcati, perche' un pensiero non lo sente nessuno) e che ogni
    /// riga del dettaglio sia JSON valido anche quando ci finisce dentro un corpo non-JSON.
    /// </summary>
    private static void CheckRegistro(CharacterPackage pkg)
    {
        GameLog.Enabled = true;
        string dettaglio, cronaca;

        try
        {
            var s = NewSession(pkg);          // apre i file e scrive l'annuncio d'apertura
            dettaglio = GameLog.DetailPath;
            cronaca = GameLog.StoryPath;

            if (dettaglio.Length == 0) { Check(false, "il registro si apre"); return; }

            var a = s.Participants[0].Character;
            var b = s.Participants[1].Character;

            var loop = new TurnLoop(s, Thinker("PENSIERO-SEGRETO"),
                Decider(_ => new() { ["azione"] = "perquisisci" }), new Random(9));
            loop.RunTurnAsync().GetAwaiter().GetResult();

            s.RecordSpeech(a, b, "BATTUTA-DETTA");
            GameLog.DetailRaw("prova.non.json", a.Id, "<html>502 Bad Gateway</html>");
        }
        finally
        {
            GameLog.Stop();
            GameLog.Enabled = false;
        }

        string testo = System.IO.File.ReadAllText(cronaca);
        Check(testo.Contains("BATTUTA-DETTA"), "la cronaca ha le battute");
        Check(testo.Contains("Monokuma"), "e gli annunci del preside");
        Check(testo.Contains("(pensa): PENSIERO-SEGRETO"), "e i pensieri, marcati come tali");

        var righe = System.IO.File.ReadAllLines(dettaglio);
        Check(righe.Length >= 4, "il dettaglio ha una riga per evento");
        Check(righe.All(r =>
        {
            try { JsonNode.Parse(r); return true; }
            catch (Exception) { return false; }
        }), "e ogni riga del dettaglio è JSON valido");

        string tutto = string.Join("\n", righe);
        Check(tutto.Contains("PENSIERO-SEGRETO"), "i pensieri stanno nel dettaglio");
        Check(tutto.Contains("502 Bad Gateway"), "e un corpo non-JSON ci entra come testo");
        Check(tutto.Contains("turno.esito") && tutto.Contains("perquisisci"),
            "e l'azione campionata di ogni personaggio");

        System.IO.File.Delete(dettaglio);
        System.IO.File.Delete(cronaca);
    }

    // ---------------------------------------------------------------- finzioni

    private static GameSession NewSession(CharacterPackage pkg, int size = 6)
    {
        var rng = new RandomNumberGenerator();
        rng.Seed = 777;
        var roster = RosterBuilder.Build(pkg, size, rng);

        var s = new GameSession();
        s.StartSimulation(roster, "prova", pkg);
        return s;
    }

    /// <summary>Un pensiero finto, sempre lo stesso: qui non si misura il modello.</summary>
    private static TurnLoop.ThinkDelegate Thinker(string testo = "Devo capire cosa sta succedendo.") =>
        (m, ctx, ct) => Task.FromResult(new CharacterThought
        {
            CharacterId = ctx.Self.Id,
            Pensiero = testo,
            Intenzione = "mi guardo intorno",
        });

    /// <summary>Una risposta finta di Rizzo: si sceglie da fuori cosa deve rispondere.</summary>
    private static RizzoAnswer Answer(string id, string scelta) => new()
    {
        Id = id,
        Type = "choice",
        Status = RizzoStatus.Ok,
        Choice = scelta,
        Probabilities = new Dictionary<string, double> { [scelta] = 1.0 },
    };

    /// <summary>
    /// Un decisore finto. <b>Risponde solo alle domande che gli sono state poste</b>, come
    /// farebbe il server: rispondere a una domanda mai fatta nasconderebbe proprio i casi
    /// in cui la domanda non viene posta perché ha una sola risposta possibile.
    /// </summary>
    private static TurnLoop.DecideDelegate Decider(Func<IReadOnlyList<RizzoQuestion>, Dictionary<string, string>> scelte) =>
        (state, questions, ct) =>
        {
            var risposte = new Dictionary<string, RizzoAnswer>();

            foreach (var (id, valore) in scelte(questions))
            {
                if (valore.Length == 0) continue;
                if (questions.All(q => q.Id != id)) continue;
                risposte[id] = Answer(id, valore);
            }

            return Task.FromResult(new RizzoDecisions { Answers = risposte });
        };

    /// <summary>Sceglie sempre la prima opzione legale della domanda indicata.</summary>
    private static string FirstOption(IReadOnlyList<RizzoQuestion> qs, string id) =>
        (qs.FirstOrDefault(q => q.Id == id) as ChoiceQuestion)?.Options.FirstOrDefault()?.Id ?? "";

    // ---------------------------------------------------------------- movimento

    private static void CheckMovement(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var loop = new TurnLoop(s, Thinker(), Decider(qs => new()
        {
            ["azione"] = "muovi",
            ["destinazione"] = FirstOption(qs, "destinazione"),
        }), new Random(1));

        var partenze = s.Participants.ToDictionary(p => p.Character.Id, p => p.RoomId);
        var report = loop.RunTurnAsync().GetAwaiter().GetResult();

        Check(report.Turn == 1 && s.Turn == 2, "il turno avanza di uno");
        Check(report.Outcomes.Count == s.Participants.Count, "c'è un esito per ogni personaggio vivo");
        Check(report.Problems.Count == 0, "con servizi finti che rispondono, non ci sono problemi");

        Check(s.Participants.All(p => p.RoomId != partenze[p.Character.Id]),
            "tutti si sono spostati davvero");
        Check(s.Participants.All(p => p.StillTurns == 0),
            "chi si muove azzera il contatore dei turni fermo");

        // Nessuno è finito in una stanza che non esiste o che non confinava.
        foreach (var p in s.Participants)
        {
            var piano = s.FindFloor(p.FloorId);
            Check(piano?.Find(p.RoomId) != null, $"{p.Character.ShortName} è in una stanza che esiste");
        }

        // Nel registro c'è anche l'annuncio d'apertura, che non è il pensiero di nessuno:
        // si contano i pensieri veri, uno a partecipante.
        Check(s.ThoughtLog.Count(v => !v.IsAnnouncement) == s.Participants.Count,
            "ogni pensiero finisce nel registro");
        Check(s.Participants.All(p => p.LastThought.Length > 0), "e ciascuno si ricorda il proprio");

        var mem = s.Memory.For(s.Participants[0].Character.Id);
        Check(mem.Facts.Any(f => f.Kind == FactKind.Spostamento),
            "lo spostamento finisce nella memoria di chi si è mosso");

        s.QueueFree();
    }

    /// <summary>
    /// Il caso che conta: Rizzo risponde con una destinazione che non è fra quelle
    /// raggiungibili. Non si inventa una stanza — si resta fermi.
    /// </summary>
    private static void CheckUnreachable(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var loop = new TurnLoop(s, Thinker(), Decider(_ => new()
        {
            ["azione"] = "muovi",
            ["destinazione"] = "basement-processo",   // esiste, ma non da qui
        }), new Random(2));

        // Tutti nel corridoio, non in camera: da una stanza con una sola uscita la domanda
        // sulla destinazione non viene nemmeno posta, e la risposta sbagliata non
        // attraverserebbe il codice che si vuole mettere alla prova.
        foreach (var p in s.Participants) p.RoomId = "corrdorm1";
        Check(loop.BuildContext(s.Participants[0]).Reachable.Count > 1,
            "dal corridoio si va in piu' di un posto, quindi la domanda viene posta");

        var partenze = s.Participants.ToDictionary(p => p.Character.Id, p => p.RoomId);
        var report = loop.RunTurnAsync().GetAwaiter().GetResult();

        Check(s.Participants.All(p => p.RoomId == partenze[p.Character.Id]),
            "una destinazione non raggiungibile non sposta nessuno");
        Check(report.Outcomes.All(o => o.Action == "resta"),
            "e l'azione ripiega su «resta» invece di restare a metà");
        Check(s.Participants.All(p => p.StillTurns == 1), "il contatore dei fermi sale");

        s.QueueFree();
    }

    // ---------------------------------------------------------------- incontri

    private static void CheckEncounters(CharacterPackage pkg)
    {
        var s = NewSession(pkg);

        // Tutti fermi nelle proprie camere: nessuno vede nessuno.
        var loop = new TurnLoop(s, Thinker(), Decider(_ => new() { ["azione"] = "perquisisci" }), new Random(3));
        loop.RunTurnAsync().GetAwaiter().GetResult();

        Check(s.Memory.All.All(m => m.Facts.All(f => f.Kind != FactKind.Incontro)),
            "chi è solo in una stanza non incontra nessuno");

        // Ora li mettiamo tutti nello stesso corridoio.
        foreach (var p in s.Participants) { p.FloorId = MapData.StartFloor; p.RoomId = "corrcamere"; }
        loop.RunTurnAsync().GetAwaiter().GetResult();

        var primo = s.Participants[0];
        var mem = s.Memory.For(primo.Character.Id);
        var visti = mem.Facts.Where(f => f.Kind == FactKind.Incontro).Select(f => f.AboutId).ToList();

        Check(visti.Count == s.Participants.Count - 1, "nella stessa stanza ci si vede tutti");
        Check(!visti.Contains(primo.Character.Id), "e nessuno incontra sé stesso");

        // L'isolamento: chi era altrove non ne sa niente. Lo proviamo spostandone uno fuori
        // prima del turno successivo.
        var fuori = s.Participants[^1];
        fuori.RoomId = "corrdorm1";
        int primaDiTutto = s.Memory.For(fuori.Character.Id).Facts.Count;
        loop.RunTurnAsync().GetAwaiter().GetResult();

        var nuovi = s.Memory.For(fuori.Character.Id).Facts
            .Skip(primaDiTutto)
            .Where(f => f.Kind == FactKind.Incontro)
            .ToList();

        Check(nuovi.Count == 0, "chi è in un'altra stanza non ricorda l'incontro degli altri");

        s.QueueFree();
    }

    // ---------------------------------------------------------------- seguire

    /// <summary>
    /// Seguire qualcuno funziona solo perché il turno è simultaneo: quando si applica,
    /// la destinazione del seguito è già decisa. È il caso che si rompe per primo se un
    /// giorno le decisioni venissero applicate una alla volta.
    /// </summary>
    private static void CheckFollow(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        foreach (var p in s.Participants) { p.FloorId = MapData.StartFloor; p.RoomId = "corrcamere"; }

        var capo = s.Participants[0];
        string capoId = capo.Character.Id;
        string capoNome = capo.Character.DisplayName;

        // Il capo si muove, tutti gli altri lo seguono. Il decisore finto distingue i due
        // casi dal nome che trova nello stato: è l'unico modo che ha per sapere a chi sta
        // rispondendo, ed è anche la prova che il nome nello stato ci finisce davvero.
        var loop = new TurnLoop(s, Thinker(), (state, qs, ct) =>
        {
            string nome = state["personaggio"]?["nome"]?.GetValue<string>() ?? "";
            bool eIlCapo = nome == capoNome;

            var risposte = new Dictionary<string, RizzoAnswer>
            {
                ["azione"] = Answer("azione", eIlCapo ? "muovi" : "segui"),
                ["destinazione"] = Answer("destinazione", FirstOption(qs, "destinazione")),
                ["bersaglio_sociale"] = Answer("bersaglio_sociale", capoId),
            };
            return Task.FromResult(new RizzoDecisions { Answers = risposte });
        }, new Random(4));

        var report = loop.RunTurnAsync().GetAwaiter().GetResult();

        Check(report.Outcomes.Count(o => o.Action == "segui") == s.Participants.Count - 1,
            "tutti tranne uno hanno seguito");
        Check(capo.RoomId != "corrcamere", "il capo si è mosso");
        Check(s.Participants.All(p => p.RoomId == capo.RoomId),
            "e chi lo seguiva è finito dove è andato lui, non dove voleva andare");
        Check(s.Participants.Skip(1).All(p => p.StillTurns == 0),
            "chi segue si è mosso, quindi non è fermo");

        // Seguire chi non si muove vuol dire restargli accanto, non sparire.
        var fermo = new TurnLoop(s, Thinker(), (state, qs, ct) =>
        {
            string nome = state["personaggio"]?["nome"]?.GetValue<string>() ?? "";
            var risposte = new Dictionary<string, RizzoAnswer>
            {
                ["azione"] = Answer("azione", nome == capoNome ? "resta" : "segui"),
                ["bersaglio_sociale"] = Answer("bersaglio_sociale", capoId),
            };
            if (qs.Any(q => q.Id == "destinazione"))
                risposte["destinazione"] = Answer("destinazione", FirstOption(qs, "destinazione"));
            return Task.FromResult(new RizzoDecisions { Answers = risposte });
        }, new Random(5));

        string dovErano = capo.RoomId;
        fermo.RunTurnAsync().GetAwaiter().GetResult();

        Check(s.Participants.All(p => p.RoomId == dovErano),
            "seguire chi non si muove vuol dire restare con lui");

        s.QueueFree();
    }

    // ---------------------------------------------------------------- guasti

    /// <summary>
    /// Il modello non risponde. Il turno deve finire lo stesso: un guasto di rete non può
    /// fermare la partita, e il personaggio tiene il pensiero di prima.
    /// </summary>
    private static void CheckCloudFailure(CharacterPackage pkg)
    {
        var s = NewSession(pkg);

        // Primo turno sano, per avere un pensiero da conservare.
        new TurnLoop(s, Thinker("Non mi fido di nessuno."),
                     Decider(_ => new() { ["azione"] = "perquisisci" }), new Random(6))
            .RunTurnAsync().GetAwaiter().GetResult();

        var rotto = new TurnLoop(s,
            (m, ctx, ct) => throw new InvalidOperationException("connessione rifiutata"),
            Decider(_ => new() { ["azione"] = "perquisisci" }), new Random(7));

        var report = rotto.RunTurnAsync().GetAwaiter().GetResult();

        Check(report.Outcomes.All(o => o.Problem.Contains("connessione rifiutata")),
            "il guasto viene registrato per ciascuno");
        Check(s.Turn == 3, "ma il turno si chiude lo stesso");
        Check(s.Participants.All(p => p.LastThought == "Non mi fido di nessuno."),
            "e ognuno tiene il pensiero di prima invece di restare muto");

        // Lo stesso dall'altro lato: Rizzo non risponde.
        var senzaRizzo = new TurnLoop(s, Thinker(),
            (state, qs, ct) => throw new RizzoException("server non raggiungibile"), new Random(8));

        var r2 = senzaRizzo.RunTurnAsync().GetAwaiter().GetResult();
        Check(r2.Problems.Count == s.Participants.Count, "un Rizzo spento si vede nei problemi del turno");
        Check(r2.Outcomes.All(o => o.Action == "resta"), "e nessuno si muove a caso");
        Check(s.Turn == 4, "il turno si chiude anche così");

        s.QueueFree();
    }

    /// <summary>
    /// Il messaggio privato: lo ricorda solo il destinatario — è ciò che lo distingue da
    /// un annuncio — e un morto non riceve niente, perché un ricordo dopo la morte è un
    /// alibi falso che nessuno vede di aver creato.
    /// </summary>
    private static void CheckWhisper(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var destinatario = s.Participants[0];
        var estraneo = s.Participants[1];

        s.Whisper(destinatario, "Pssst. Ho visto qualcosa in biblioteca.");
        var voce = s.ThoughtLog[^1];
        Check(voce.Spoken && voce.To == destinatario.Character,
            "il messaggio privato finisce in cronaca come battuta detta al destinatario");

        var ricordi = s.Memory.For(destinatario.Character.Id).Facts
            .Where(f => f.Text.Contains("in privato")).ToList();
        Check(ricordi.Count == 1 && ricordi[0].Weight == 1f,
            "il destinatario ricorda il messaggio, e come ricordo forte");
        Check(!s.Memory.For(estraneo.Character.Id).Facts.Any(f => f.Text.Contains("in privato")),
            "e nessun altro lo ricorda: è privato, non un annuncio");

        // La risposta: il personaggio replica a Monokuma fuori dal turno, e la battuta
        // resta nella sua sola memoria — come l'altro lato della stessa conversazione.
        s.ReceiveReply(destinatario, "Puhuhuhu, caro preside!");
        var risposta = s.ThoughtLog[^1];
        Check(risposta.Who == destinatario.Character && risposta.Spoken && risposta.Privato,
            "la risposta entra in cronaca come battuta privata di chi la ha detta");
        Check(s.Memory.For(destinatario.Character.Id).Facts
                .Any(f => f.Text.Contains("hai risposto a Monokuma in privato")),
            "il personaggio ricorda la propria risposta");
        Check(!s.Memory.For(estraneo.Character.Id).Facts
                .Any(f => f.Text.Contains("hai risposto a Monokuma")),
            "che nessun altro ricorda");

        var morto = s.Participants[2];
        morto.Alive = false;
        s.Whisper(morto, "Ciao?");
        Check(!s.Memory.For(morto.Character.Id).Facts.Any(f => f.Text.Contains("Ciao?")),
            "un morto non ricorda messaggi privati");
        Check(s.ThoughtLog[^1].To == morto.Character,
            "ma la riga in cronaca resta, per chi guarda");

        s.QueueFree();
    }

    // ---------------------------------------------------------------- inazione

    private static void CheckStillTurns(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var loop = new TurnLoop(s, Thinker(), Decider(_ => new() { ["azione"] = "resta" }), new Random(9));

        for (int i = 0; i < RizzoTurn.MaxStillTurns; i++)
            loop.RunTurnAsync().GetAwaiter().GetResult();

        var p0 = s.Participants[0];
        Check(p0.StillTurns >= RizzoTurn.MaxStillTurns, "i turni fermo si accumulano");

        var ctx = loop.BuildContext(p0);
        var opzioni = RizzoTurn.LegalActions(p0, ctx).Select(o => o.Id).ToList();

        Check(!opzioni.Contains("resta") && !opzioni.Contains("appostati"),
            "dopo troppi turni fermo, restare fermi non è piu' un'opzione");
        Check(!opzioni.Contains("perquisisci"),
            "e nemmeno frugare per l'ennesima volta nella stessa stanza");
        Check(opzioni.Contains("muovi"), "ma muoversi sì");

        // In investigazione frugare è il mestiere, non un modo per non decidere.
        var indagine = RizzoTurn.LegalActions(p0, ctx with { Phase = Phase.Investigation });
        Check(indagine.Any(o => o.Id == "perquisisci"),
            "in investigazione invece si fruga anche da fermi");
        Check(!opzioni.Contains("uccidi"), "«uccidi» non è mai un'opzione offerta a Rizzo");

        s.QueueFree();

        // Parlare non è stare fermi. Il contatore serve a scollare chi si pianta, non a
        // interrompere una conversazione: se contasse anche il parlare, stringendolo si
        // caccerebbero dalla stanza proprio i due che hanno attaccato discorso.
        var insieme = NewSession(pkg);
        var x = insieme.Participants[0];
        var y = insieme.Participants[1];
        x.FloorId = y.FloorId = MapData.StartFloor;
        x.RoomId = y.RoomId = "corrcamere";

        var chiacchiere = new TurnLoop(insieme, Thinker(),
            Decider(_ => new() { ["azione"] = "parla", ["argomento"] = "banalita" }), new Random(10));

        for (int i = 0; i <= RizzoTurn.MaxStillTurns; i++)
            chiacchiere.RunTurnAsync().GetAwaiter().GetResult();

        Check(x.RoomId == "corrcamere" && x.StillTurns == 0,
            "chi parla resta dov'è senza risultare fermo");
        Check(RizzoTurn.LegalActions(x, chiacchiere.BuildContext(x)).Any(o => o.Id == "resta"),
            "e restare è ancora un'opzione, per chi ha appena parlato");

        insieme.QueueFree();
    }

    // ---------------------------------------------------------------- cronaca

    /// <summary>
    /// I pensieri entrano nella cronaca <b>mentre arrivano</b>, non a fase finita. Chi
    /// guarda aspetterebbe altrimenti tutto il giro delle richieste davanti a un elenco
    /// vuoto, e un turno da sedici personaggi dura un minuto buono.
    ///
    /// <para>Si prova facendo aspettare il primo che risponde: se la scrittura fosse
    /// rimandata alla fine della fase, dal suo punto di vista il registro resterebbe
    /// fermo all'annuncio d'apertura.</para>
    /// </summary>
    private static void CheckRegistroVivo(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        int apertura = s.ThoughtLog.Count;      // l'annuncio delle regole, già dentro
        bool primo = true, visti = false;
        object gate = new();

        var loop = new TurnLoop(s, async (m, ctx, ct) =>
        {
            bool sonoIlPrimo;
            lock (gate) { sonoIlPrimo = primo; primo = false; }

            if (sonoIlPrimo)
            {
                for (int i = 0; i < 200 && s.ThoughtLog.Count == apertura; i++)
                    await Task.Delay(10, ct).ConfigureAwait(false);

                visti = s.ThoughtLog.Count > apertura;
            }

            return new CharacterThought { CharacterId = ctx.Self.Id, Pensiero = "Vado avanti." };
        }, Decider(_ => new() { ["azione"] = "perquisisci" }), new Random(42));

        loop.RunTurnAsync().GetAwaiter().GetResult();

        Check(visti, "i pensieri entrano nella cronaca mentre arrivano, non a fase finita");
        Check(s.ThoughtLog.Count(v => !v.IsAnnouncement) == s.Participants.Count,
            "e ci sono tutti");

        s.QueueFree();
    }

    /// <summary>
    /// Quando due si parlano, nella cronaca finisce <b>quello che si sono detti</b>, una
    /// riga per voce e una volta sola per coppia: A che parla con B e B che parla con A
    /// sono lo stesso scambio, e scriverlo due volte riempirebbe l'elenco di doppioni.
    ///
    /// <para>E le parole dell'altro restano nella memoria di ciascuno: una conversazione
    /// che non lascia niente non cambia i sospetti di nessuno, e i sospetti sono il
    /// gioco.</para>
    /// </summary>
    private static void CheckBattute(CharacterPackage pkg)
    {
        var s = NewSession(pkg);

        // Due nella stessa stanza, gli altri ognuno per sé: così la coppia è una sola e
        // il bersaglio non ha alternative.
        var a = s.Participants[0];
        var b = s.Participants[1];
        a.FloorId = b.FloorId = MapData.StartFloor;
        a.RoomId = b.RoomId = "corrcamere";

        var loop = new TurnLoop(s,
            (m, ctx, ct) => Task.FromResult(new CharacterThought
            {
                CharacterId = ctx.Self.Id,
                Pensiero = "Qualcosa non torna.",
                Intenzione = "parlo con chi è qui",
                Battuta = $"Te lo dice {ctx.Self.ShortName}: qui non si scherza.",
            }),
            Decider(_ => new() { ["azione"] = "parla", ["argomento"] = "sospetti" }),
            new Random(41));

        int prima = s.ThoughtLog.Count;
        var report = loop.RunTurnAsync().GetAwaiter().GetResult();

        var dette = s.ThoughtLog.Skip(prima).Where(v => v.Spoken).ToList();

        Check(report.Outcomes.Count(o => o.Action == "parla") == 2,
            "parlano solo i due che sono nella stessa stanza");
        Check(dette.Count == 2,
            "lo scambio finisce nella cronaca una volta sola, una riga per voce");
        Check(dette.Any(v => v.Who == a.Character && v.To == b.Character)
           && dette.Any(v => v.Who == b.Character && v.To == a.Character),
            "e ogni riga dice chi l'ha detta e a chi");
        Check(dette.All(v => v.Text.Length > 0 && !v.IsAnnouncement),
            "una battuta non è un annuncio e non è vuota");

        // Quello che ha detto l'altro, nella memoria di ciascuno, con l'argomento in parole.
        var memA = s.Memory.For(a.Character.Id).Facts.Where(f => f.Kind == FactKind.Conversazione).ToList();
        var memB = s.Memory.For(b.Character.Id).Facts.Where(f => f.Kind == FactKind.Conversazione).ToList();

        // Si cerca la battuta, non il nome: il nome dell'altro è nel ricordo comunque
        // («hai parlato con…»), e un controllo che passa anche senza le parole dette non
        // sta controllando le parole dette.
        Check(memA.Any(f => f.Text.Contains($"Te lo dice {b.Character.ShortName}")),
            "nella memoria di uno c'è quello che gli ha detto l'altro, parola per parola");
        Check(memB.Any(f => f.Text.Contains($"Te lo dice {a.Character.ShortName}")),
            "e viceversa");
        Check(memA.Any(f => f.Text.Contains("chi sospetta")),
            "e di cosa hanno parlato, in parole invece che con l'id");

        // Chi era solo non si è parlato da sé.
        var solo = s.Participants[2];
        Check(!s.Memory.For(solo.Character.Id).Facts.Any(f => f.Kind == FactKind.Conversazione),
            "chi era solo in una stanza non ha parlato con nessuno");

        s.QueueFree();

        // Tre nella stessa stanza: A e B si parlano, C parla ad A. A è in due
        // conversazioni ma di battuta ne ha una sola, e ripeterla parola per parola a
        // due righe di distanza lo farebbe sembrare un disco rotto.
        var t = NewSession(pkg);
        var x = t.Participants[0];
        var y = t.Participants[1];
        var z = t.Participants[2];
        foreach (var chi in new[] { x, y, z }) { chi.FloorId = MapData.StartFloor; chi.RoomId = "corrcamere"; }

        var tre = new TurnLoop(t,
            (m, ctx, ct) => Task.FromResult(new CharacterThought
            {
                CharacterId = ctx.Self.Id,
                Pensiero = "Qualcosa non torna.",
                Battuta = $"Parla {ctx.Self.ShortName}.",
            }),
            (state, qs, ct) =>
            {
                string nome = state["personaggio"]?["nome"]?.GetValue<string>() ?? "";
                string bersaglio = nome == x.Character.DisplayName
                    ? y.Character.Id          // A parla a B
                    : x.Character.Id;         // B e C parlano ad A

                var risposte = new Dictionary<string, RizzoAnswer>
                {
                    ["azione"] = Answer("azione", "parla"),
                };

                // Solo alle domande davvero poste: a chi è solo in camera la domanda sul
                // bersaglio non gliela fa nessuno, e rispondere lo stesso gli darebbe un
                // interlocutore che non è nella stanza.
                if (qs.Any(q => q.Id == "bersaglio_sociale"))
                    risposte["bersaglio_sociale"] = Answer("bersaglio_sociale", bersaglio);

                if (qs.Any(q => q.Id == "argomento"))
                    risposte["argomento"] = Answer("argomento", "sospetti");

                return Task.FromResult(new RizzoDecisions { Answers = risposte });
            }, new Random(43));

        int eran = t.ThoughtLog.Count;
        tre.RunTurnAsync().GetAwaiter().GetResult();
        var righe = t.ThoughtLog.Skip(eran).Where(v => v.Spoken).ToList();

        Check(righe.Count == 3, "tre che si parlano danno tre righe, non quattro");
        Check(righe.Select(v => v.Who).Distinct().Count() == righe.Count,
            "e nessuno ripete la propria battuta due volte nello stesso turno");

        t.QueueFree();
    }

    // ------------------------------------------------------- fra uno stadio e l'altro

    /// <summary>
    /// <c>AfterThoughts</c> deve scattare <b>una volta sola e nel mezzo</b>: dopo che tutti
    /// hanno pensato, prima che qualcuno decida. Serve a restituire la scheda grafica a
    /// Rizzo, e restituirla troppo presto o troppo tardi non serve a niente.
    /// </summary>
    private static void CheckAfterThoughts(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        int chiamate = 0, pensieriAllora = -1, decisioniAllora = -1;
        int pensieri = 0, decisioni = 0;

        var loop = new TurnLoop(s,
            (m, ctx, ct) =>
            {
                Interlocked.Increment(ref pensieri);
                return Task.FromResult(new CharacterThought { Pensiero = "Vado avanti." });
            },
            (state, qs, ct) =>
            {
                decisioni++;
                return Task.FromResult(new RizzoDecisions
                {
                    Answers = new Dictionary<string, RizzoAnswer> { ["azione"] = Answer("azione", "resta") },
                });
            },
            new Random(21))
        {
            AfterThoughts = ct =>
            {
                chiamate++;
                pensieriAllora = pensieri;
                decisioniAllora = decisioni;
                return Task.CompletedTask;
            },
        };

        loop.RunTurnAsync().GetAwaiter().GetResult();

        Check(chiamate == 1, $"fra i due stadi si passa una volta sola (invece di {chiamate})");
        Check(pensieriAllora == s.Participants.Count, "e ci si passa quando tutti hanno pensato");
        Check(decisioniAllora == 0, "ma prima che qualcuno abbia deciso");

        // Un guasto qui non deve far saltare il turno: al peggio il turno dopo è lento.
        var s2 = NewSession(pkg);
        var fragile = new TurnLoop(s2, Thinker(), Decider(_ => new() { ["azione"] = "resta" }), new Random(22))
        {
            AfterThoughts = ct => throw new InvalidOperationException("il server non risponde"),
        };

        var report = fragile.RunTurnAsync().GetAwaiter().GetResult();

        Check(report.Outcomes.Count == s2.Participants.Count,
            "se non si riesce a scaricare il modello, il turno si fa lo stesso");
        Check(report.Problems.Any(p => p.Contains("non si è scaricato")),
            "ma il problema viene detto");

        s.QueueFree();
        s2.QueueFree();
    }

    // ---------------------------------------------------------------- id delle opzioni

    /// <summary>
    /// Gli id delle opzioni devono rispettare il pattern che il server valida:
    /// <c>^[a-zA-Z0-9][a-zA-Z0-9_-]{0,63}$</c>. Uno fuori pattern fa rifiutare l'intera
    /// richiesta con un 422, quindi <b>tutti</b> perdono il turno, non solo quel
    /// personaggio.
    ///
    /// <para>È successo davvero: l'id della destinazione era <c>dorm1/corrcamere</c>, e la
    /// barra bastava a far fallire ogni turno della partita. Non lo aveva visto nessun
    /// test perché il decisore finto non valida niente — solo il server vero lo fa.</para>
    /// </summary>
    private static void CheckOptionIds(CharacterPackage pkg)
    {
        var valido = new System.Text.RegularExpressions.Regex("^[a-zA-Z0-9][a-zA-Z0-9_-]{0,63}$");

        var s = NewSession(pkg, size: 16);
        var loop = new TurnLoop(s, Thinker(), Decider(_ => new() { ["azione"] = "resta" }), new Random(12));

        // Da tutte le stanze aperte, non solo dalle camere: gli id piu' lunghi sono quelli
        // delle camere degli studenti, ma le scale e le stanze annidate hanno forme loro.
        var posti = MapData.OpenRooms(s.Floors).Take(60).ToList();
        int controllati = 0;

        foreach (var p in s.Participants)
            foreach (var (piano, stanza) in posti)
            {
                p.FloorId = piano.Id;
                p.RoomId = stanza.Id;

                var ctx = loop.BuildContext(p);
                foreach (var q in RizzoTurn.BuildQuestions(p, ctx, new Random(13)))
                {
                    if (q is not ChoiceQuestion c) continue;

                    // Il server rifiuta una choice con meno di due opzioni, e il rifiuto
                    // butta via tutta la richiesta: quel personaggio perde il turno.
                    // Dalla propria camera si raggiunge solo il corridoio, quindi e' il
                    // caso normale del primo turno, non un caso limite.
                    if (c.Options.Count < 2)
                    {
                        Check(false, $"domanda «{q.Id}» con {c.Options.Count} opzione da {stanza.Name}");
                        return;
                    }

                    foreach (var o in c.Options)
                    {
                        controllati++;
                        if (!valido.IsMatch(o.Id))
                        {
                            Check(false, $"id di opzione fuori pattern: «{o.Id}» in {q.Id}");
                            return;
                        }
                    }
                }
            }

        Check(controllati > 500, $"il controllo ha guardato abbastanza opzioni ({controllati})");

        // E gli id devono restare distinti, o la risposta non si saprebbe a chi attribuirla.
        foreach (var p in s.Participants.Take(3))
            foreach (var (piano, stanza) in posti.Take(20))
            {
                p.FloorId = piano.Id;
                p.RoomId = stanza.Id;

                foreach (var q in RizzoTurn.BuildQuestions(p, loop.BuildContext(p), new Random(14)))
                {
                    if (q is not ChoiceQuestion c) continue;
                    var ids = c.Options.Select(o => o.Id).ToList();
                    if (ids.Count != ids.Distinct().Count())
                    {
                        Check(false, $"due opzioni con lo stesso id in {q.Id} da {stanza.Name}");
                        return;
                    }
                }
            }

        Check(true, "gli id delle opzioni sono validi e distinti su tutta la mappa");

        // E la scelta obbligata deve comunque essere applicata: se la stanza ha una sola
        // uscita, la domanda non si pone ma il personaggio ci va lo stesso.
        var solitario = s.Participants[0];
        foreach (var altro in s.Participants.Skip(1)) altro.RoomId = "corrdorm1";

        var ctxCamera = loop.BuildContext(solitario);
        Check(ctxCamera.Reachable.Count == 1, "dalla propria camera si esce da una parte sola");
        Check(RizzoTurn.BuildQuestions(solitario, ctxCamera, new Random(15))
                       .All(q => q.Id != "destinazione"),
            "quindi la domanda sulla destinazione non viene nemmeno posta");

        var soloMuovi = new TurnLoop(s, Thinker(),
            Decider(_ => new() { ["azione"] = "muovi" }), new Random(16));
        soloMuovi.RunTurnAsync().GetAwaiter().GetResult();

        Check(solitario.RoomId == ctxCamera.Reachable[0].RoomId,
            "ma la madre lo manda lo stesso nell'unica stanza raggiungibile");

        s.QueueFree();
    }

    /// <summary>
    /// Il tetto delle opzioni: il server accetta al massimo <see cref="RizzoTurn.MaxOpzioni"/>
    /// scelte per domanda, e oltre è un 422 che butta via l'intera richiesta. Dal corridoio
    /// delle camere «destinazione» offre una stanza per studente, e il roster arriva a 32.
    /// </summary>
    private static void CheckTettoOpzioni()
    {
        // Un contesto artificiale più popolato del tetto: 30 stanze raggiungibili e 30 presenti.
        var self = new CharacterDefinition { Id = "io", DisplayName = "Io", TrueName = "Io", PackageId = "test" };
        var io = new Participant { Character = self, Salute = Salute.Nuova(16, new RandomNumberGenerator()) };
        var ctx = new TurnContext
        {
            Self = self,
            Phase = Phase.Exploration,
            Reachable = Enumerable.Range(0, 30)
                .Select(i => new RoomRef("piano", $"stanza{i}", $"Stanza {i}")).ToList(),
            Present = Enumerable.Range(0, 30)
                .Select(i => new CharacterDefinition { Id = $"p{i}", DisplayName = $"P{i}", TrueName = $"P{i}", PackageId = "test" })
                .ToList(),
        };

        var choice = RizzoTurn.BuildQuestions(io, ctx, new Random(30))
            .OfType<ChoiceQuestion>().ToList();

        Check(choice.Count > 0, "il blocco con 30+30 contiene domande a scelta");
        Check(choice.All(q => q.Options.Count <= RizzoTurn.MaxOpzioni),
            "nessuna domanda supera il tetto di opzioni del server");
        Check(choice.All(q => q.Options.Select(o => o.Id).Distinct().Count() == q.Options.Count),
            "e il taglio non crea id doppi");
        Check(choice.Any(q => q.Options.Count == RizzoTurn.MaxOpzioni),
            "il taglio è davvero avvenuto: trenta opzioni arrivano esatte al tetto");
    }

    // ---------------------------------------------------------------- budget

    /// <summary>
    /// Il controllo che evita il guasto piu' stupido: Rizzo-Flow ha 8192 token di contesto
    /// e <b>non tronca</b>. Oltre il limite risponde 422 e il turno di quel personaggio si
    /// perde in silenzio.
    /// </summary>
    private static void CheckRizzoBudget(CharacterPackage pkg)
    {
        var s = NewSession(pkg, size: 16);
        var p = s.Participants[0];

        // Una memoria gonfia come dopo una partita lunga.
        var mem = s.Memory.For(p.Character.Id);
        for (int t = 1; t <= 300; t++)
            mem.Remember(new MemoryFact
            {
                Turn = t, Kind = FactKind.Incontro, Weight = 0.5f,
                Text = $"al turno {t} hai visto qualcuno attraversare il corridoio in fretta",
            });

        var loop = new TurnLoop(s, Thinker(), Decider(_ => new() { ["azione"] = "resta" }), new Random(10));
        var ctx = loop.BuildContext(p);
        var domande = RizzoTurn.BuildQuestions(p, ctx, new Random(11));

        int budget = RizzoTurn.MemoryBudgetFor(p, ctx, domande);
        Check(budget > 0, $"resta spazio per la memoria nello stato ({budget} token)");

        var stato = RizzoTurn.BuildState(p, ctx, mem, budget);
        int tokens = TokenBudget.Estimate(stato.ToJsonString())
                   + TokenBudget.Estimate(string.Join(" ", domande.Select(q => q.Instructions)));

        Check(tokens <= TokenBudget.RizzoContext - TokenBudget.RizzoHeadroom,
            $"stato e domande stanno nel contesto di Rizzo ({tokens} token)");

        // Lo stato deve essere fatto di fatti, non di istruzioni al modello.
        string json = stato.ToJsonString();
        Check(json.Contains("fatti_oggettivi") && json.Contains("contesto_attuale"),
            "lo stato ha i campi che la spec si aspetta");
        Check(!json.Contains("stanza-dr-thh"), "e nessun id di stanza, che per il modello è rumore");

        s.QueueFree();
    }
}
