using System.Collections.Generic;
using System.Linq;
using Godot;
using Fanganronpa.Core;
using Fanganronpa.Data;

namespace Fanganronpa.UI;

/// <summary>
/// Selezione del pacchetto personaggi. La struttura della schermata sta in
/// <c>Scenes/PackageSelect.tscn</c>; qui restano l'elenco, il dettaglio e l'avvio.
/// </summary>
public partial class PackageSelect : Control
{
    public const string MainMenuScene = "res://Scenes/MainMenu.tscn";
    public const string SupervisionScene = "res://Scenes/Supervision.tscn";

    /// <summary>Lato dei segnalini nell'anteprima del pacchetto.</summary>
    private const int PreviewMarkerSize = 44;

    private List<CharacterPackage> _packages = new();
    private CharacterPackage? _selected;

    private VBoxContainer _list = null!, _errors = null!, _warnings = null!;
    private Label _found = null!, _detailName = null!, _detailDesc = null!;
    private Label _detailIds = null!, _detailComp = null!, _warningsTitle = null!;
    private HFlowContainer _markerGrid = null!;
    private Button _start = null!;

    public override void _Ready()
    {
        const string page = "Margin/Page";
        _found         = GetNode<Label>($"{page}/FoundLabel");
        _errors        = GetNode<VBoxContainer>($"{page}/Errors");
        _list          = GetNode<VBoxContainer>($"{page}/Split/LeftScroll/PackageList");
        _detailName    = GetNode<Label>($"{page}/Split/RightScroll/Detail/DetailName");
        _detailDesc    = GetNode<Label>($"{page}/Split/RightScroll/Detail/DetailDescription");
        _detailIds     = GetNode<Label>($"{page}/Split/RightScroll/Detail/DetailIds");
        _detailComp    = GetNode<Label>($"{page}/Split/RightScroll/Detail/DetailComposition");
        _markerGrid    = GetNode<HFlowContainer>($"{page}/Split/RightScroll/Detail/MarkerGrid");
        _warningsTitle = GetNode<Label>($"{page}/Split/RightScroll/Detail/WarningsTitle");
        _warnings      = GetNode<VBoxContainer>($"{page}/Split/RightScroll/Detail/WarningsList");
        _start         = GetNode<Button>($"{page}/BottomBar/StartButton");

        GetNode<Button>($"{page}/BottomBar/BackButton").Pressed +=
            () => GetTree().ChangeSceneToFile(MainMenuScene);
        _start.Pressed += OnStart;

        _packages = PackageLoader.ScanPackages();
        _found.Text = $"{_packages.Count} pacchetti trovati in {PackageLoader.PackagesRoot}";

        foreach (string err in PackageLoader.LastErrors)
            _errors.AddChild(MakeLine("⚠  " + err, "LabelAmber"));

        BuildList();

        if (_packages.Count > 0)
            Select(_packages[0]);
    }

    private void BuildList()
    {
        foreach (Node c in _list.GetChildren()) c.QueueFree();

        if (_packages.Count == 0)
        {
            _list.AddChild(MakeLine(
                "Nessun pacchetto trovato.\nServe una cartella con metadata.json.", "LabelDim"));
            return;
        }

        foreach (var pkg in _packages)
        {
            var local = pkg;
            _list.AddChild(PackageRow.Create(pkg, () => Select(local)));
        }
    }

    private void Select(CharacterPackage pkg)
    {
        _selected = pkg;
        _start.Disabled = !pkg.IsPlayable;

        _detailName.Text = pkg.Name;
        _detailDesc.Text = pkg.Description;
        _detailIds.Text = $"id: {pkg.Id}   ·   {pkg.Characters.Count} voci caricate"
                        + $"   ·   dichiarate: {pkg.DeclaredCount}";

        int m  = pkg.Characters.Count(c => c.Sex == Sex.Male);
        int f  = pkg.Characters.Count(c => c.Sex == Sex.Female);
        int nb = pkg.Characters.Count(c => c.Sex == Sex.NonBinary);
        int ns = pkg.Characters.Count(c => c.Sex == Sex.Unspecified);
        _detailComp.Text = $"{m} M · {f} F · {nb} NB" + (ns > 0 ? $" · {ns} non dichiarato" : "");

        foreach (Node c in _markerGrid.GetChildren()) c.QueueFree();
        foreach (var def in pkg.Characters)
            _markerGrid.AddChild(Marker.Create(def, PreviewMarkerSize, dead: false, showName: true));

        foreach (Node c in _warnings.GetChildren()) c.QueueFree();
        _warningsTitle.Visible = pkg.Warnings.Count > 0;
        foreach (string w in pkg.Warnings)
            _warnings.AddChild(MakeLine("·  " + w, "LabelDim"));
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

    /// <summary>Riga di testo a capo automatico, nello stile indicato dal tema.</summary>
    private static Label MakeLine(string text, string variation) => new()
    {
        Text = text,
        ThemeTypeVariation = variation,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
    };
}
