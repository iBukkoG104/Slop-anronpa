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
/// Gli oggetti nel loop dei turni, offline: <c>prendi</c> sposta davvero da stanza a tasca,
/// <c>esamina</c> e <c>perquisisci</c> lasciano un ricordo vero, e le armi per la
/// precondizione dura dell'omicidio si cercano anche dentro i contenitori.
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
        CheckCorsa(pkg);
        CheckEsamina(pkg);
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

    // ---------------------------------------------------------------- verifica

    private static void CheckPrendi(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var loop = new TurnLoop(s, Thinker(), Decider(_ => new() { ["azione"] = "prendi" }), new Random(11));

        var p = s.Participants[0];
        p.FloorId = MapData.StartFloor;
        p.RoomId = "cucina";   // cinque coltelli, un solo id: la domanda non viene posta
        var esiti = loop.RunTurnAsync().GetAwaiter().GetResult();

        Check(esiti.Problems.Count == 0, "una partita di soli «prendi» non ha problemi");
        Check(p.Inventory.Has("base.kitchenKnife"), "il coltello finisce in tasca");
        Check(s.ItemsIn("cucina").Items.Count == 4, "e esce dalla stanza (restano quattro)");
        Check(p.StillTurns == 0, "chi prende qualcosa non è fermo");

        var esito = esiti.Outcomes.First(o => o.Who == p);
        Check(esito.Action == "prendi" && esito.ItemId == "base.kitchenKnife",
            "l'esito dice cosa è stato preso");
        Check(esito.Summary(s).Contains("si mette in tasca Coltello da cucina"),
            "e la cronaca lo dice in italiano");
        Check(s.Memory.For(p.Character.Id).Facts.Any(f =>
                  f.Kind == FactKind.Scoperta && f.Text.Contains("hai preso Coltello da cucina")),
            "il raccolto finisce nella memoria");

        // Gli altri, nelle loro camere: il kit si porta intero, e la camera resta vuota.
        var altro = s.Participants[1];
        string kitId = altro.Character.Sex == Sex.Male ? "base.carpenteryKit" : "base.sewingKit";
        Check(altro.Inventory.Has(kitId) && altro.Inventory.Items.Count == 1,
            "il kit si porta intero, non scaricato in inventario");
        Check(s.ItemsIn(MapData.StudentRoomId(altro.Character)).IsEmpty,
            "e la camera resta senza nulla");

        s.QueueFree();
    }

    /// <summary>Le decisioni sono simultanee: due mani sullo stesso oggetto, una torna a casa vuota.</summary>
    private static void CheckCorsa(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var loop = new TurnLoop(s, Thinker(), Decider(_ => new() { ["azione"] = "prendi" }), new Random(12));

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

    private static void CheckEsamina(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var p = s.Participants[0];
        p.FloorId = MapData.StartFloor;
        p.RoomId = "cucina";
        var loop = new TurnLoop(s, Thinker(), Decider(_ => new() { ["azione"] = "esamina" }), new Random(13));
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
        var secondo = new TurnLoop(s, Thinker(), Decider(_ => new() { ["azione"] = "esamina" }), new Random(14));
        secondo.RunTurnAsync().GetAwaiter().GetResult();

        var visti = s.Memory.For(g.Character.Id).Facts
            .Where(f => f.Kind == FactKind.Scoperta)
            .Select(f => f.Text)
            .ToList();
        Check(visti.Any(f => f.Contains("hai esaminato Coltello da cucina, che porti con te")),
            "anche ciò che è in tasca si può esaminare");

        s.QueueFree();
    }

    private static void CheckPerquisisci(CharacterPackage pkg)
    {
        var s = NewSession(pkg);
        var p = s.Participants[0];
        p.FloorId = MapData.StartFloor;
        p.RoomId = "cucina";
        var loop = new TurnLoop(s, Thinker(), Decider(_ => new() { ["azione"] = "perquisisci" }), new Random(15));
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
        var loop = new TurnLoop(s, Thinker(), Decider(_ => new() { ["azione"] = "resta" }), new Random(16));

        // Ogni camera ha il suo kit: le armi ci sono, anche se il contenitore è l'unico
        // oggetto che si vede.
        foreach (var p in s.Participants)
        {
            var ctx = loop.BuildContext(p);
            string kitId = p.Character.Sex == Sex.Male ? "base.carpenteryKit" : "base.sewingKit";
            var kit = ItemCatalog.Find(kitId)!;

            Check(ctx.VisibleWeapons.Count > 0 && ctx.VisibleWeapons.All(w => w.IsWeapon),
                $"{p.Character.ShortName}: il kit offre armi davvero dichiarate");
            Check(ctx.VisibleWeapons.Any(w => kit.Contains.Contains(w.Id)),
                $"{p.Character.ShortName}: le armi escono dal contenitore che le tiene");

            var qs = RizzoTurn.BuildQuestions(p, ctx, new Random(17));
            Check(qs.Any(q => q.Id == "arma") && qs.All(q => q.Id != "oggetto"),
                $"{p.Character.ShortName}: «arma» si chiede, «oggetto» no (una scelta sola)");

            var stato = RizzoTurn.BuildState(p, ctx, s.Memory.For(p.Character.Id), 500);
            var fatti = stato["fatti_oggettivi"] as JsonObject;
            Check((bool?)fatti?["arma_disponibile"] == true,
                $"{p.Character.ShortName}: la madre dichiara l'arma disponibile");
            Check((int?)fatti?["oggetti_in_stanza"] == 1,
                "e conta un solo oggetto in stanza, il kit");
        }

        // In cucina, invece, un solo id sia per «oggetto» sia per «arma»: due domande che
        // non valgono un'opzione, quindi nessuna delle due viene posta.
        var cuoco = s.Participants[0];
        cuoco.RoomId = "cucina";
        var cucinaQs = RizzoTurn.BuildQuestions(cuoco, loop.BuildContext(cuoco), new Random(18));
        Check(cucinaQs.All(q => q.Id is not ("oggetto" or "arma")),
            "un oggetto solo per domanda: la domanda non si pone");

        s.QueueFree();
    }
}
