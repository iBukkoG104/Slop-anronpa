using System.Linq;
using Godot;
using Slopanronpa.Core;

namespace Slopanronpa.UI;

/// <summary>
/// Schermata di supervisione: sezione verticale dell'edificio a sinistra, pianta del piano
/// selezionato al centro, elenco partecipanti a destra, barra di stato in alto.
///
/// Porting della demo HTML. La logica di gioco non esiste ancora: i tre pulsanti di fase
/// in alto a destra sono comandi di prova che spostano lo stato a mano.
/// </summary>
public partial class Supervision : Control
{
    public const string MainMenuScene = "res://Scenes/MainMenu.tscn";

    /// <summary>Lato dei segnalini nella sezione dell'edificio.</summary>
    private const int MarkerStack = 20;
    /// <summary>Lato dei segnalini nella pianta del piano.</summary>
    private const int MarkerPlan = 34;
    /// <summary>Lato dei segnalini nell'elenco partecipanti.</summary>
    private const int MarkerRoster = 26;
    /// <summary>Colonne della griglia su cui è disegnata ogni pianta.</summary>
    private const int PlanColumns = 6;

    private GameSession _s = null!;
    private string _selectedFloor = "scuola1";

    private HBoxContainer _topBar = null!;
    private VBoxContainer _schoolCol = null!, _dormCol = null!, _planCol = null!, _rosterCol = null!;

    public override void _Ready()
    {
        AnchorRight = 1;
        AnchorBottom = 1;
        AddChild(UiTheme.Background());

        var session = GameSession.Instance;
        if (session == null || session.Participants.Count == 0)
        {
            ShowEmptyState();
            return;
        }
        _s = session;

        var root = new MarginContainer { AnchorRight = 1, AnchorBottom = 1 };
        foreach (string m in new[] { "left", "right", "top", "bottom" })
            root.AddThemeConstantOverride($"margin_{m}", 16);
        AddChild(root);

        var page = new VBoxContainer();
        page.AddThemeConstantOverride("separation", 14);
        root.AddChild(page);

        _topBar = new HBoxContainer();
        _topBar.AddThemeConstantOverride("separation", 16);
        page.AddChild(WrapPanel(_topBar, UiTheme.Surface, UiTheme.Border, 10));

        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 14);
        page.AddChild(body);

        // --- sezione dell'edificio ---
        var building = new VBoxContainer { CustomMinimumSize = new Vector2(360, 0) };
        building.AddThemeConstantOverride("separation", 10);
        building.AddChild(UiTheme.MakeLabel("Edificio", 13, UiTheme.Text));
        building.AddChild(UiTheme.MakeLabel("Seleziona un piano per vederne la pianta", 11, UiTheme.TextDim));

        var towers = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        towers.AddThemeConstantOverride("separation", 8);
        towers.Alignment = BoxContainer.AlignmentMode.End;
        building.AddChild(towers);

        _schoolCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _schoolCol.AddThemeConstantOverride("separation", 5);
        towers.AddChild(_schoolCol);

        // la torre dormitori è allineata in basso al 1° piano della scuola:
        // il margine compensa l'altezza di vano ascensore + basement
        var dormWrap = new VBoxContainer { CustomMinimumSize = new Vector2(140, 0) };
        dormWrap.Alignment = BoxContainer.AlignmentMode.Begin;
        _dormCol = new VBoxContainer();
        _dormCol.AddThemeConstantOverride("separation", 5);
        dormWrap.AddChild(_dormCol);
        dormWrap.AddChild(new Control { CustomMinimumSize = new Vector2(0, 96) });
        towers.AddChild(dormWrap);

        body.AddChild(WrapPanel(building, UiTheme.Surface, UiTheme.Border, 12));

        // --- pianta ---
        var planScroll = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 2.2f };
        _planCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _planCol.AddThemeConstantOverride("separation", 10);
        planScroll.AddChild(_planCol);
        body.AddChild(WrapPanel(planScroll, UiTheme.Surface, UiTheme.Border, 12));

        // --- elenco partecipanti ---
        var rosterScroll = new ScrollContainer { CustomMinimumSize = new Vector2(300, 0) };
        _rosterCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rosterCol.AddThemeConstantOverride("separation", 2);
        rosterScroll.AddChild(_rosterCol);
        body.AddChild(WrapPanel(rosterScroll, UiTheme.Surface, UiTheme.Border, 12));

        Refresh();
    }

    /// <summary>Ridisegna tutto. Chiamata a ogni cambio di fase o di piano selezionato.</summary>
    private void Refresh()
    {
        BuildTopBar();
        BuildBuilding();
        BuildPlan();
        BuildRoster();
    }

    // ------------------------------------------------------------------ barra

    private void BuildTopBar()
    {
        foreach (Node c in _topBar.GetChildren()) c.QueueFree();

        _topBar.AddChild(UiTheme.MakeLabel("Slopanronpa", 15, UiTheme.Text));
        _topBar.AddChild(Stat("Capitolo", _s.Chapter.ToString()));
        _topBar.AddChild(Stat("Turno", _s.Turn.ToString()));
        _topBar.AddChild(Stat("Vivi", $"{_s.AliveCount}/{_s.Participants.Count}"));

        var status = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var inner = new HBoxContainer();
        inner.AddThemeConstantOverride("separation", 12);
        status.AddChild(inner);

        switch (_s.CurrentPhase)
        {
            case Phase.Investigation:
                status.AddThemeStyleboxOverride("panel", UiTheme.Padded(UiTheme.AmberBg, UiTheme.AmberEdge, 8, 8));
                inner.AddChild(UiTheme.MakeLabel("INVESTIGAZIONE", 11, UiTheme.Amber));
                inner.AddChild(Bar(1f - (float)_s.TurnsToTrial / Mathf.Max(1, _s.InvestigationLength), UiTheme.Amber));
                inner.AddChild(UiTheme.MakeLabel($"Class Trial · {_s.TurnsToTrial} turni", 13, Color.FromHtml("FFCB85")));
                break;

            case Phase.Convergence:
                status.AddThemeStyleboxOverride("panel", UiTheme.Padded(UiTheme.PinkBg, UiTheme.PinkEdge, 8, 8));
                inner.AddChild(UiTheme.MakeLabel("CONVERGENZA", 11, Color.FromHtml("FF8FB4")));
                inner.AddChild(Bar((float)_s.AtElevatorCount / Mathf.Max(1, _s.AliveCount), UiTheme.Accent));
                inner.AddChild(UiTheme.MakeLabel($"{_s.AtElevatorCount}/{_s.AliveCount} all'atrio", 13, Color.FromHtml("FFA9C7")));
                break;

            default:
                status.AddThemeStyleboxOverride("panel", UiTheme.Padded(UiTheme.Surface2, UiTheme.Border, 8, 8));
                inner.AddChild(UiTheme.MakeLabel("Vita Quotidiana · nessun evento in corso", 12, UiTheme.TextDim));
                break;
        }
        _topBar.AddChild(status);

        // comandi di prova: sostituiranno la simulazione quando esisterà
        foreach (var (phase, label) in new[]
        {
            (Phase.Exploration, "Esplorazione"),
            (Phase.Investigation, "Investigazione"),
            (Phase.Convergence, "Convergenza"),
        })
        {
            var b = new Button { Text = label, CustomMinimumSize = new Vector2(0, 30) };
            UiTheme.StyleButton(b, filled: _s.CurrentPhase == phase, fontSize: 11, pad: 8);
            var p = phase;
            b.Pressed += () => { _s.SetPhase(p); Refresh(); };
            _topBar.AddChild(b);
        }

        var quit = new Button { Text = "Menu", CustomMinimumSize = new Vector2(0, 30) };
        UiTheme.StyleButton(quit, filled: false, fontSize: 11, pad: 8);
        quit.Pressed += () => GetTree().ChangeSceneToFile(MainMenuScene);
        _topBar.AddChild(quit);
    }

    // -------------------------------------------------------------- edificio

    private void BuildBuilding()
    {
        foreach (Node c in _schoolCol.GetChildren()) c.QueueFree();
        foreach (Node c in _dormCol.GetChildren()) c.QueueFree();

        foreach (var f in _s.Floors.Where(f => f.Tower == Tower.School))
            _schoolCol.AddChild(FloorSlab(f, wide: true));

        _schoolCol.AddChild(ElevatorShaft());

        var basement = _s.Floors.FirstOrDefault(f => f.Tower == Tower.Basement);
        if (basement != null)
            _schoolCol.AddChild(FloorSlab(basement, wide: true));

        foreach (var f in _s.Floors.Where(f => f.Tower == Tower.Dorm))
            _dormCol.AddChild(FloorSlab(f, wide: false));
    }

    /// <summary>Un piano nella sezione: nome, stato di blocco, badge cadavere, segnalini dei presenti.</summary>
    private Control FloorSlab(Floor f, bool wide)
    {
        var here = _s.InFloor(f.Id).ToList();
        bool selected = _selectedFloor == f.Id;

        var b = new Button
        {
            Disabled = !f.Unlocked,
            CustomMinimumSize = new Vector2(0, 62),
            TooltipText = f.Unlocked ? $"{here.Count} presenti" : "Piano bloccato",
        };
        UiTheme.StyleButton(b, filled: false, fontSize: 11, pad: 8);
        b.AddThemeStyleboxOverride("normal", UiTheme.Padded(
            f.Unlocked ? (selected ? UiTheme.SurfaceSel : UiTheme.Surface2) : Color.FromHtml("141420"),
            selected ? UiTheme.Accent : UiTheme.BorderSoft, 8, 9, selected ? 2 : 1));
        if (f.Unlocked)
        {
            var fid = f.Id;
            b.Pressed += () => { _selectedFloor = fid; Refresh(); };
        }

        var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 5);
        b.AddChild(col);

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddChild(UiTheme.MakeLabel(
            f.Unlocked ? f.Name : "🔒 " + f.Name, 11, f.Unlocked ? UiTheme.Text : UiTheme.TextFaint));
        head.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });

        if (f.Tower == Tower.Basement)
            head.AddChild(UiTheme.MakeLabel(f.Unlocked ? "Class Trial" : "solo ascensore", 9, UiTheme.TextFaint));
        head.MouseFilter = MouseFilterEnum.Ignore;
        col.AddChild(head);

        var marks = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        marks.AddThemeConstantOverride("h_separation", 3);
        marks.AddThemeConstantOverride("v_separation", 3);
        col.AddChild(marks);

        if (here.Count == 0)
            marks.AddChild(UiTheme.MakeLabel(f.Unlocked ? "vuoto" : "bloccato", 9, UiTheme.TextFaint));
        else
            foreach (var p in here.Take(wide ? 14 : 6))
                marks.AddChild(MarkerFactory.Build(p.Character, MarkerStack, !p.Alive));

        return b;
    }

    /// <summary>Il vano che collega l'atrio al basement. Si accende durante la convergenza.</summary>
    private Control ElevatorShaft()
    {
        bool active = _s.CurrentPhase == Phase.Convergence;
        var wrap = new CenterContainer { CustomMinimumSize = new Vector2(0, 30) };
        var shaft = new PanelContainer { CustomMinimumSize = new Vector2(22, 28) };
        var box = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0) };
        box.BorderWidthLeft = box.BorderWidthRight = 2;
        box.BorderColor = active ? UiTheme.Amber : Color.FromHtml("2E2E42");
        shaft.AddThemeStyleboxOverride("panel", box);

        var car = new ColorRect
        {
            Color = active ? UiTheme.Amber : Color.FromHtml("3A3A52"),
            CustomMinimumSize = new Vector2(10, 10),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = active ? SizeFlags.ShrinkEnd : SizeFlags.ShrinkBegin,
        };
        shaft.AddChild(car);
        wrap.AddChild(shaft);
        return wrap;
    }

    // ----------------------------------------------------------------- pianta

    private void BuildPlan()
    {
        foreach (Node c in _planCol.GetChildren()) c.QueueFree();

        var floor = _s.FindFloor(_selectedFloor);
        if (floor == null) return;

        var head = new HBoxContainer();
        head.AddChild(UiTheme.MakeLabel(floor.Name, 15, UiTheme.Text));
        head.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        head.AddChild(UiTheme.MakeLabel($"{_s.InFloor(floor.Id).Count()} presenti", 11, UiTheme.TextDim));
        _planCol.AddChild(head);

        _planCol.AddChild(UiTheme.MakeLabel(
            "Stanze provvisorie — la suddivisione definitiva non è ancora decisa", 11, UiTheme.TextFaint));

        var grid = new GridContainer { Columns = PlanColumns, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        _planCol.AddChild(grid);

        // GridContainer non supporta lo span: una stanza larga N colonne occupa
        // una cella e riceve una larghezza minima proporzionale.
        foreach (var room in floor.Rooms)
            grid.AddChild(RoomCell(floor, room));
    }

    private Control RoomCell(Floor floor, Room room)
    {
        var people = _s.InRoom(floor.Id, room.Id).ToList();
        bool elevatorActive = room.Elevator && _s.CurrentPhase == Phase.Convergence;

        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(room.Cols * 74, room.Rows * 88),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        panel.AddThemeStyleboxOverride("panel", UiTheme.Padded(
            elevatorActive ? UiTheme.AmberBg : Color.FromHtml("17171F"),
            elevatorActive ? UiTheme.AmberEdge : Color.FromHtml("2A2A3A"), 8, 9));

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 6);
        panel.AddChild(col);

        var head = new HBoxContainer();
        head.AddChild(UiTheme.MakeLabel(room.Name, 11, Color.FromHtml("D6D6E4")));
        if (room.Elevator)
        {
            head.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            head.AddChild(UiTheme.MakeLabel("▮", 11, UiTheme.Amber));
        }
        col.AddChild(head);

        col.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });

        var flow = new HFlowContainer();
        flow.AddThemeConstantOverride("h_separation", 6);
        flow.AddThemeConstantOverride("v_separation", 4);
        col.AddChild(flow);

        foreach (var p in people)
            flow.AddChild(MarkerFactory.BuildWithName(p.Character, MarkerPlan, !p.Alive));

        return panel;
    }

    // ---------------------------------------------------------------- roster

    private void BuildRoster()
    {
        foreach (Node c in _rosterCol.GetChildren()) c.QueueFree();

        _rosterCol.AddChild(UiTheme.MakeLabel("Partecipanti", 13, UiTheme.Text));

        if (_s.Package != null)
            _rosterCol.AddChild(UiTheme.MakeLabel(_s.Package.Name, 10, UiTheme.TextFaint));

        foreach (var p in _s.Participants)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 9);
            row.AddChild(MarkerFactory.Build(p.Character, MarkerRoster, !p.Alive));

            var txt = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            txt.AddThemeConstantOverride("separation", 0);
            txt.AddChild(UiTheme.MakeLabel(p.Character.DisplayName, 11, p.Alive ? UiTheme.Text : UiTheme.TextFaint));
            txt.AddChild(UiTheme.MakeLabel(p.Character.DisplayUltimate, 9, UiTheme.TextFaint));
            row.AddChild(txt);

            var floor = _s.FindFloor(p.FloorId);
            var room = floor?.Rooms.FirstOrDefault(r => r.Id == p.RoomId);
            row.AddChild(UiTheme.MakeLabel(room?.Name ?? "—", 9, UiTheme.TextDim));

            var wrap = new PanelContainer();
            wrap.AddThemeStyleboxOverride("panel", UiTheme.Padded(
                p.AtElevator ? Color.FromHtml("1C1509") : new Color(0, 0, 0, 0),
                new Color(0, 0, 0, 0), 6, 5, 0));
            wrap.AddChild(row);
            _rosterCol.AddChild(wrap);
        }
    }

    // -------------------------------------------------------------- utilità

    private void ShowEmptyState()
    {
        var center = new CenterContainer { AnchorRight = 1, AnchorBottom = 1 };
        AddChild(center);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 12);
        center.AddChild(col);
        var l = UiTheme.MakeLabel("Nessuna partita in corso.", 16, UiTheme.Text);
        l.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(l);
        var b = new Button { Text = "Torna al menu", CustomMinimumSize = new Vector2(200, 40) };
        UiTheme.StyleButton(b, filled: true);
        b.Pressed += () => GetTree().ChangeSceneToFile(MainMenuScene);
        col.AddChild(b);
    }

    private static Control Stat(string label, string value)
    {
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 0);
        col.AddChild(UiTheme.MakeLabel(label.ToUpperInvariant(), 9, UiTheme.TextDim));
        col.AddChild(UiTheme.MakeLabel(value, 14, UiTheme.Text));
        return col;
    }

    private static Control Bar(float ratio, Color fill)
    {
        var back = new PanelContainer { CustomMinimumSize = new Vector2(120, 6), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        back.AddThemeStyleboxOverride("panel", UiTheme.Panel(Color.FromHtml("4A2F0C"), new Color(0, 0, 0, 0), 3, 0));
        var front = new ColorRect
        {
            Color = fill,
            SizeFlagsHorizontal = SizeFlags.Fill,
            SizeFlagsStretchRatio = Mathf.Clamp(ratio, 0.01f, 1f),
            CustomMinimumSize = new Vector2(0, 6),
        };
        var row = new HBoxContainer();
        row.AddChild(front);
        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.Fill, SizeFlagsStretchRatio = Mathf.Max(0.01f, 1f - ratio) });
        back.AddChild(row);
        return back;
    }

    private static Control WrapPanel(Control child, Color bg, Color border, int radius)
    {
        var p = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        p.AddThemeStyleboxOverride("panel", UiTheme.Padded(bg, border, radius, 14));
        p.AddChild(child);
        return p;
    }
}
