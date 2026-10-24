using System.Collections.Generic;
using System.Linq;
using Godot;
using Slopanronpa.Core;
using Slopanronpa.Data;

namespace Slopanronpa.Tests;

/// <summary>
/// Verifica da riga di comando, senza interfaccia:
///   godot-mono --headless res://Scenes/HeadlessCheck.tscn
/// Controlla il caricamento dei pacchetti e l'invariante del roster su molte estrazioni.
/// </summary>
public partial class HeadlessCheck : Node
{
    public override void _Ready()
    {
        int failures = 0;

        var packages = PackageLoader.ScanPackages();
        GD.Print($"== Pacchetti trovati: {packages.Count}");
        foreach (string e in PackageLoader.LastErrors)
        {
            GD.Print($"   ERRORE: {e}");
            failures++;
        }

        foreach (var pkg in packages)
        {
            GD.Print($"-- {pkg.Id}: \"{pkg.Name}\" | {pkg.Characters.Count} voci | dichiarate {pkg.DeclaredCount} | giocabile={pkg.IsPlayable}");
            foreach (string w in pkg.Warnings)
                GD.Print($"   avviso: {w}");

            int disguised = pkg.Characters.Count(c => c.IsDisguised);
            if (disguised > 0)
                GD.Print($"   travestiti: {string.Join(", ", pkg.Characters.Where(c => c.IsDisguised).Select(c => $"{c.Id} -> {c.DisplayName}/{c.TrueName}"))}");
        }

        var main = packages.FirstOrDefault(p => p.IsPlayable && p.Characters.Count >= 10);
        if (main == null)
        {
            GD.Print("!! Nessun pacchetto abbastanza grande per testare il roster.");
            GetTree().Quit(1);
            return;
        }

        // Invariante: nessun nome presentato duplicato, nessuna persona duplicata.
        var rng = new RandomNumberGenerator();
        rng.Seed = 12345;
        var seenCombos = new Dictionary<string, int>();
        const int runs = 500;

        for (int i = 0; i < runs; i++)
        {
            var roster = RosterBuilder.Build(main, RosterBuilder.DefaultRosterSize, rng);

            var names = roster.Select(r => r.DisplayName).ToList();
            var trues = roster.Select(r => r.TrueName).ToList();

            if (names.Count != names.Distinct().Count())
            {
                GD.Print($"!! FALLITO run {i}: nome presentato duplicato -> {string.Join(", ", names)}");
                failures++;
                break;
            }
            if (trues.Count != trues.Distinct().Count())
            {
                GD.Print($"!! FALLITO run {i}: stessa persona due volte -> {string.Join(", ", trues)}");
                failures++;
                break;
            }

            // traccia quali configurazioni di Mukuro escono e con chi
            bool junko = roster.Any(r => r.Id == "junko");
            bool disg  = roster.Any(r => r.Id == "mukuro-disguise");
            bool norm  = roster.Any(r => r.Id == "mukuro-normal");
            string key = $"junko={junko} disguise={disg} normal={norm}";
            seenCombos[key] = seenCombos.GetValueOrDefault(key) + 1;

            if (junko && disg)
            {
                GD.Print($"!! FALLITO run {i}: Junko e Mukuro travestita insieme.");
                failures++;
                break;
            }
            if (disg && norm)
            {
                GD.Print($"!! FALLITO run {i}: due versioni di Mukuro insieme.");
                failures++;
                break;
            }
        }

        GD.Print($"== Invariante del roster su {runs} estrazioni da \"{main.Id}\":");
        foreach (var kv in seenCombos.OrderByDescending(k => k.Value))
            GD.Print($"   {kv.Value,4}x  {kv.Key}");

        // Le tre schermate vengono costruite davvero: _Ready gira e si vedono
        // eventuali null reference o usi sbagliati delle API di Godot.
        CallDeferred(nameof(CheckScenes), failures, main.Id);
    }

    private async void CheckScenes(int failures, string packageId)
    {
        var session = GameSession.Instance;
        var pkg = PackageLoader.ScanPackages().FirstOrDefault(p => p.Id == packageId);
        if (session != null && pkg != null)
            session.StartSimulation(pkg);

        foreach (string path in new[]
        {
            "res://Scenes/MainMenu.tscn",
            "res://Scenes/PackageSelect.tscn",
            "res://Scenes/Supervision.tscn",
        })
        {
            var packed = GD.Load<PackedScene>(path);
            if (packed == null)
            {
                GD.Print($"!! {path}: scena non caricabile"); failures++; continue;
            }
            var inst = packed.Instantiate();
            AddChild(inst);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            int nodes = CountNodes(inst);
            GD.Print($"   {path.GetFile(),-22} costruita: {nodes} nodi");
            inst.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        GD.Print(failures == 0 ? "== TUTTO OK" : $"== {failures} PROBLEMI");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    private static int CountNodes(Node n)
    {
        int c = 1;
        foreach (Node ch in n.GetChildren()) c += CountNodes(ch);
        return c;
    }
}
