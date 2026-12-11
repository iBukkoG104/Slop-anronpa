using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Fanganronpa.Core;
using Fanganronpa.Core.Llm;
using Fanganronpa.Data;

namespace Fanganronpa.Tests;

/// <summary>
/// Verifica il prompt verso il modello cloud. Tre cose contano davvero, e sono tutte cose
/// che un prompt sbagliato rompe in silenzio:
///
/// <list type="number">
/// <item><b>Isolamento</b>: nel prompt di un personaggio non finisce niente che sappia solo
/// un altro. È l'asimmetria di informazione su cui si regge il mistero, e si rompe con una
/// riga distratta.</item>
/// <item><b>Il travestimento tiene</b>: il nome vero di chi è travestito non compare mai nel
/// prompt di qualcun altro. L'invariante di identità del roster non serve a niente se poi il
/// prompt lo spiffera.</item>
/// <item><b>Budget</b>: la memoria resa sta nel tetto, e il prompt non cresce senza
/// limite.</item>
/// </list>
/// </summary>
public static class PromptChecks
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
        GD.Print("== Prompt cloud");

        CheckIsolation();
        CheckDisguise();
        CheckSynopsisRequest();
        CheckVocabulary();
        CheckBudget();
        CheckOrario();
        CheckRoundTrip();
        CheckRealMap();
        CheckChatReply();

        GD.Print(_failures == 0 ? "   prompt: tutto ok" : $"   prompt: {_failures} problemi");
        return _failures;
    }

    // ---------------------------------------------------------------- chat privata

    /// <summary>
    /// La richiesta di risposta della chat privata: porta la persona del personaggio
    /// (lo stesso blocco del turno, travestimento compreso), la conversazione col nome
    /// di chi parla, e chiede una battuta corta in testo, non in JSON.
    /// </summary>
    private static void CheckChatReply()
    {
        var chi = new CharacterDefinition
        {
            Id = "test", DisplayName = "Junko Enoshima", TrueName = "Junko Enoshima",
            PackageId = "test",
        };
        var scambi = new List<SpokenThought>
        {
            new(null, "Ciao Junko, qui Monokuma.", 3, 1) { Spoken = true, Privato = true, To = chi },
        };

        var req = ChatReply.Build(chi, scambi, "modello-di-prova");
        Check(req.Model == "modello-di-prova", "la chat usa il modello indicato");
        Check(req.System.Contains("battuta"), "le istruzioni chiedono una battuta");
        Check(req.User.Contains("Ti chiami Junko Enoshima"),
            "il prompt porta la persona del personaggio");
        Check(req.User.Contains("Monokuma: «Ciao Junko, qui Monokuma.»"),
            "e la conversazione finora, col nome di chi parla");
        Check(req.MaxTokens == ChatReply.MaxTokens,
            "la risposta è corta: è una battuta, non un pensiero");
        Check(!req.Json, "la risposta è testo, non JSON");

        // Un travestito risponde come si presenta, non col nome vero: il blocco persona
        // è quello del turno, e deve reggere uguale qui.
        var travestito = new CharacterDefinition
        {
            Id = "mukuro", DisplayName = "Junko Enoshima", TrueName = "Mukuro Ikusaba",
            PackageId = "test",
        };
        Check(ChatReply.Build(travestito, scambi).User.Contains("ti presenti come «Junko Enoshima»"),
            "il travestito risponde con l'identità presentata");
    }

    // ---------------------------------------------------------------- mappa vera

    /// <summary>
    /// Il prompt costruito sulla <b>planimetria vera</b>, non su stanze inventate dal test.
    ///
    /// <para>Serve perché la mappa parla per id — le stanze degli studenti si chiamano
    /// <c>stanza-dr-thh-makoto</c> e i corridoi <c>corrdorm1</c> — e un id che scivola nel
    /// prompt non fa fallire niente: produce solo un modello che legge una sigla e un
    /// personaggio che risponde peggio. Qui si verifica che dalla mappa escano nomi.</para>
    /// </summary>
    private static void CheckRealMap()
    {
        var pkg = PackageLoader.ScanPackages().FirstOrDefault(p => p.Id == "dr-thh");
        if (pkg == null) { GD.Print("   (mappa vera: pacchetto dr-thh assente, salto)"); return; }

        var rng = new RandomNumberGenerator();
        rng.Seed = 4242;
        var roster = RosterBuilder.Build(pkg, 6, rng);
        var floors = MapData.BuildFloors(roster);
        MapData.ApplyChapterUnlocks(floors, 1);

        var self = roster[0];
        var dorm = floors.First(f => f.Id == MapData.StartFloor);
        var stanza = dorm.Find(MapData.StudentRoomId(self));
        Check(stanza != null, "il personaggio ha la sua stanza sulla mappa vera");
        if (stanza == null) return;

        var raggiungibili = MapData.Reachable(floors, dorm.Id, stanza.Id)
            .Select(r => floors.First(f => f.Id == r.FloorId).Find(r.RoomId)!)
            .ToList();

        Check(raggiungibili.Count > 0, "dalla sua stanza si raggiunge qualcosa");

        var ctx = new TurnContext
        {
            Self = self,
            Phase = Phase.Exploration,
            Turn = 1,
            FloorName = dorm.Name,
            RoomName = stanza.Name,
            RoomDescription = stanza.Description,
            Affordances = stanza.Affordances,
            Present = roster.Skip(1).Take(2).ToList(),
            Reachable = raggiungibili.Select(r => new RoomRef(dorm.Id, r.Id, r.Name)).ToList(),
        };

        string prompt = PromptBuilder.UserPrompt(new CharacterMemory(self.Id), ctx);

        Check(prompt.Contains(stanza.Name), "il prompt dice in quale stanza è, col suo nome");
        Check(raggiungibili.All(r => prompt.Contains(r.Name)),
            "e tutte le stanze raggiungibili, coi loro nomi");

        // Il controllo che conta: nessun id della mappa nel prompt, in nessuna forma.
        var idSospetti = new List<string> { stanza.Id, dorm.Id, "corrdorm1", "atrioascensore" };
        idSospetti.AddRange(raggiungibili.Select(r => r.Id));

        foreach (string id in idSospetti.Distinct())
        {
            // Un id che è anche una parola italiana non conta: si cercano le sigle.
            if (!id.Contains('-') && id.Length < 8) continue;
            Check(!prompt.Contains(id), $"nessun id della mappa nel prompt (trovato «{id}»)");
        }

        Check(!prompt.Contains(self.Id) || self.Id == self.DisplayName,
            "e nemmeno l'id del personaggio");
    }

    // ---------------------------------------------------------------- materiale

    private static CharacterDefinition Def(
        string id, string display, string trueName = "", string secret = "") => new()
    {
        Id = id,
        DisplayName = display,
        TrueName = trueName.Length > 0 ? trueName : display,
        DisplayUltimate = "Ultimate Test Subject",
        SecretUltimate = secret,
        Description = $"Descrizione di {display}.",
        Backstory = $"Passato di {display}.",
        Behaviour = $"Si comporta come {display}.",
        PackageId = "test",
    };

    private static TurnContext Ctx(
        CharacterDefinition self,
        Phase phase = Phase.Exploration,
        IReadOnlyList<CharacterDefinition>? present = null,
        bool needsSynopsis = false) => new()
    {
        Self = self,
        Phase = phase,
        Chapter = 1,
        Turn = 12,
        FloorName = "Primo piano",
        RoomName = "Cucina",
        RoomDescription = "Acciaio e piastrelle. Il bancone divide la cucina dalla caffetteria.",
        Affordances = Affordance.Weapon | Affordance.Blade | Affordance.Soundproof,
        Present = present ?? Array.Empty<CharacterDefinition>(),
        Reachable = new[]
        {
            new RoomRef("scuola1", "caffetteria", "Caffetteria"),
            new RoomRef("scuola1", "dispensa", "Dispensa"),
        },
        NeedsSynopsis = needsSynopsis,
        FoldFromTurn = 1,
        FoldThroughTurn = 7,
    };

    private static MemoryFact Fact(int turn, string text, FactKind kind = FactKind.Incontro,
                                   float weight = 0.5f, string about = "") => new()
    {
        Turn = turn, Kind = kind, Text = text, Weight = weight, AboutId = about, RoomId = "cucina",
    };

    // ---------------------------------------------------------------- isolamento

    /// <summary>
    /// Due personaggi, due memorie, due segreti. Nel prompt di ciascuno deve esserci il
    /// proprio e <b>non</b> quello dell'altro.
    /// </summary>
    private static void CheckIsolation()
    {
        var makoto = Def("makoto", "Makoto Naegi", secret: "sa di essere stato sorteggiato");
        var kyoko = Def("kyoko", "Kyoko Kirigiri", secret: "sa di essere la figlia del preside");

        var mMakoto = new CharacterMemory("makoto");
        mMakoto.Remember(Fact(5, "hai trovato un bottone sotto il lavandino", FactKind.Scoperta, 0.8f));

        var mKyoko = new CharacterMemory("kyoko");
        mKyoko.Remember(Fact(5, "hai letto il fascicolo nell'archivio chiuso", FactKind.Scoperta, 0.8f));

        string pMakoto = PromptBuilder.UserPrompt(mMakoto, Ctx(makoto, present: new[] { kyoko }));
        string pKyoko = PromptBuilder.UserPrompt(mKyoko, Ctx(kyoko, present: new[] { makoto }));

        Check(pMakoto.Contains("bottone sotto il lavandino"),
            "il prompt contiene ciò che il personaggio ricorda");
        Check(!pMakoto.Contains("fascicolo nell'archivio"),
            "il prompt NON contiene ciò che ricorda un altro");
        Check(!pKyoko.Contains("bottone sotto il lavandino"),
            "e vale nei due versi");

        Check(pMakoto.Contains("sorteggiato"),
            "il proprio segreto il personaggio lo sa");
        Check(!pMakoto.Contains("figlia del preside"),
            "il segreto di un altro no, nemmeno se è nella stessa stanza");

        Check(pMakoto.Contains("Kyoko Kirigiri"),
            "chi è presente nella stanza si vede");
        Check(!pMakoto.Contains("Passato di Kyoko"),
            "ma di lei si vede il nome, non la scheda");
    }

    // ---------------------------------------------------------------- travestimento

    /// <summary>
    /// La regola Mukuro/Junko applicata al prompt: lei sa di essere Mukuro, gli altri
    /// leggono solo «Junko Enoshima».
    /// </summary>
    private static void CheckDisguise()
    {
        var mukuro = Def("mukuro-disguise", "Junko Enoshima", trueName: "Mukuro Ikusaba");
        var leon = Def("leon", "Leon Kuwata");

        string suo = PromptBuilder.UserPrompt(new CharacterMemory(mukuro.Id), Ctx(mukuro));
        Check(suo.Contains("Mukuro Ikusaba") && suo.Contains("Junko Enoshima"),
            "chi è travestito sa di esserlo: nel suo prompt ci sono entrambi i nomi");

        string altrui = PromptBuilder.UserPrompt(
            new CharacterMemory(leon.Id), Ctx(leon, present: new[] { mukuro }));

        Check(altrui.Contains("Junko Enoshima"), "gli altri la vedono col nome che usa");
        Check(!altrui.Contains("Mukuro"),
            "e il nome vero non compare MAI nel prompt di un altro");
    }

    // ---------------------------------------------------------------- sinossi

    private static void CheckSynopsisRequest()
    {
        var self = Def("makoto", "Makoto Naegi");
        var m = new CharacterMemory("makoto");
        for (int t = 1; t <= 12; t++) m.Remember(Fact(t, $"fatto del turno {t}"));

        var normale = Ctx(self);
        var piega = Ctx(self, needsSynopsis: true);

        string uNormale = PromptBuilder.UserPrompt(m, normale);
        string uPiega = PromptBuilder.UserPrompt(m, piega);
        string sNormale = PromptBuilder.SystemPrompt(normale);
        string sPiega = PromptBuilder.SystemPrompt(piega);

        Check(!uNormale.Contains("sinossi") && !sNormale.Contains("sinossi"),
            "nei turni normali la sinossi non viene nemmeno nominata");
        Check(uPiega.Contains("sinossi") && sPiega.Contains("\"sinossi\""),
            "nel turno in cui si piega, il campo viene chiesto nel testo e nello schema");
        Check(uPiega.Contains("fra il 1 e il 7"),
            "la richiesta dice quali turni deve coprire");

        var req = PromptBuilder.Build(m, piega, model: "test-model");
        var reqNormale = PromptBuilder.Build(m, normale, model: "test-model");
        Check(req.MaxTokens == reqNormale.MaxTokens + PromptBuilder.SynopsisExtraTokens,
            "e il tetto dei token in uscita si alza, altrimenti la sinossi viene tagliata a metà");
        Check(req.Json && req.Model == "test-model",
            "la richiesta chiede JSON e usa il modello indicato");
    }

    // ---------------------------------------------------------------- vocabolario

    private static void CheckVocabulary()
    {
        var self = Def("makoto", "Makoto Naegi");

        foreach (var phase in new[] { Phase.Exploration, Phase.Investigation, Phase.Convergence, Phase.Trial })
        {
            var ctx = Ctx(self, phase);
            string sys = PromptBuilder.SystemPrompt(ctx);
            var voc = PromptBuilder.Vocabulary(phase);

            Check(voc.Count > 0, $"la fase {phase} ha un vocabolario di azioni");
            Check(voc.All(v => sys.Contains(v.Id)), $"le azioni della fase {phase} sono tutte nel prompt");

            // Misurato: chiederlo al modello dà p = 0.0006. L'omicidio è policy della madre.
            Check(!sys.Contains("uccidi"), $"«uccidi» non è un'azione offerta al modello ({phase})");

            Check(sys.Contains("INTENZIONE CONCRETA"),
                $"il prompt pretende un'intenzione concreta ({phase})");
        }

        // Le azioni di una fase non devono comparire in un'altra: al processo non si
        // perquisisce una stanza.
        string trial = PromptBuilder.SystemPrompt(Ctx(self, Phase.Trial));
        Check(!trial.Contains("perquisisci"), "al Class Trial non si offre di perquisire");

        string esplora = PromptBuilder.SystemPrompt(Ctx(self, Phase.Exploration));
        Check(!esplora.Contains("presenta_prova"), "in esplorazione non si offre di presentare prove");
    }

    // ---------------------------------------------------------------- budget

    private static void CheckBudget()
    {
        var self = Def("makoto", "Makoto Naegi");
        var m = new CharacterMemory("makoto");

        // Una partita lunghissima, senza mai compattare: il caso peggiore.
        for (int t = 1; t <= 400; t++)
            m.Remember(Fact(t, $"al turno {t} hai visto qualcuno fare qualcosa di mediamente notevole"));

        string prompt = PromptBuilder.UserPrompt(m, Ctx(self));
        int tokenMemoria = TokenBudget.Estimate(m.Render(TokenBudget.CloudMemoryBudget));

        Check(tokenMemoria <= TokenBudget.CloudMemoryBudget,
            $"la memoria nel prompt sta nel budget cloud ({tokenMemoria} su {TokenBudget.CloudMemoryBudget})");

        // Il prompt è memoria + scheda + situazione: deve restare dello stesso ordine di
        // grandezza, non crescere coi turni.
        int tokenPrompt = TokenBudget.Estimate(prompt);
        Check(tokenPrompt <= TokenBudget.CloudMemoryBudget * 2,
            $"il prompt intero resta nell'ordine del budget ({tokenPrompt} token)");

        // Il caso del primo turno: nessuna memoria, e il prompt deve dirlo invece di
        // lasciare un buco.
        string primo = PromptBuilder.UserPrompt(new CharacterMemory("x"), Ctx(self));
        Check(primo.Contains("appena cominciata"), "senza memoria il prompt dice che non è successo niente");

        // Le affordance arrivano in parole, non come bandiere.
        Check(prompt.Contains("coltelli"), "le affordance sono tradotte in parole");
        Check(!prompt.Contains("Blade") && !prompt.Contains("Affordance"),
            "e non in nomi di bandiere");
        Check(!PromptBuilder.AffordanceWords(Affordance.Weapon | Affordance.Blade)
                            .Contains("far male"),
            "con un'arma precisa non si dice anche la frase generica");
        Check(PromptBuilder.AffordanceWords(Affordance.Weapon).Contains("far male"),
            "ma con la sola arma generica quella frase serve");
        Check(PromptBuilder.AffordanceWords(Affordance.None).Length == 0,
            "una stanza senza niente non elenca niente");

        // Solo le stanze raggiungibili: desiderare una stanza inesistente è un turno perso.
        Check(prompt.Contains("Caffetteria") && prompt.Contains("Dispensa"),
            "le stanze raggiungibili sono elencate");
        Check(!prompt.Contains("Biblioteca"),
            "e nessuna stanza che non sia raggiungibile");
    }

    // ---------------------------------------------------------------- orologio

    /// <summary>
    /// Il turno non è un giorno: il prompt porta l'ora del giorno e dice che un turno è
    /// un'ora. Senza queste due righe il modello si sveglia ogni turno in un giorno nuovo.
    /// </summary>
    private static void CheckOrario()
    {
        var self = Def("makoto", "Makoto Naegi");
        var ctx = Ctx(self) with { Turn = 11, ClockHour = 22 };

        string sera = PromptBuilder.UserPrompt(new CharacterMemory(self.Id), ctx);
        Check(sera.Contains("22:00"), "il prompt dice che ore sono");
        Check(sera.Contains("Un turno è un'ora"), "e che un turno è un'ora, non un giorno");

        string mattina = PromptBuilder.UserPrompt(
            new CharacterMemory(self.Id), ctx with { Turn = 20, ClockHour = 7 });
        Check(mattina.Contains("07:00"), "anche quando è mattina");
        Check(!sera.Contains("primo giorno"), "e non ricomincia da capo ogni turno");
    }

    // ---------------------------------------------------------------- giro completo

    /// <summary>
    /// Il giro per cui esiste tutto questo: prompt → risposta del modello → sinossi
    /// applicata alla memoria, col ripiego quando la risposta non è utilizzabile.
    /// </summary>
    private static void CheckRoundTrip()
    {
        var m = new CharacterMemory("makoto");
        for (int t = 1; t <= 20; t++) m.Remember(Fact(t, $"fatto del turno {t}"));
        m.Remember(Fact(8, "Sayaka è morta nella sua stanza", FactKind.Morte, 1.0f, "sayaka"));
        m.Protect(7, 9, "omicidio di Sayaka");

        // La risposta come arriva davvero: JSON in un recinto di codice, con un campo in piu'.
        const string risposta = """
            ```json
            {
              "pensiero": "Devo tornare in cucina e controllare quel coltello che manca.",
              "intenzione": "perquisisco la cucina",
              "sinossi": "Dei primi giorni mi resta soprattutto la paura. Sayaka è morta e io non riesco a smettere di pensare che avrei potuto accorgermene. Di Kyoko non capisco niente, ma è la sola che sembri ragionare. Byakuya mi tratta come un ostacolo."
            }
            ```
            """;

        var t2 = ThoughtParser.ParseOne(risposta, "makoto");
        Check(t2.Pensiero.Contains("coltello"), "il pensiero si legge anche dentro un recinto di codice");
        Check(t2.Intenzione.Length > 0, "l'intenzione si legge");
        Check(t2.Sinossi.Contains("Sayaka"), "e ora si legge anche la sinossi");

        bool modello = m.FoldWithModel(t2.Sinossi, currentTurn: 20);
        Check(modello, "una sinossi buona viene applicata");
        Check(m.Synopsis.Contains("Byakuya"), "la prosa del modello è quella che resta");

        Check(m.Facts.Any(f => f.Kind == FactKind.Morte && f.Turn == 8),
            "la morte sopravvive al compattamento del modello");
        Check(m.Facts.Count(f => f.Turn >= 7 && f.Turn <= 9) >= 2,
            "e con essa tutti i fatti della finestra critica: sono la materia del processo");
        Check(m.Facts.All(f => f.Turn >= 15 || (f.Turn >= 7 && f.Turn <= 9)),
            "il resto del passato è stato riscritto in prosa");

        // Il ripiego: il modello non ha risposto, o ha risposto "ok".
        var m2 = new CharacterMemory("kyoko");
        for (int t = 1; t <= 20; t++) m2.Remember(Fact(t, $"fatto del turno {t}"));
        bool conModello = m2.FoldWithModel("", currentTurn: 20);
        Check(!conModello, "una sinossi vuota non vince");
        Check(m2.Synopsis.Length > 0, "ma il passato viene compattato comunque dalla madre");
        Check(m2.Facts.All(f => f.Turn >= 15), "e i fatti vecchi sono stati piegati");

        var m3 = new CharacterMemory("leon");
        for (int t = 1; t <= 20; t++) m3.Remember(Fact(t, $"fatto del turno {t}"));
        m3.FoldWithModel("Ok.", currentTurn: 20);
        Check(!m3.Synopsis.StartsWith("Ok."),
            "e nemmeno una sinossi di due parole: sarebbe perdere venti turni per un «ok»");

        // Il tetto duro: un modello che risponde con un romanzo non sfonda il contesto.
        var m4 = new CharacterMemory("hajime");
        for (int t = 1; t <= 20; t++) m4.Remember(Fact(t, $"fatto del turno {t}"));
        string romanzo = string.Join(" ", Enumerable.Repeat(
            "Mi ricordo di quel giorno e di tutto quello che mi è passato per la testa.", 2000));
        m4.FoldWithModel(romanzo, currentTurn: 20);
        Check(TokenBudget.Estimate(m4.Synopsis) <= TokenBudget.SynopsisMaxTokens,
            $"una sinossi smodata viene riportata nel tetto ({TokenBudget.Estimate(m4.Synopsis)} token)");
        Check(TokenBudget.Estimate(m4.Render(TokenBudget.RizzoMemoryBudget))
              <= TokenBudget.RizzoMemoryBudget,
            "e la memoria resa ci sta comunque nel contesto di Rizzo");
    }
}
