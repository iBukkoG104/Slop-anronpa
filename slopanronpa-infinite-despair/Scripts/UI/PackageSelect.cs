using System.Collections.Generic;
using Godot;
using Slopanronpa.Core;
using Slopanronpa.Data;

namespace Slopanronpa.UI;

/// <summary>
/// Selezione del pacchetto personaggi. Elenca ciò che <see cref="PackageLoader"/> trova
/// in <c>Assets/Characters/</c>, mostra un'anteprima dei segnalini e avvia la simulazione.
/// </summary>
public partial class PackageSelect : Control
{
    public const string MainMenuScene   = "res://Scenes/MainMenu.tscn";
    public const string SupervisionScene = "res://Scenes/Supervision.tscn";

    private List<CharacterPackage> _packages = new();
    private CharacterPackage? _selected;
    private VBoxContainer _list = null!;
    private VBoxContainer _detail = null!;
    private Button _start = null!;

    public override void _Ready()
    {
        AnchorRight = 1;
        AnchorBottom = 1;
        AddChild(UiTheme.Background());

        _packages = PackageLoader.ScanPackages();

        var root = new MarginContainer { AnchorRight = 1, AnchorBottom = 1 };
        foreach (string m in new[] { "left", "right", "top", "bottom" })
            root.AddThemeConstantOverride($"margin_{m}", 28);
        AddChild(root);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 14);
        root.AddChild(col);

        col.AddChild(UiTheme.MakeLabel("Seleziona un pacchetto", 24, UiTheme.Text));
        col.AddChild(UiTheme.MakeLabel(
            $"{_packages.Count} pacchetti trovati in {PackageLoader.PackagesRoot}", 12, UiTheme.TextDim));

        foreach (string err in PackageLoader.LastErrors)
            col.AddChild(UiTheme.MakeLabel("⚠  " + err, 11, UiTheme.Amber));

        var split = new HSplitContainer { SizeFlagsVertical = SizeFlags.ExpandFill, SplitOffsets = new int[] { 380 } };
        col.AddChild(split);

        var leftScroll = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", 8);
        leftScroll.AddChild(_list);
        split.AddChild(leftScroll);

        var rightScroll = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _detail = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _detail.AddThemeConstantOverride("separation", 10);
        rightScroll.AddChild(_detail);
        split.AddChild(rightScroll);

        BuildList();

        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", 10);
        col.AddChild(bar);

        var back = new Button { Text = "Indietro", CustomMinimumSize = new Vector2(130, 40) };
        UiTheme.StyleButton(back, filled: false, fontSize: 13);
        back.Pressed += () => GetTree().ChangeSceneToFile(MainMenuScene);
        bar.AddChild(back);

        bar.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        _start = new Button { Text = "Avvia simulazione", Disabled = true, CustomMinimumSize = new Vector2(220, 40) };
        UiTheme.StyleButton(_start, filled: true, fontSize: 14);
        _start.Pressed += OnStart;
        bar.AddChild(_start);

        if (_packages.Count > 0)
            Select(_packages[0]);
    }

    /// <summary>Una riga per pacchetto, con nome, conteggio e avvisi.</summary>
    private void BuildList()
    {
        foreach (Node c in _list.GetChildren()) c.QueueFree();

        if (_packages.Count == 0)
        {
            _list.AddChild(UiTheme.MakeLabel(
                "Nessun pacchetto trovato.\nServe una cartella con metadata.json.", 13, UiTheme.TextDim));
            return;
        }

        foreach (var pkg in _packages)
        {
            var b = new Button
            {
                ToggleMode = true,
                CustomMinimumSize = new Vector2(0, 62),
                Alignment = HorizontalAlignment.Left,
                Text = $"  {pkg.Name}\n  {pkg.Characters.Count} personaggi"
                       + (pkg.Warnings.Count > 0 ? $"  ·  {pkg.Warnings.Count} avvisi" : ""),
                Disabled = !pkg.IsPlayable,
                TooltipText = pkg.IsPlayable
                    ? pkg.Description
                    : $"Servono almeno {CharacterPackage.MinCharacters} personaggi per giocare.",
            };
            UiTheme.StyleButton(b, filled: false, fontSize: 13, pad: 10);
            var local = pkg;
            b.Pressed += () => Select(local);
            _list.AddChild(b);
        }
    }

    /// <summary>Mostra il dettaglio del pacchetto scelto e abilita l'avvio.</summary>
    private void Select(CharacterPackage pkg)
    {
        _selected = pkg;
        _start.Disabled = !pkg.IsPlayable;

        foreach (Node c in _detail.GetChildren()) c.QueueFree();

        _detail.AddChild(UiTheme.MakeLabel(pkg.Name, 18, UiTheme.Text));

        var desc = UiTheme.MakeLabel(pkg.Description, 12, UiTheme.TextDim);
        desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _detail.AddChild(desc);

        _detail.AddChild(UiTheme.MakeLabel(
            $"id: {pkg.Id}   ·   {pkg.Characters.Count} voci caricate   ·   dichiarate: {pkg.DeclaredCount}",
            11, UiTheme.TextFaint));

        // anteprima dei segnalini
        var grid = new HFlowContainer();
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        _detail.AddChild(grid);

        foreach (var def in pkg.Characters)
            grid.AddChild(MarkerFactory.BuildWithName(def, 44, dead: false));

        if (pkg.Warnings.Count > 0)
        {
            _detail.AddChild(UiTheme.MakeLabel("Avvisi", 13, UiTheme.Amber));
            foreach (string w in pkg.Warnings)
            {
                var l = UiTheme.MakeLabel("·  " + w, 11, UiTheme.TextDim);
                l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                _detail.AddChild(l);
            }
        }
    }

    private void OnStart()
    {
        if (_selected == null) return;

        var session = GameSession.Instance;
        if (session == null)
        {
            GD.PushError("[PackageSelect] Autoload GameSession non registrato.");
            return;
        }

        session.StartSimulation(_selected);
        GetTree().ChangeSceneToFile(SupervisionScene);
    }
}
