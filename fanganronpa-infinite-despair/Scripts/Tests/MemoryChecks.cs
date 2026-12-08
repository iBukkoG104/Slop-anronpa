using System.Collections.Generic;
using System.Linq;
using Godot;
using Fanganronpa.Core;

namespace Fanganronpa.Tests;

/// <summary>
/// Verifica la memoria dei personaggi. Le due cose che contano davvero: che il budget di
/// token <b>non venga mai sfondato</b> (Rizzo-Flow non tronca, risponde 422 e il turno si
/// perde) e che <b>un fatto arrivi solo a chi l'ha visto</b>, perché è l'unica cosa che
/// tiene in piedi il mistero.
/// </summary>
public static class MemoryChecks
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
        GD.Print("== Memoria");

        CheckRemember();
        CheckBudget();
        CheckPriority();
        CheckFold();
        CheckPinned();
        CheckRegole();
        CheckDistribution();
        CheckTokenEstimate();

        GD.Print(_failures == 0 ? "   memoria: tutto ok" : $"   memoria: {_failures} problemi");
        return _failures;
    }

    private static MemoryFact Fact(int turn, string text, FactKind kind = FactKind.Incontro,
                                   float weight = 0.5f, string about = "") => new()
    {
        Turn = turn, Kind = kind, Text = text, Weight = weight, AboutId = about, RoomId = "cucina",
    };

    private static void CheckRemember()
    {
        var m = new CharacterMemory("makoto");
        m.Remember(Fact(1, "hai visto Kyoko", about: "kyoko"));
        m.Remember(Fact(1, "hai visto Kyoko", about: "kyoko"));   // identico
        Check(m.Facts.Count == 1, "un fatto identico nello stesso turno non viene ricordato due volte");

        m.Remember(Fact(2, "hai visto Kyoko", about: "kyoko"));
        Check(m.Facts.Count == 2, "lo stesso fatto in un turno diverso è un fatto nuovo");

        Check(m.About("kyoko").Count() == 2, "si può chiedere tutto ciò che riguarda qualcuno");
        Check(m.LastSaw("kyoko")?.Turn == 2, "l'ultimo avvistamento è il piu' recente");
        Check(m.LastSaw("leon") == null, "chi non si è mai visto non ha un ultimo avvistamento");
        Check(m.Since(2).Count() == 1, "si possono chiedere i fatti da un turno in poi");
    }

    private static void CheckBudget()
    {
        var m = new CharacterMemory("makoto");
        for (int t = 1; t <= 300; t++)
            m.Remember(Fact(t, $"turno {t}: hai visto qualcuno fare qualcosa di poco interessante"));

        // Il punto dell'intero esercizio: non sfondare mai, per nessun tetto.
        foreach (int budget in new[] { 50, 200, 800, TokenBudget.RizzoMemoryBudget })
        {
            string reso = m.Render(budget);
            int stimato = TokenBudget.Estimate(reso);
            Check(stimato <= budget,
                $"con un tetto di {budget} token la memoria resa ne occupa {stimato}");
        }

        Check(m.Render(0) == "", "un tetto a zero produce memoria vuota, non un errore");

        // Anche con una sinossi lunghissima il tetto regge.
        m.ApplySynopsis(string.Join(" ", Enumerable.Repeat("Ricordi confusi di giorni lontani.", 400)), 250);
        foreach (int budget in new[] { 100, 600, 2000 })
        {
            int stimato = TokenBudget.Estimate(m.Render(budget));
            Check(stimato <= budget,
                $"con una sinossi enorme e tetto {budget}, la resa ne occupa {stimato}");
        }
    }

    private static void CheckPriority()
    {
        var m = new CharacterMemory("makoto");
        m.Remember(Fact(1, "una cosa vecchia e irrilevante", weight: 0.1f));
        m.Remember(Fact(2, "un'altra cosa vecchia", weight: 0.1f));
        m.Remember(Fact(20, "HAI TROVATO IL CADAVERE DI LEON", FactKind.Morte, 1.0f, "leon"));
        m.Remember(Fact(20, "sei passato per il corridoio", FactKind.Spostamento, 0.05f));

        // Un tetto stretto deve tenere il presente, non il passato remoto.
        string stretto = m.Render(40);
        Check(stretto.Contains("CADAVERE"),
            "con poco spazio sopravvive il fatto recente e grave, non quello vecchio e irrilevante");
        Check(!stretto.Contains("irrilevante"), "il fatto vecchio e leggero viene lasciato fuori");

        // A parità di turno vince il peso.
        var m2 = new CharacterMemory("kyoko");
        m2.Remember(Fact(5, "dettaglio trascurabile", FactKind.Spostamento, 0.05f));
        m2.Remember(Fact(5, "scoperta decisiva", FactKind.Scoperta, 0.95f));
        string r2 = m2.Render(20);
        Check(r2.Contains("decisiva"), "a parità di turno passa prima il fatto che pesa di piu'");

        // L'ordine mostrato resta cronologico, anche se la selezione è a ritroso.
        var m3 = new CharacterMemory("leon");
        m3.Remember(Fact(1, "prima"));
        m3.Remember(Fact(2, "poi"));
        m3.Remember(Fact(3, "infine"));
        string r3 = m3.Render(500);
        Check(r3.IndexOf("prima") < r3.IndexOf("poi") && r3.IndexOf("poi") < r3.IndexOf("infine"),
            "i fatti vengono mostrati in ordine cronologico");

        // La sinossi viene prima dei fatti: è il contesto in cui i fatti si leggono.
        var m4 = new CharacterMemory("toko");
        m4.ApplySynopsis("Nei primi giorni ti sei legata a Komaru.", 5);
        m4.Remember(Fact(10, "hai discusso con Byakuya"));
        string r4 = m4.Render(500);
        Check(r4.IndexOf("Komaru") < r4.IndexOf("Byakuya"), "la sinossi precede i fatti recenti");
    }

    private static void CheckFold()
    {
        var m = new CharacterMemory("makoto");
        for (int t = 1; t <= 20; t++) m.Remember(Fact(t, $"fatto del turno {t}"));
        m.Remember(Fact(8, "Sayaka è morta", FactKind.Morte, 1.0f, "sayaka"));

        var piegabili = m.Foldable(currentTurn: 20, keepRecentTurns: 5);
        Check(piegabili.All(f => f.Turn < 15), "si piega solo ciò che è piu' vecchio della finestra recente");
        Check(piegabili.Count > 0, "a turno 20 c'è materiale da piegare");

        m.FoldWithoutModel(currentTurn: 20, keepRecentTurns: 5);

        Check(m.Synopsis.Length > 0, "il compattamento di ripiego produce una sinossi");
        Check(m.Facts.All(f => f.Turn >= 15 || f.Kind == FactKind.Morte),
            "dopo il compattamento restano solo i fatti recenti, e le morti");
        Check(m.Facts.Any(f => f.Kind == FactKind.Morte && f.Turn == 8),
            "una morte non viene mai piegata via: ci si torna per tutta la partita");
        Check(m.Synopsis.Contains("turno 3"), "i fatti piegati finiscono nella sinossi, non nel nulla");

        // Il compattamento deve servire a qualcosa: meno token di prima.
        var grande = new CharacterMemory("kyoko");
        for (int t = 1; t <= 200; t++)
            grande.Remember(Fact(t, $"al turno {t} hai osservato qualcosa di mediamente interessante"));
        int prima = grande.EstimateFull();
        grande.FoldWithoutModel(currentTurn: 200);
        Check(grande.EstimateFull() < prima, "dopo il compattamento la memoria occupa meno di prima");

        // Il rischio vero: la sinossi che si riaccumula a ogni compattamento finché
        // sfonda il contesto. Una partita lunga ne fa decine.
        var lunga = new CharacterMemory("hajime");
        int turno = 0;
        for (int giro = 0; giro < 15; giro++)
        {
            for (int k = 0; k < 30; k++)
            {
                turno++;
                lunga.Remember(Fact(turno, $"al turno {turno} è successo qualcosa di discreto interesse",
                                    FactKind.Scoperta, 0.6f));
            }
            lunga.FoldWithoutModel(currentTurn: turno);
        }

        Check(lunga.EstimateFull() <= TokenBudget.RizzoMemoryBudget,
            $"dopo 15 compattamenti la memoria resta nel budget (occupa {lunga.EstimateFull()})");
        Check(TokenBudget.Estimate(lunga.Render(TokenBudget.RizzoMemoryBudget))
              <= TokenBudget.RizzoMemoryBudget,
            "e la resa col tetto di Rizzo ci sta comunque dentro");

        var vuota = new CharacterMemory("leon");
        vuota.FoldWithoutModel(currentTurn: 1);
        Check(vuota.Synopsis == "", "compattare una memoria senza passato non inventa una sinossi");

        Check(new CharacterMemory("x").NeedsFold(1, 4000) == false,
            "una memoria vuota non ha bisogno di essere compattata");
    }

    /// <summary>
    /// La meta' esatta della memoria ibrida: ciò che cade in una finestra critica non viene
    /// riscritto da nessuno, nemmeno dal modello. È la condizione perché un alibi di dieci
    /// turni fa sia ancora ispezionabile al processo.
    /// </summary>
    /// <summary>
    /// Le regole dette da Monokuma non si dimenticano <b>mai</b>. Non è un vezzo: sono il
    /// movente. Un personaggio che ha scordato che da lì si esce uccidendo non ucciderà
    /// mai, e la partita si ferma da sola senza che nessun errore si veda.
    /// </summary>
    private static void CheckRegole()
    {
        var m = new CharacterMemory("makoto");
        m.Remember(Monokuma.OpeningFact());

        // Venti turni di niente, e poi si compatta: il resto può andarsene, le regole no.
        for (int t = 1; t <= 20; t++) m.Remember(Fact(t, $"fatto del turno {t}"));

        Check(m.IsPinned(Monokuma.OpeningFact()), "il discorso di Monokuma è protetto");
        Check(!m.Foldable(21, 5).Any(f => f.Kind == FactKind.Regola),
            "e il compattamento non lo mette fra le cose piegabili");

        m.FoldWithModel("Sono passati dei giorni e non è successo granché.", 21);

        Check(m.Facts.Any(f => f.Kind == FactKind.Regola),
            "dopo il compattamento le regole ci sono ancora");
        Check(m.Render(4000).Contains("Monokuma"),
            "e restano scritte nel prompt del personaggio");
    }

    private static void CheckPinned()
    {
        var m = new CharacterMemory("makoto");
        for (int t = 1; t <= 20; t++) m.Remember(Fact(t, $"fatto del turno {t}"));
        m.Protect(7, 9, "omicidio di Sayaka");

        Check(m.IsPinned(Fact(8, "x")), "un fatto dentro la finestra è protetto");
        Check(!m.IsPinned(Fact(6, "x")), "uno fuori no");
        Check(m.IsPinned(Fact(3, "x", FactKind.Morte)), "una morte è protetta sempre, finestra o no");

        var piegabili = m.Foldable(currentTurn: 20, keepRecentTurns: 5);
        Check(piegabili.All(f => f.Turn < 7 || f.Turn > 9),
            "i fatti protetti non sono piegabili");

        m.FoldWithoutModel(currentTurn: 20, keepRecentTurns: 5);
        Check(m.Facts.Count(f => f.Turn >= 7 && f.Turn <= 9) == 3,
            "e dopo il compattamento sono ancora tutti e tre, letterali");

        // Una finestra dichiarata due volte non raddoppia.
        m.Protect(7, 9, "di nuovo");
        Check(m.CriticalWindows.Count == 1, "la stessa finestra non si somma a sé stessa");
        m.Protect(9, 7, "all'incontrario");
        Check(m.CriticalWindows.Count == 1, "e nemmeno scritta al contrario");

        // In investigazione i protetti passano davanti: con poco spazio si tiene l'alibi,
        // non il corridoio attraversato un istante fa.
        var stretta = new CharacterMemory("kyoko");
        for (int t = 1; t <= 60; t++)
            stretta.Remember(Fact(t, $"al turno {t} sei passata da un corridoio qualunque",
                                  FactKind.Spostamento, 0.2f));
        stretta.Protect(5, 6, "omicidio");
        stretta.Remember(Fact(5, "hai visto Leon uscire dal bagno di corsa", FactKind.Incontro, 0.9f, "leon"));

        string normale = stretta.Render(220);
        string processo = stretta.Render(220, pinnedFirst: true);
        Check(!normale.Contains("uscire dal bagno"),
            "col budget stretto la resa normale tiene il presente");
        Check(processo.Contains("uscire dal bagno"),
            "e quella del processo tiene il fatto protetto");

        // Niente piega a vuoto: una memoria tutta protetta non chiede di compattare in
        // eterno, altrimenti si pagherebbe una chiamata al modello a ogni turno per nulla.
        var tutta = new CharacterMemory("leon");
        tutta.Protect(1, 100, "capitolo intero sotto indagine");
        for (int t = 1; t <= 60; t++)
            tutta.Remember(Fact(t, $"al turno {t} è successo qualcosa di molto rilevante", FactKind.Scoperta, 0.9f));
        Check(tutta.NeedsFold(60, 500) == false,
            "una memoria senza niente di piegabile non chiede di essere compattata");

        // Le finestre valgono anche per chi entra in scena dopo che sono state dichiarate.
        var book = new MemoryBook();
        book.ProtectWindow(7, 9, "omicidio di Sayaka");
        Check(book.For("arrivata-dopo").CriticalWindows.Count == 1,
            "una memoria creata dopo la dichiarazione eredita la finestra critica");
    }

    private static void CheckDistribution()
    {
        var book = new MemoryBook();

        // Solo chi era presente ricorda. È ciò che rende possibile il mistero.
        book.Witnessed(new[] { "makoto", "kyoko" }, Fact(5, "avete sentito un rumore"));
        Check(book.For("makoto").Facts.Count == 1, "il testimone ricorda");
        Check(book.For("kyoko").Facts.Count == 1, "anche l'altro testimone ricorda");
        Check(book.For("byakuya").Facts.Count == 0,
            "chi non era presente NON ricorda: senza questo, l'assassino sarebbe noto subito");

        book.Private("kyoko", Fact(6, "hai notato una macchia sul pavimento", FactKind.Scoperta, 0.9f));
        Check(book.For("kyoko").Facts.Count == 2, "un fatto privato resta di chi lo possiede");
        Check(book.For("makoto").Facts.Count == 1, "e non si propaga agli altri");

        var tutti = new[] { "makoto", "kyoko", "byakuya" };
        book.Announce(tutti, Fact(7, "Monokuma annuncia un movente", FactKind.Annuncio, 0.8f));
        Check(tutti.All(id => book.For(id).Facts.Any(f => f.Kind == FactKind.Annuncio)),
            "un annuncio lo sanno tutti, assenti compresi");
        Check(book.For("byakuya").Facts.Single().Public,
            "un annuncio risulta pubblico");

        // Gli incontri: ciascuno ricorda gli altri, mai sé stesso.
        var book2 = new MemoryBook();
        book2.RecordEncounter(
            new List<(string, string)> { ("makoto", "Makoto"), ("kyoko", "Kyoko"), ("leon", "Leon") },
            turn: 3, chapter: 1, floorId: "dorm1", roomId: "caffetteria", roomName: "Caffetteria");

        Check(book2.For("makoto").Facts.Count == 2, "in tre, ciascuno ricorda gli altri due");
        Check(book2.For("makoto").Facts.All(f => f.AboutId != "makoto"),
            "nessuno ricorda di aver visto sé stesso");
        Check(book2.For("makoto").LastSaw("kyoko") != null, "l'incontro è interrogabile per persona");
        Check(book2.For("leon").Facts.All(f => f.RoomId == "caffetteria"),
            "l'incontro porta con sé il luogo: senza, non regge nessun alibi");

        var solo = new MemoryBook();
        solo.RecordEncounter(new List<(string, string)> { ("makoto", "Makoto") },
            turn: 1, chapter: 1, floorId: "dorm1", roomId: "cucina", roomName: "Cucina");
        Check(solo.For("makoto").Facts.Count == 0, "chi è da solo non incontra nessuno");
    }

    private static void CheckTokenEstimate()
    {
        Check(TokenBudget.Estimate("") == 0, "il vuoto non costa token");
        Check(TokenBudget.Estimate("ciao") > 0, "del testo costa qualcosa");

        // La stima deve essere prudente: meglio sovrastimare il costo che scoprire il
        // limite di Rizzo con un 422.
        string frase = "Makoto Naegi ha visto Kyoko Kirigiri nella biblioteca al turno dodici.";
        Check(TokenBudget.Estimate(frase) >= frase.Split(' ').Length,
            "la stima non scende sotto il numero di parole");

        Check(TokenBudget.RizzoMemoryBudget < TokenBudget.RizzoContext,
            "il budget della memoria lascia spazio a domande e risposta");
        Check(TokenBudget.RizzoMemoryBudget > 0, "e resta comunque dello spazio utile");
    }
}
