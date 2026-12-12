using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json.Nodes;
using Godot;
using Fanganronpa.Core;
using Fanganronpa.Core.Llm;
using Fanganronpa.Data;

namespace Fanganronpa.Tests;

/// <summary>
/// Gli oggetti nel loop dei turni, offline: <c>prendi</c> sposta davvero da stanza a tasca
/// (anche dentro i contenitori), <c>riponi</c> rimette al loro posto, <c>esamina</c> dichiara
/// il contenuto dei contenitori, e le copie dello stesso tipo si distinguono per seriale.
/// </summary>
public static class OggettiChecks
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
        GD.Print("== Oggetti nel loop");

        var pkg = PackageLoader.ScanPackages().FirstOrDefault(p => p.Id == "dr-thh");
        if (pkg == null) { GD.Print("   (pacchetto dr-thh assente, salto)"); return 0; }

        CheckPrendi(pkg);
        CheckKitIntero(pkg);
        CheckCorsa(pkg);
        CheckEstrai(pkg);
        CheckRiponi(pkg);
        CheckRiponiInStanza(pkg);
        CheckRiponiSeStesso(pkg);
        CheckContenuti(pkg);
        CheckEsamina(pkg);
        CheckEsaminaNonAzzera(pkg);
        CheckPerquisisci(pkg);
        CheckArma(pkg);

        GD.Print(_failures == 0
            ? "   oggetti nel loop: tutto ok"
            : $"   oggetti nel loop: {_failures} problemi");
        return _failures;
    }

    // ---------------------------------------------------------------- fakes (schema di LoopChecks)

    private static GameSession NewSession(CharacterPackage pkg, int size = 6)
    {
        var rng = new RandomNumberGenerator();
        rng.Seed = 777;
        var roster = RosterBuilder.Build(pkg, size, rng);

        var s = new GameSession();
        s.StartSimulation(roster, "prova", pkg);
        return s;
    }

    private static TurnLoop.ThinkDelegate Thinker() =>
        (m, ctx, ct) => Task.FromResult(new CharacterThought
        {
            CharacterId = ctx.Self.Id,
            Pensiero = "Devo capire cosa sta succedendo.",
            Intenzione = "mi guardo intorno",
        });

    private static RizzoAnswer Answer(string id, string scelta) => new()
    {
        Id = id,
        Type = "choice",
        Status = RizzoStatus.Ok,
        Choice = scelta,
        Probabilities = new Dictionary<string, double> { [scelta] = 1.0 },
    };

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

    private static string KitDi(CharacterDefinition c) =>
        c.Sex == Sex.Male ? "base.carpenteryKit" : "base.sewingKit";

    // ---------------------------------------------------------------- verifica

    private static void CheckPrendi(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var p = s.Participants[0];
        p.FloorId = MapData.StartFloor;
        p.RoomId = "cucina";   // cinque coltelli, cinque istanze: la cascata viene posta

        // Il decider risponde col primo coltello, così le asserzioni non dipendono dal campione.
        var sonda = new TurnLoop(s, Thinker(), Decider(_ => new()), new Random(11));
        var primo = sonda.BuildContext(p).Estrattibili
            .First(e => e.Oggetto.Id == "base.kitchenKnife").Oggetto;

        var loop = new TurnLoop(s, Thinker(), Decider(_ => new()
        {
            ["azione"] = "prendi",
            ["oggetto"] = RoomRef.SafeOptionId(primo.InstanceKey),
        }), new Random(11));
        var esiti = loop.RunTurnAsync().GetAwaiter().GetResult();

        Check(esiti.Problems.Count == 0, "una partita di soli «prendi» non ha problemi");
        Check(p.Inventory.Has("base.kitchenKnife"), "un coltello finisce in tasca");
        Check(s.ItemsIn("cucina").Items.Count == 4, "e esce dalla stanza (restano quattro)");
        Check(p.StillTurns == 0, "chi prende qualcosa non è fermo");

        var coltelli = s.ItemsIn("cucina").Items.Concat(p.Inventory.Items)
            .Where(i => i.Id == "base.kitchenKnife").ToList();
        Check(coltelli.Count == 5 && coltelli.Select(i => i.Serial).Distinct().Count() == 5,
            "cinque coltelli, cinque seriali tutti diversi");
        Check(coltelli.Any(i => i.InstanceName.EndsWith("#01")),
            "e la numerazione per tipo parte da #01");

        var esito = esiti.Outcomes.First(o => o.Who == p);
        Check(esito.Action == "prendi" && esito.ItemId.StartsWith("base.kitchenKnife#"),
            "l'esito dice quale istanza è stata presa");
        Check(esito.Summary(s).Contains("si mette in tasca Coltello da cucina"),
            "e la cronaca lo dice in italiano");
        Check(s.Memory.For(p.Character.Id).Facts.Any(f =>
                  f.Kind == FactKind.Scoperta && f.Text.Contains("hai preso Coltello da cucina")),
            "il raccolto finisce nella memoria");

        s.QueueFree();
    }

    /// <summary>Il contenitore si porta intero: il contenuto viaggia con lui.</summary>
    private static void CheckKitIntero(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var p = s.Participants[0];
        var stanza = MapData.StudentRoomId(p.Character);
        var kit = s.ItemsIn(stanza).Items.First(i => i.Id == KitDi(p.Character));

        var loop = new TurnLoop(s, Thinker(), Decider(_ => new()
        {
            ["azione"] = "prendi",
            ["oggetto"] = RoomRef.SafeOptionId(kit.InstanceKey),
        }), new Random(12));
        loop.RunTurnAsync().GetAwaiter().GetResult();

        Check(p.Inventory.Items.Count == 1 && p.Inventory.Has(kit.Id),
            "il kit si porta intero, non scaricato in inventario");
        Check(p.Inventory.Items[0].Contents!.Items.Count == kit.Contains.Count,
            "e il contenuto viaggia con lui, istanza per istanza");
        Check(s.ItemsIn(stanza).IsEmpty, "e la camera resta senza nulla");

        s.QueueFree();
    }

    /// <summary>Le decisioni sono simultanee: due mani sullo stesso oggetto, una torna a casa vuota.</summary>
    private static void CheckCorsa(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var loop = new TurnLoop(s, Thinker(), Decider(_ => new() { ["azione"] = "prendi" }), new Random(13));

        s.Participants[0].RoomId = "cucina";
        s.Participants[1].RoomId = "cucina";

        // La corsa ha senso su UN oggetto solo: la cucina ne ha cinque, e due mani
        // legittime se ne porteranno due. Ne lascio uno, e l'altro resta a mani vuote.
        for (int i = 0; i < 4; i++)
            s.ItemsIn("cucina").Remove("base.kitchenKnife");

        loop.RunTurnAsync().GetAwaiter().GetResult();

        var a = s.Participants[0];
        var b = s.Participants[1];

        Check(s.ItemsIn("cucina").IsEmpty, "l'unico coltello è cambiato di mano");
        Check(a.Inventory.Has("base.kitchenKnife") != b.Inventory.Has("base.kitchenKnife"),
            "uno dei due lo porta via, l'altro no");
        var perdente = a.Inventory.Has("base.kitchenKnife") ? b : a;
        Check(s.Memory.For(perdente.Character.Id).Facts.Any(f => f.Text.Contains("non c'era più")),
            "e chi ha perso la corsa se lo ricorda");

        s.QueueFree();
    }

    /// <summary>«prendi» raggiunge anche ciò che sta DENTRO un contenitore della stanza.</summary>
    private static void CheckEstrai(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var p = s.Participants[0];
        var stanza = MapData.StudentRoomId(p.Character);
        var kit = s.ItemsIn(stanza).Items.First(i => i.Id == KitDi(p.Character));
        var dentro = kit.Contents!.Items.First();

        var sonda = new TurnLoop(s, Thinker(), Decider(_ => new()), new Random(14));
        Check(sonda.BuildContext(p).Estrattibili
                  .Any(e => e.Oggetto.InstanceKey == dentro.InstanceKey
                            && e.Dove == $"dentro {kit.InstanceName}"),
            "la cascata offre i contenuti col «dentro» che dice dove stanno");

        var loop = new TurnLoop(s, Thinker(), Decider(_ => new()
        {
            ["azione"] = "prendi",
            ["oggetto"] = RoomRef.SafeOptionId(dentro.InstanceKey),
        }), new Random(14));
        loop.RunTurnAsync().GetAwaiter().GetResult();

        Check(p.Inventory.Has(dentro.Id), "il contenuto esce dal kit e finisce in tasca");
        Check(kit.Contents!.Items.All(i => i.InstanceKey != dentro.InstanceKey),
            "e non è più dentro");
        Check(s.ItemsIn(stanza).Items.Count == 1, "il kit invece resta in camera");
        Check(s.Memory.For(p.Character.Id).Facts.Any(f =>
                  f.Text.Contains($"hai preso {dentro.InstanceName}")),
            "l'estrazione finisce nella memoria col nome d'istanza");

        s.QueueFree();
    }

    /// <summary>«riponi» rimette in un contenitore ciò che si porta, e le copie dello stesso
    /// tipo convivono dentro con seriali distinti.</summary>
    private static void CheckRiponi(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var p = s.Participants[0];
        var stanza = MapData.StudentRoomId(p.Character);
        var kit = s.ItemsIn(stanza).Items.First(i => i.Id == KitDi(p.Character));

        // Una seconda copia di ciò che il kit contiene già: due aghi, due martelli —
        // è il caso che il seriale serve a distinguere.
        var proto = ItemCatalog.Find(kit.Contains[0])!;
        p.Inventory.Add(proto);
        var copia = p.Inventory.Items.First(i => i.Id == proto.Id);

        var loop = new TurnLoop(s, Thinker(), Decider(_ => new()
        {
            ["azione"] = "riponi",
            ["oggetto"] = RoomRef.SafeOptionId(copia.InstanceKey),
            ["contenitore"] = RoomRef.SafeOptionId(kit.InstanceKey),
        }), new Random(15));
        loop.RunTurnAsync().GetAwaiter().GetResult();

        Check(!p.Inventory.Has(proto.Id), "la copia esce dalla tasca");
        Check(kit.Contents!.Items.Count(i => i.Id == proto.Id) == 2,
            "e finisce nel kit, accanto alla copia che c'era già");
        Check(kit.Contents.Items.Where(i => i.Id == proto.Id).Select(i => i.Serial).Distinct().Count() == 2,
            "le due copie restano distinguibili per seriale");
        Check(s.Memory.For(p.Character.Id).Facts.Any(f =>
                  f.Text.Contains($"hai riposto {copia.InstanceName} in {kit.InstanceName}")),
            "il riposto finisce in memoria");

        s.QueueFree();
    }

    /// <summary>«riponi» col kit in tasca e un secondo kit in camera: due contenitori visibili,
    /// la domanda viene posta davvero, e l'oggetto finisce nel kit della stanza.</summary>
    private static void CheckRiponiInStanza(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var p = s.Participants[0];
        var stanza = MapData.StudentRoomId(p.Character);
        string kitId = KitDi(p.Character);

        // Il kit in tasca è quello di camera, tolto di lì; il secondo kit lo semina qui:
        // servono due contenitori visibili, o la domanda non si porrebbe nemmeno.
        var kitTasca = s.ItemsIn(stanza).Items.First(i => i.Id == kitId);
        s.ItemsIn(stanza).RemoveInstance(kitTasca.InstanceKey);
        p.Inventory.Add(kitTasca);
        s.ItemsIn(stanza).Add(ItemCatalog.Find(kitId)!);
        var kitStanza = s.ItemsIn(stanza).Items
            .First(i => i.Id == kitId && i.InstanceKey != kitTasca.InstanceKey);

        var loop = new TurnLoop(s, Thinker(), Decider(_ => new()
        {
            ["azione"] = "riponi",
            ["oggetto"] = RoomRef.SafeOptionId(kitTasca.InstanceKey),
            ["contenitore"] = RoomRef.SafeOptionId(kitStanza.InstanceKey),
        }), new Random(23));
        var esiti = loop.RunTurnAsync().GetAwaiter().GetResult();

        var esito = esiti.Outcomes.First(o => o.Who == p);
        Check(esito.Action == "riponi", "riporre nel kit che giace in stanza è un'azione che si applica");
        Check(p.Inventory.IsEmpty, "la tasca resta vuota");
        Check(kitStanza.Contents!.Items.Any(i => i.InstanceKey == kitTasca.InstanceKey),
            "e il kit in tasca finisce dentro il kit della stanza");

        s.QueueFree();
    }

    /// <summary>Chi porta solo il proprio kit e ripone: i due ripieghi della madre sceglierebbero
    /// la stessa istanza — il kit dentro se stesso, cancellato dal mondo. Ora decade in «resta».</summary>
    private static void CheckRiponiSeStesso(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var p = s.Participants[0];
        var stanza = MapData.StudentRoomId(p.Character);
        string kitId = KitDi(p.Character);

        var kit = s.ItemsIn(stanza).Items.First(i => i.Id == kitId);
        s.ItemsIn(stanza).RemoveInstance(kit.InstanceKey);
        p.Inventory.Add(kit);   // solo lui in tasca, nessun altro contenitore visibile

        var loop = new TurnLoop(s, Thinker(), Decider(_ => new() { ["azione"] = "riponi" }), new Random(24));
        var esiti = loop.RunTurnAsync().GetAwaiter().GetResult();

        var esito = esiti.Outcomes.First(o => o.Who == p);
        Check(esito.Action == "resta", "riporre il kit dentro se stesso decade in «resta»");
        Check(p.Inventory.Items.Count == 1 && p.Inventory.Has(kitId), "il kit è ancora in tasca");
        Check(kit.Contents!.Items.All(i => i.InstanceKey != kit.InstanceKey),
            "e il kit non contiene se stesso");

        s.QueueFree();
    }

    /// <summary>Il «CONTAINS» che l'autrice ha chiesto: esaminare un contenitore dichiara il contenuto.</summary>
    private static void CheckContenuti(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var p = s.Participants[0];
        var kit = s.ItemsIn(MapData.StudentRoomId(p.Character)).Items.First(i => i.Id == KitDi(p.Character));

        var loop = new TurnLoop(s, Thinker(), Decider(_ => new()
        {
            ["azione"] = "esamina",
            ["oggetto"] = RoomRef.SafeOptionId(kit.InstanceKey),
        }), new Random(16));
        loop.RunTurnAsync().GetAwaiter().GetResult();

        var primo = kit.Contents!.Items[0].InstanceName;
        Check(s.Memory.For(p.Character.Id).Facts.Any(f =>
                  f.Text.Contains($"{kit.Description} CONTAINS: [{primo}")
                  && f.Text.Contains(kit.InstanceName)),
            "esaminare il kit stampa descrizione e CONTAINS col contenuto vero");

        s.QueueFree();
    }

    private static void CheckEsamina(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var p = s.Participants[0];
        p.FloorId = MapData.StartFloor;
        p.RoomId = "cucina";

        // La cascata viene posta (cinque istanze): il decider risponde col primo coltello.
        var sonda = new TurnLoop(s, Thinker(), Decider(_ => new()), new Random(17));
        var primo = sonda.BuildContext(p).Estrattibili
            .First(e => e.Oggetto.Id == "base.kitchenKnife").Oggetto;

        var loop = new TurnLoop(s, Thinker(), Decider(_ => new()
        {
            ["azione"] = "esamina",
            ["oggetto"] = RoomRef.SafeOptionId(primo.InstanceKey),
        }), new Random(17));
        loop.RunTurnAsync().GetAwaiter().GetResult();

        Check(s.Memory.For(p.Character.Id).Facts.Any(f =>
                  f.Kind == FactKind.Scoperta
                  && f.Text.Contains("hai esaminato Coltello da cucina")
                  && f.Text.Contains("molto affilato")),
            "esaminare porta in memoria nome e descrizione dell'oggetto");

        // E ciò che si porta addosso si esamina lo stesso: è nella cascata «oggetto».
        var g = s.Participants[1];
        g.FloorId = MapData.StartFloor;
        g.RoomId = "corrdorm1";   // vuota per costruzione
        g.Inventory.Add(ItemCatalog.Find("base.kitchenKnife")!);
        var secondo = new TurnLoop(s, Thinker(), Decider(_ => new() { ["azione"] = "esamina" }), new Random(18));
        secondo.RunTurnAsync().GetAwaiter().GetResult();

        Check(s.Memory.For(g.Character.Id).Facts.Any(f =>
                  f.Text.Contains("hai esaminato Coltello da cucina")
                  && f.Text.Contains("che porti con te")),
            "anche ciò che è in tasca si può esaminare");

        s.QueueFree();
    }

    /// <summary>«esamina» non cambia niente nel mondo: due turni di fila sullo stesso oggetto
    /// sono due turni fermi, e il contatore dell'inazione lo nota.</summary>
    private static void CheckEsaminaNonAzzera(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var p = s.Participants[0];
        p.FloorId = MapData.StartFloor;
        p.RoomId = "cucina";

        var sonda = new TurnLoop(s, Thinker(), Decider(_ => new()), new Random(25));
        var primo = sonda.BuildContext(p).Estrattibili
            .First(e => e.Oggetto.Id == "base.kitchenKnife").Oggetto;

        var loop = new TurnLoop(s, Thinker(), Decider(_ => new()
        {
            ["azione"] = "esamina",
            ["oggetto"] = RoomRef.SafeOptionId(primo.InstanceKey),
        }), new Random(25));
        loop.RunTurnAsync().GetAwaiter().GetResult();
        loop.RunTurnAsync().GetAwaiter().GetResult();

        Check(p.StillTurns == 2, "due esaminate di fila sono due turni fermi");

        s.QueueFree();
    }

    private static void CheckPerquisisci(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var p = s.Participants[0];
        p.FloorId = MapData.StartFloor;
        p.RoomId = "cucina";
        var loop = new TurnLoop(s, Thinker(), Decider(_ => new() { ["azione"] = "perquisisci" }), new Random(19));
        loop.RunTurnAsync().GetAwaiter().GetResult();

        Check(s.Memory.For(p.Character.Id).Facts.Any(f =>
                  f.Kind == FactKind.Scoperta
                  && f.Text.Contains("hai frugato in Cucina: c'è Coltello da cucina")),
            "frugare fissa in memoria cosa tiene la stanza");

        s.QueueFree();
    }

    private static void CheckArma(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var loop = new TurnLoop(s, Thinker(), Decider(_ => new() { ["azione"] = "resta" }), new Random(20));

        // Ogni camera ha il suo kit: le armi ci sono, anche se il contenitore è l'unico
        // oggetto di primo piano, e sono istanze distinte.
        foreach (var p in s.Participants)
        {
            var ctx = loop.BuildContext(p);
            var kit = ItemCatalog.Find(KitDi(p.Character))!;

            Check(ctx.VisibleWeapons.Count > 0 && ctx.VisibleWeapons.All(w => w.IsWeapon),
                $"{p.Character.ShortName}: il kit offre armi davvero dichiarate");
            Check(ctx.VisibleWeapons.Any(w => kit.Contains.Contains(w.Id)),
                $"{p.Character.ShortName}: le armi escono dal contenitore che le tiene");

            var qs = RizzoTurn.BuildQuestions(p, ctx, new Random(21));
            Check(qs.Any(q => q.Id == "arma") && qs.Any(q => q.Id == "oggetto"),
                $"{p.Character.ShortName}: «arma» e «oggetto» si chiedono entrambe");

            var stato = RizzoTurn.BuildState(p, ctx, s.Memory.For(p.Character.Id), 500);
            var fatti = stato["fatti_oggettivi"] as JsonObject;
            Check((bool?)fatti?["arma_disponibile"] == true,
                $"{p.Character.ShortName}: la madre dichiara l'arma disponibile");
            Check((int?)fatti?["oggetti_in_stanza"] == 1,
                "e conta un solo oggetto in stanza, il kit");
        }

        // In una stanza vuota e a mani vuote, le due cascate non esistono: niente da chiedere.
        var solo = s.Participants[0];
        solo.FloorId = MapData.StartFloor;
        solo.RoomId = "corrdorm1";
        var vuote = RizzoTurn.BuildQuestions(solo, loop.BuildContext(solo), new Random(22));
        Check(vuote.All(q => q.Id is not ("oggetto" or "arma" or "contenitore")),
            "stanza senza oggetti e a mani vuote: le cascate sugli oggetti non si chiedono");

        s.QueueFree();
    }
}
