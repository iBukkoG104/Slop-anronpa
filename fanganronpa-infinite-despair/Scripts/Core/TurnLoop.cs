using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Fanganronpa.Core.Llm;
using Fanganronpa.Data;

namespace Fanganronpa.Core;

/// <summary>Cosa il loop sta facendo adesso, per chi guarda.</summary>
public sealed record TurnProgress(string Step, int Done, int Total, CharacterDefinition? Who = null, string Thought = "");

/// <summary>Cosa ha fatto un personaggio in un turno, e perché.</summary>
public sealed class TurnOutcome
{
    public required Participant Who { get; init; }

    /// <summary>Il monologo del modello cloud.</summary>
    public string Thought { get; set; } = "";

    /// <summary>Il desiderio espresso a parole. Non è una decisione.</summary>
    public string Intent { get; set; } = "";

    /// <summary>L'azione campionata da Rizzo-Flow.</summary>
    public string Action { get; set; } = "resta";

    /// <summary>Dove è andato, se è andato da qualche parte.</summary>
    public string ToFloorId { get; set; } = "";
    public string ToRoomId { get; set; } = "";

    /// <summary>Con chi ha parlato, o chi ha seguito.</summary>
    public string TargetId { get; set; } = "";
    public string Topic { get; set; } = "";

    /// <summary>L'oggetto scelto dalla cascata «oggetto», quando l'azione lo riguarda:
    /// è ciò che <c>prendi</c> raccoglie ed <c>esamina</c> osserva.</summary>
    public string ItemId { get; set; } = "";

    /// <summary>
    /// Quello che ha detto a voce alta, se c'era qualcuno a sentirlo. Arriva col pensiero,
    /// nella stessa risposta: vedi <c>PromptBuilder</c>. Serve solo se poi parla davvero,
    /// e chi parla lo decide Rizzo dopo — chiederla sempre costa niente, chiederla dopo
    /// costerebbe una seconda chiamata al modello a decisioni già prese.
    /// </summary>
    public string Line { get; set; } = "";

    /// <summary>I sensori letti in questo turno. Serviranno alla policy dell'intento.</summary>
    public Dictionary<string, double> Sensors { get; } = new();

    /// <summary>
    /// Cosa è andato storto, se è andato storto. Vuoto se è filato tutto.
    ///
    /// <para>Si <b>accumula</b>: pensiero e decisione sono due stadi diversi e possono
    /// rompersi tutti e due. La prima versione sovrascriveva, e l'errore del modello
    /// spariva sotto quello di Rizzo — cioè proprio quando serviva vederli entrambi.</para>
    /// </summary>
    public string Problem { get; private set; } = "";

    public void AddProblem(string problem)
    {
        if (problem.Length == 0) return;
        Problem = Problem.Length == 0 ? problem : $"{Problem} · {problem}";
    }

    /// <summary>Come finisce nel registro del turno.</summary>
    public string Summary(GameSession s)
    {
        string dove = ToRoomId.Length > 0
            ? s.FindFloor(ToFloorId)?.Find(ToRoomId)?.Name ?? ToRoomId
            : "";

        return Action switch
        {
            "muovi" => $"va in {dove}",
            "segui" => $"segue {Name(s, TargetId)}" + (dove.Length > 0 ? $" in {dove}" : ""),
            "parla" => $"parla con {Name(s, TargetId)} di {RizzoTurn.TopicWords(Topic)}",
            "prendi" => $"si mette in tasca {ItemName}",
            "esamina" => $"esamina {ItemName}",
            "perquisisci" => "fruga nella stanza",
            "appostati" => "resta a guardare chi passa",
            _ => "non fa niente di particolare",
        };
    }

    /// <summary>Il nome dell'oggetto dell'esito, per la cronaca. Un id che il catalogo non
    /// conosce più finisce tale e quale, invece di sparire.</summary>
    private string ItemName => ItemId.Length == 0
        ? "qualcosa"
        : ItemCatalog.Find(ItemId)?.Name ?? ItemId;

    private static string Name(GameSession s, string id) =>
        s.Participants.FirstOrDefault(p => p.Character.Id == id)?.Character.DisplayName ?? id;
}

/// <summary>Il risultato di un turno intero.</summary>
public sealed class TurnReport
{
    public int Turn { get; init; }
    public List<TurnOutcome> Outcomes { get; } = new();
    public List<string> Problems { get; } = new();
    public double CloudSeconds { get; set; }
    public double RizzoSeconds { get; set; }
}

/// <summary>
/// Il loop dei turni: <b>fan-out al cloud, fan-in su Rizzo, applicazione</b>.
///
/// <para>L'ordine non è un dettaglio di implementazione, è il progetto:</para>
/// <list type="number">
/// <item>Le chiamate cloud vanno <b>in parallelo</b> (<c>Task.WhenAll</c>): sono una per
/// personaggio e non si aspettano fra loro.</item>
/// <item>Le chiamate a Rizzo vanno <b>in serie</b>: il server serializza comunque, e
/// avviarne un altro per andare più veloce è un anti-pattern documentato. Il parallelismo
/// sta <i>dentro</i> la richiesta, che porta tutte le domande del turno in un colpo.</item>
/// <item>I movimenti si applicano <b>tutti insieme</b> alla fine. Decidono tutti sullo
/// stesso stato del mondo, altrimenti chi viene valutato per ultimo deciderebbe in una
/// scuola già cambiata e gli alibi non starebbero più in piedi.</item>
/// </list>
///
/// <para>Il loop non sa niente di rete: riceve due funzioni. Serve a poterlo far girare
/// senza server né chiavi, con risposte finte e deterministiche.</para>
/// </summary>
public sealed class TurnLoop
{
    /// <summary>Chiede un pensiero. La versione vera passa da <see cref="PromptBuilder"/>.</summary>
    public delegate Task<CharacterThought> ThinkDelegate(
        CharacterMemory memory, TurnContext ctx, CancellationToken ct);

    /// <summary>Chiede i numeri. La versione vera passa da <see cref="RizzoClient"/>.</summary>
    public delegate Task<RizzoDecisions> DecideDelegate(
        JsonObject state, IReadOnlyList<RizzoQuestion> questions, CancellationToken ct);

    private readonly GameSession _s;
    private readonly ThinkDelegate _think;
    private readonly DecideDelegate _decide;
    private readonly Random _rng;

    public TurnLoop(GameSession session, ThinkDelegate think, DecideDelegate decide, Random? rng = null)
    {
        _s = session;
        _think = think;
        _decide = decide;
        _rng = rng ?? new Random();
    }

    /// <summary>Il cablaggio vero: un provider cloud e un server Rizzo-Flow.</summary>
    public static TurnLoop ForServices(
        GameSession session, LlmProvider cloud, RizzoClient rizzo, Random? rng = null)
    {
        async Task<CharacterThought> Think(CharacterMemory m, TurnContext ctx, CancellationToken ct)
        {
            var result = await cloud.AskAsync(PromptBuilder.Build(m, ctx), ct).ConfigureAwait(false);

            if (!result.Ok)
                return new CharacterThought
                {
                    CharacterId = ctx.Self.Id,
                    Warnings = new[] { result.Error ?? "errore sconosciuto dal modello" },
                };

            return ThoughtParser.ParseOne(result.Text, ctx.Self.Id);
        }

        Task<RizzoDecisions> Decide(JsonObject state, IReadOnlyList<RizzoQuestion> qs, CancellationToken ct)
            => rizzo.AskAsync(state, qs, ct);

        return new TurnLoop(session, Think, Decide, rng)
        {
            // Finiti i pensieri, il modello narrativo restituisce la scheda a Rizzo.
            AfterThoughts = ct => cloud.ReleaseAsync(AppSettings.CurrentModel, ct),
        };
    }

    // ---------------------------------------------------------------- il turno

    /// <summary>
    /// Cosa fare quando i pensieri sono scritti e prima che Rizzo cominci. Serve a chi gira
    /// su una macchina sola: le due inferenze si contendono la stessa scheda, e tenerle
    /// insieme in memoria costa a Rizzo un ordine di grandezza (vedi
    /// <c>LlmProvider.ReleaseAsync</c>). Nullo = non si fa niente.
    /// </summary>
    public Func<CancellationToken, Task>? AfterThoughts { get; init; }

    public async Task<TurnReport> RunTurnAsync(
        IProgress<TurnProgress>? progress = null, CancellationToken ct = default)
    {
        var report = new TurnReport { Turn = _s.Turn };
        GameLog.Turn = _s.Turn;

        // Prima che chiunque pensi: l'annuncio delle 22:00 o delle 07:00 è un fatto del
        // turno, e chi pensa deve trovarlo già nella memoria.
        _s.AnnounceClock();

        var attori = _s.Participants.Where(p => p.Alive).ToList();
        if (attori.Count == 0) return report;

        var contesti = attori.ToDictionary(p => p, BuildContext);
        foreach (var p in attori) report.Outcomes.Add(new TurnOutcome { Who = p });
        var esiti = report.Outcomes.ToDictionary(o => o.Who);

        // ---- 1. i pensieri, in parallelo ----
        var inizio = DateTime.UtcNow;
        int fatti = 0;
        progress?.Report(new TurnProgress("Pensano…", 0, attori.Count));

        await Task.WhenAll(attori.Select(async p =>
        {
            var esito = esiti[p];
            var memoria = _s.Memory.For(p.Character.Id);

            try
            {
                var thought = await _think(memoria, contesti[p], ct).ConfigureAwait(false);
                esito.Thought = thought.Pensiero.Trim();
                esito.Intent = thought.Intenzione.Trim();
                esito.Line = thought.Battuta.Trim();

                // Nel registro subito, non a fine fase. L'ordine diventa quello in cui
                // hanno risposto invece dell'ordine del cast, e va bene cosi': chi guarda
                // vuole vedere la cronaca riempirsi mentre accade, non un blocco di
                // sedici righe dopo un minuto di schermo fermo.
                if (esito.Thought.Length > 0) _s.RecordThought(p.Character, esito.Thought);

                if (thought.Warnings.Count > 0 && esito.Thought.Length == 0)
                    esito.AddProblem(string.Join("; ", thought.Warnings));

                if (contesti[p].NeedsSynopsis)
                    memoria.FoldWithModel(thought.Sinossi, _s.Turn);
            }
            catch (Exception e)
            {
                esito.AddProblem($"pensiero non riuscito: {e.Message}");
            }

            // Un personaggio senza pensiero non resta muto: tiene quello di prima, che è
            // meglio del vuoto, perché e' la leva che regge i sensori.
            if (esito.Thought.Length > 0) p.LastThought = esito.Thought;

            progress?.Report(new TurnProgress(
                "Pensano…", Interlocked.Increment(ref fatti), attori.Count,
                p.Character, esito.Thought));
        })).ConfigureAwait(false);

        report.CloudSeconds = (DateTime.UtcNow - inizio).TotalSeconds;

        // Fra uno stadio e l'altro: chi gira in locale restituisce la scheda a Rizzo.
        // Non deve mai far fallire il turno, quindi un guasto qui si ignora.
        if (AfterThoughts != null)
        {
            try { await AfterThoughts(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { throw; }
            catch (Exception e) { report.Problems.Add($"il modello non si è scaricato: {e.Message}"); }
        }

        // ---- 2. le decisioni, in serie ----
        inizio = DateTime.UtcNow;
        fatti = 0;
        progress?.Report(new TurnProgress("Decidono…", 0, attori.Count));

        foreach (var p in attori)
        {
            ct.ThrowIfCancellationRequested();

            var esito = esiti[p];
            var ctx = contesti[p] with { LastThought = p.LastThought };

            try
            {
                var domande = RizzoTurn.BuildQuestions(p, ctx, _rng);
                int budget = RizzoTurn.MemoryBudgetFor(p, ctx, domande);
                var stato = RizzoTurn.BuildState(p, ctx, _s.Memory.For(p.Character.Id), budget);

                var decisioni = await _decide(stato, domande, ct).ConfigureAwait(false);
                Interpret(esito, ctx, decisioni);
            }
            catch (Exception e)
            {
                esito.AddProblem($"decisione non riuscita: {e.Message}");
                report.Problems.Add($"{p.Character.DisplayName}: {e.Message}");
            }

            progress?.Report(new TurnProgress("Decidono…", ++fatti, attori.Count, p.Character));
        }

        report.RizzoSeconds = (DateTime.UtcNow - inizio).TotalSeconds;

        // ---- 3. l'applicazione, tutta insieme ----
        Apply(report);

        // Dopo Apply: l'azione di chi segue qualcuno si risolve lì, e registrarla prima
        // vorrebbe dire scrivere una destinazione vuota per chi invece si e' mosso.
        GameLog.Outcome(report);

        _s.Turn++;
        return report;
    }

    // ---------------------------------------------------------------- lettura

    /// <summary>
    /// Traduce le risposte di Rizzo in un esito. La cascata delle sotto-domande si risolve
    /// qui: si chiedono tutte insieme (il prefill è condiviso) e si scarta quello che
    /// l'azione scelta rende irrilevante.
    /// </summary>
    private void Interpret(TurnOutcome esito, TurnContext ctx, RizzoDecisions decisioni)
    {
        foreach (var a in decisioni.Answers.Values.Where(a => a.NormalizedScore.HasValue))
            esito.Sensors[a.Id] = a.NormalizedScore!.Value;

        // Si campiona dalla distribuzione invece di prendere il massimo: con l'argmax i
        // personaggi diventano deterministici e la partita si ripete uguale.
        //
        // Quando una domanda non c'è, non è un guasto: vuol dire che aveva una sola
        // risposta possibile e non è stata nemmeno posta (vedi RizzoTurn.Add). La scelta
        // obbligata la fa qui la madre.
        var azione = decisioni["azione"];
        var legali = RizzoTurn.LegalActions(esito.Who, ctx);

        esito.Action = azione?.Sample(_rng)
                    ?? azione?.Choice
                    ?? (legali.Count == 1 ? legali[0].Id : "resta");

        if (esito.Action is "muovi")
        {
            string? scelta = decisioni["destinazione"]?.Sample(_rng);

            var dest = scelta != null
                ? ctx.Reachable.FirstOrDefault(r => r.Id == scelta)
                : ctx.Reachable.Count == 1 ? ctx.Reachable[0] : null;

            if (dest != null) { esito.ToFloorId = dest.FloorId; esito.ToRoomId = dest.RoomId; }
            else esito.Action = "resta";   // destinazione illeggibile: non si inventa una stanza
        }

        if (esito.Action is "parla" or "segui")
        {
            esito.TargetId = decisioni["bersaglio_sociale"]?.Sample(_rng)
                          ?? (ctx.Present.Count == 1 ? ctx.Present[0].Id : "");

            if (esito.TargetId.Length == 0) esito.Action = "resta";
        }

        if (esito.Action == "parla")
            esito.Topic = decisioni["argomento"]?.Sample(_rng) ?? "banalita";

        // La cascata «oggetto» riguarda solo queste due azioni: per tutto il resto la
        // risposta c'è e si scarta (docs/01). Quando la domanda non è stata posta aveva
        // una sola risposta possibile, e la madre la applica da qui.
        if (esito.Action is "prendi" or "esamina")
        {
            string? scelta = decisioni["oggetto"]?.Sample(_rng);

            // Le copie non sono scelte: ciò che conta sono gli id distinti. La domanda non
            // posta aveva una sola risposta possibile, e la madre la applica da qui.
            var inStanza = ctx.RoomItems.Select(i => i.Id).Distinct().ToList();
            var inTasca = ctx.CarriedItems.Select(i => i.Id).Distinct().ToList();

            // L'opzione torna con l'id reso sicuro per il server: qui si rimappa a quello
            // completo del catalogo, che è ciò che stanze e inventario citano.
            if (scelta != null)
                scelta = ctx.RoomItems.Concat(ctx.CarriedItems)
                    .Select(i => i.Id)
                    .FirstOrDefault(id => RoomRef.SafeOptionId(id) == scelta);

            if (scelta == null && esito.Action == "prendi" && inStanza.Count == 1)
                scelta = inStanza[0];
            if (scelta == null && inStanza.Count + inTasca.Count == 1)
                scelta = inStanza.Count > 0 ? inStanza[0] : inTasca[0];

            bool valido = esito.Action == "prendi"
                ? scelta != null && inStanza.Contains(scelta)
                : scelta != null && (inStanza.Contains(scelta) || inTasca.Contains(scelta));

            // L'oggetto non c'è più (lo ha preso un altro nello stesso turno), o è la
            // propria roba offerta a «prendi»: non si inventa niente, si resta fermi.
            if (valido && scelta != null) esito.ItemId = scelta;
            else esito.Action = "resta";
        }
    }

    // ---------------------------------------------------------------- scrittura

    /// <summary>
    /// Applica il turno al mondo: prima chi segue va dove va il seguito, poi tutti si
    /// spostano insieme, poi si scrive nella memoria di ciascuno quello che ha vissuto.
    /// </summary>
    private void Apply(TurnReport report)
    {
        var perId = report.Outcomes.ToDictionary(o => o.Who.Character.Id);

        // Chi segue qualcuno va dove quel qualcuno ha deciso di andare. Funziona perché le
        // decisioni sono già tutte prese: è il vantaggio del turno simultaneo.
        foreach (var o in report.Outcomes.Where(o => o.Action == "segui"))
        {
            if (perId.TryGetValue(o.TargetId, out var seguito) && seguito.ToRoomId.Length > 0)
            {
                o.ToFloorId = seguito.ToFloorId;
                o.ToRoomId = seguito.ToRoomId;
            }
            // Se il seguito non si muove, seguirlo vuol dire restargli accanto.
        }

        foreach (var o in report.Outcomes)
        {
            var p = o.Who;

            string daStanza = RoomName(p.FloorId, p.RoomId);
            bool mosso = o.ToRoomId.Length > 0 && o.ToRoomId != p.RoomId;

            if (mosso)
            {
                p.FloorId = o.ToFloorId;
                p.RoomId = o.ToRoomId;
            }

            // Il contatore misura i turni SENZA FAR NIENTE, non quelli senza
            // muoversi: parlare, seguire qualcuno e prendere un oggetto sono il
            // contrario dello starsene fermi, e contarli come inazione vorrebbe dire
            // cacciare dalla stanza proprio le persone che hanno fatto qualcosa.
            if (mosso || o.Action is "parla" or "segui" or "prendi" or "esamina") p.StillTurns = 0;
            else p.StillTurns++;

            RememberAction(o, daStanza, mosso, perId);
            p.PreviousNote = $"Al turno {report.Turn} era in {daStanza} e {o.Summary(_s)}.";
        }

        // Le conversazioni, nella cronaca: una volta sola per coppia, perche' A che parla
        // con B e B che parla con A sono lo stesso scambio visto dai due lati.
        var fatte = new HashSet<string>();

        // Di battuta ne ha una sola per turno: se finisce in due conversazioni -- parla
        // con uno mentre un altro parla con lui -- a video la ripeterebbe parola per
        // parola, e sembrerebbe un disco rotto invece di una persona.
        var dette = new HashSet<string>();

        void Dice(Participant chi, Participant a_chi, string battuta)
        {
            if (battuta.Length == 0 || !dette.Add(chi.Character.Id)) return;
            _s.RecordSpeech(chi.Character, a_chi.Character, battuta);
        }

        foreach (var o in report.Outcomes.Where(o => o.Action == "parla" && o.TargetId.Length > 0))
        {
            if (!perId.TryGetValue(o.TargetId, out var altro)) continue;

            string a = o.Who.Character.Id, b = o.TargetId;
            if (!fatte.Add(string.CompareOrdinal(a, b) < 0 ? $"{a}|{b}" : $"{b}|{a}")) continue;

            // La battuta dell'altro c'e' anche se non e' stato lui ad attaccare discorso:
            // l'aveva in bocca comunque, ed era nella stanza. Non e' un botta e risposta
            // vero -- nessuno dei due ha sentito l'altro prima di parlare.
            // shortcut: due battute affiancate invece di un dialogo; per farne uno vero
            // serve una chiamata al modello dopo le decisioni, e su una macchina sola
            // quella ricarica sfratta Rizzo dalla VRAM (vedi docs/03).
            Dice(o.Who, altro.Who, o.Line);
            Dice(altro.Who, o.Who, altro.Line);
        }

        // Gli incontri si registrano a movimento finito: è chi si ritrova nella stessa
        // stanza alla fine del turno ad essersi visto, ed è da qui che nascono gli alibi.
        foreach (var gruppo in _s.Participants
                     .Where(p => p.Alive)
                     .GroupBy(p => (p.FloorId, p.RoomId))
                     .Where(g => g.Count() > 1))
        {
            var presenti = gruppo
                .Select(p => (p.Character.Id, p.Character.DisplayName))
                .ToList();

            _s.Memory.RecordEncounter(
                presenti, report.Turn, _s.Chapter,
                gruppo.Key.FloorId, gruppo.Key.RoomId,
                RoomName(gruppo.Key.FloorId, gruppo.Key.RoomId));
        }
    }

    /// <summary>Quel che il personaggio si porta via del proprio turno.</summary>
    private void RememberAction(
        TurnOutcome o, string daStanza, bool mosso, Dictionary<string, TurnOutcome> perId)
    {
        string id = o.Who.Character.Id;
        string stanzaOra = RoomName(o.Who.FloorId, o.Who.RoomId);

        switch (o.Action)
        {
            case "parla":
                var altroP = _s.Participants.FirstOrDefault(x => x.Character.Id == o.TargetId);
                string altro = altroP?.Character.DisplayName ?? "qualcuno";
                string tema = RizzoTurn.TopicWords(o.Topic);

                // Le parole, non solo il fatto che si siano parlati: una conversazione di
                // cui non resta niente non cambia i sospetti di nessuno.
                string suaBattuta = perId.TryGetValue(o.TargetId, out var risposta) ? risposta.Line : "";

                // Lo ricordano tutti e due, ciascuno dal proprio lato.
                _s.Memory.Private(id, Fact(o, FactKind.Conversazione,
                    $"hai parlato con {altro} di {tema} in {daStanza}" + Said(suaBattuta),
                    0.45f, o.TargetId));

                if (o.TargetId.Length > 0)
                    _s.Memory.Private(o.TargetId, Fact(o, FactKind.Conversazione,
                        $"{o.Who.Character.DisplayName} ti ha parlato di {tema} in {daStanza}"
                        + Said(o.Line),
                        0.45f, id));
                break;

            case "perquisisci":
            {
                // Gli oggetti si vedono da subito, quindi frugare non «scopre» nulla di
                // nuovo: fissa nella memoria cosa la stanza tiene, che è ciò che serve a
                // chi pensa a cosa prendere. Se non c'è nulla, dirlo è più onesto che
                // scrivere una scoperta che non c'è stata.
                var cose = _s.ItemsIn(o.Who.RoomId);
                _s.Memory.Private(id, Fact(o, FactKind.Scoperta,
                    cose.IsEmpty
                        ? $"hai frugato in {daStanza} senza trovare niente di rilevante"
                        : $"hai frugato in {daStanza}: c'è {string.Join(", ", cose.Items.Select(i => i.Name))}",
                    0.3f));
                break;
            }

            case "prendi":
            {
                // Le decisioni sono simultanee: se due mani hanno scelto lo stesso oggetto,
                // la seconda non lo trova più. Remove lo dice da solo.
                var item = _s.ItemsIn(o.Who.RoomId).Remove(o.ItemId);
                if (item != null)
                {
                    o.Who.Inventory.Add(item);
                    _s.Memory.Private(id, Fact(o, FactKind.Scoperta,
                        $"hai preso {item.Name} in {daStanza}", 0.5f));
                }
                else
                    _s.Memory.Private(id, Fact(o, FactKind.Scoperta,
                        $"volevi prendere {ItemCatalog.Find(o.ItemId)?.Name ?? o.ItemId} in {daStanza}, "
                        + "ma non c'era più: qualcuno si è fatto avanti prima", 0.3f));
                break;
            }

            case "esamina":
            {
                var item = _s.ItemsIn(o.Who.RoomId).Items.FirstOrDefault(i => i.Id == o.ItemId)
                        ?? o.Who.Inventory.Items.FirstOrDefault(i => i.Id == o.ItemId);
                if (item != null)
                {
                    string dove = _s.ItemsIn(o.Who.RoomId).Items.Any(i => i.Id == o.ItemId)
                        ? $"giace in {daStanza}"
                        : "porti con te";
                    string desc = item.Description.Length > 0 ? $": {item.Description}" : "";
                    _s.Memory.Private(id, Fact(o, FactKind.Scoperta,
                        $"hai esaminato {item.Name}, che {dove}{desc}", 0.35f));
                }
                break;
            }

            case "appostati":
                _s.Memory.Private(id, Fact(o, FactKind.Spostamento,
                    $"sei rimasto in {daStanza} a guardare chi passava", 0.25f));
                break;

            default:
                if (mosso)
                    _s.Memory.Private(id, Fact(o, FactKind.Spostamento,
                        $"sei andato da {daStanza} a {stanzaOra}", 0.2f));
                break;
        }

        if (mosso && o.Action is "parla" or "segui")
            _s.Memory.Private(id, Fact(o, FactKind.Spostamento,
                $"sei andato da {daStanza} a {stanzaOra}", 0.2f));
    }

    /// <summary>
    /// La coda del ricordo: cosa ha detto l'altro, troncata. Il tetto non e' prudenza
    /// generica — la memoria entra nel prompt con un budget di token fisso, e una battuta
    /// lunga ruberebbe lo spazio a dieci ricordi piu' vecchi.
    /// </summary>
    private static string Said(string line)
    {
        line = line.Trim();
        if (line.Length == 0) return "";
        if (line.Length > 180) line = line[..180].TrimEnd() + "…";
        return $"; ti ha detto: «{line}»";
    }

    private MemoryFact Fact(TurnOutcome o, FactKind kind, string text, float weight, string about = "") => new()
    {
        Turn = _s.Turn,
        Chapter = _s.Chapter,
        Kind = kind,
        Text = text,
        Weight = weight,
        AboutId = about,
        FloorId = o.Who.FloorId,
        RoomId = o.Who.RoomId,
    };

    private string RoomName(string floorId, string roomId) =>
        _s.FindFloor(floorId)?.Find(roomId)?.Name ?? roomId;

    // ---------------------------------------------------------------- contesto

    /// <summary>
    /// Cosa questo personaggio vede adesso. È l'unico punto in cui si decide cosa sa:
    /// tutto ciò che non finisce qui dentro, per lui non esiste.
    /// </summary>
    public TurnContext BuildContext(Participant p)
    {
        var floor = _s.FindFloor(p.FloorId);
        var room = floor?.Find(p.RoomId);

        var presenti = _s.Participants
            .Where(x => x.Alive && x != p && x.FloorId == p.FloorId && x.RoomId == p.RoomId)
            .Select(x => x.Character)
            .ToList();

        var raggiungibili = room == null
            ? new List<RoomRef>()
            : MapData.Reachable(_s.Floors, p.FloorId, p.RoomId)
                .Select(r => new RoomRef(r.FloorId, r.RoomId,
                    _s.FindFloor(r.FloorId)?.Find(r.RoomId)?.Name ?? r.RoomId))
                .ToList();

        var memoria = _s.Memory.For(p.Character.Id);
        bool piega = memoria.NeedsFold(_s.Turn, TokenBudget.RizzoMemoryBudget);
        var piegabili = piega ? memoria.Foldable(_s.Turn) : Array.Empty<MemoryFact>();

        var roomItems = _s.ItemsIn(p.RoomId).Items.ToList();
        var carriedItems = p.Inventory.Items.ToList();

        return new TurnContext
        {
            Self = p.Character,
            Phase = _s.CurrentPhase,
            Chapter = _s.Chapter,
            Turn = _s.Turn,
            ClockHour = _s.ClockHour,
            FloorName = floor?.Name ?? "",
            RoomName = room?.Name ?? "",
            RoomDescription = room?.Description ?? "",
            Affordances = room?.Affordances ?? Affordance.None,
            RoomItems = roomItems,
            CarriedItems = carriedItems,
            VisibleWeapons = ArmiVisibili(roomItems, carriedItems),
            Present = presenti,
            Reachable = raggiungibili,
            LastThought = p.LastThought,
            TurnsToTrial = _s.TurnsToTrial,
            NeedsSynopsis = piega && piegabili.Count > 0,
            FoldFromTurn = piegabili.Count > 0 ? piegabili.Min(f => f.Turn) : 0,
            FoldThroughTurn = piegabili.Count > 0 ? piegabili.Max(f => f.Turn) : 0,
        };
    }

    /// <summary>
    /// Le armi presenti fra due liste di oggetti, coi contenitori espansi: il kit si
    /// porta intero, e ciò che contiene è un'arma tanto quanto lui. Un solo livello di
    /// contenimento — nessun pacchetto ha contenitori dentro contenitori.
    /// </summary>
    private static List<Item> ArmiVisibili(IReadOnlyList<Item> stanza, IReadOnlyList<Item> tasca)
    {
        var perId = new Dictionary<string, Item>();
        foreach (var i in stanza.Concat(tasca))
        {
            if (i.IsWeapon) perId.TryAdd(i.Id, i);
            foreach (string inside in i.Contains)
                if (ItemCatalog.Find(inside) is { IsWeapon: true } arma)
                    perId.TryAdd(arma.Id, arma);
        }
        return perId.Values.OrderBy(i => i.Name).ToList();
    }
}
