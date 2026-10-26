using System.Linq;
using Godot;
using Fanganronpa.Core;

namespace Fanganronpa.UI;

/// <summary>
/// Schermata di supervisione: sezione verticale dell'edificio, pianta del piano
/// selezionato, elenco partecipanti e barra di stato.
///
/// La struttura e lo stile stanno in <c>Scenes/Supervision.tscn</c> e nel tema.
/// Qui resta la logica: quali piani e stanze mostrare, chi ci si trova, e la fase.
/// I tre pulsanti di fase sono comandi di prova: la simulazione non esiste ancora.
/// </summary>
public partial class Supervision : Control
{
    public const string MainMenuScene = "res://Scenes/MainMenu.tscn";

    /// <summary>Unità di larghezza della pianta: le stanze occupano righe da tante unità.</summary>
    private const int PlanColumns = 6;

    private GameSession _s = null!;
    private string _selectedFloor = "scuola1";

    private Control _empty = null!, _margin = null!;
    private Label _chapter = null!, _turn = null!, _alive = null!;
    private Label _phaseTag = null!, _statusDetail = null!;
    private ProgressBar _statusBar = null!;
    private PanelContainer _status = null!;
    private VBoxContainer _schoolTower = null!, _dormTower = null!, _planRows = null!, _rosterRows = null!;
    private Label _planName = null!, _planCount = null!, _packageName = null!;
    private Button _btnExploration = null!, _btnInvestigation = null!, _btnConvergence = null!;

    public override void _Ready()
    {
        _empty  = GetNode<Control>("Empty");
        _margin = GetNode<Control>("Margin");

        var session = GameSession.Instance;
        if (session == null || session.Participants.Count == 0)
        {
            _margin.Visible = false;
            _empty.Visible = true;
            GetNode<Button>("Empty/Column/BackButton").Pressed +=
                () => GetTree().ChangeSceneToFile(MainMenuScene);
            return;
        }
        _s = session;

        const string bar = "Margin/Page/TopBar/Row";
        _chapter      = GetNode<Label>($"{bar}/Chapter/Value");
        _turn         = GetNode<Label>($"{bar}/Turn/Value");
        _alive        = GetNode<Label>($"{bar}/Alive/Value");
        _status       = GetNode<PanelContainer>($"{bar}/Status");
        _phaseTag     = GetNode<Label>($"{bar}/Status/Row/PhaseTag");
        _statusBar    = GetNode<ProgressBar>($"{bar}/Status/Row/Bar");
        _statusDetail = GetNode<Label>($"{bar}/Status/Row/Detail");

        _btnExploration   = GetNode<Button>($"{bar}/PhaseButtons/Exploration");
        _btnInvestigation = GetNode<Button>($"{bar}/PhaseButtons/Investigation");
        _btnConvergence   = GetNode<Button>($"{bar}/PhaseButtons/Convergence");

        _btnExploration.Pressed   += () => ChangePhase(Phase.Exploration);
        _btnInvestigation.Pressed += () => ChangePhase(Phase.Investigation);
        _btnConvergence.Pressed   += () => ChangePhase(Phase.Convergence);
        GetNode<Button>($"{bar}/MenuButton").Pressed +=
            () => GetTree().ChangeSceneToFile(MainMenuScene);

        const string body = "Margin/Page/Body";
        _schoolTower = GetNode<VBoxContainer>($"{body}/BuildingPanel/Column/Towers/SchoolTower");
        _dormTower   = GetNode<VBoxContainer>($"{body}/BuildingPanel/Column/Towers/DormWrap/DormTower");
        _planName    = GetNode<Label>($"{body}/PlanPanel/Scroll/Column/Head/FloorName");
        _planCount   = GetNode<Label>($"{body}/PlanPanel/Scroll/Column/Head/Count");
        _planRows    = GetNode<VBoxContainer>($"{body}/PlanPanel/Scroll/Column/Rows");
        _packageName = GetNode<Label>($"{body}/RosterPanel/Scroll/Column/PackageName");
        _rosterRows  = GetNode<VBoxContainer>($"{body}/RosterPanel/Scroll/Column/Rows");

        _packageName.Text = _s.Package?.Name ?? "";
        Refresh();
    }

    private void ChangePhase(Phase phase)
    {
        _s.SetPhase(phase);
        Refresh();
    }

    /// <summary>Ridisegna tutto. Chiamata a ogni cambio di fase o di piano selezionato.</summary>
    private void Refresh()
    {
        RefreshTopBar();
        RefreshBuilding();
        RefreshPlan();
        RefreshRoster();
    }

    // ------------------------------------------------------------------ barra

    private void RefreshTopBar()
    {
        _chapter.Text = _s.Chapter.ToString();
        _turn.Text = _s.Turn.ToString();
        _alive.Text = $"{_s.AliveCount}/{_s.Participants.Count}";

        _btnExploration.ThemeTypeVariation   = Variation(Phase.Exploration);
        _btnInvestigation.ThemeTypeVariation = Variation(Phase.Investigation);
        _btnConvergence.ThemeTypeVariation   = Variation(Phase.Convergence);

        switch (_s.CurrentPhase)
        {
            case Phase.Investigation:
                _status.ThemeTypeVariation = "PanelStatusAmber";
                _phaseTag.ThemeTypeVariation = "LabelAmber";
                _phaseTag.Text = "INVESTIGAZIONE";
                _statusDetail.ThemeTypeVariation = "LabelAmberBig";
                _statusDetail.Text = $"Class Trial · {_s.TurnsToTrial} turni";
                SetBar(1f - (float)_s.TurnsToTrial / Mathf.Max(1, _s.InvestigationLength),
                       Color.FromHtml("FFA23A"));
                break;

            case Phase.Convergence:
                _status.ThemeTypeVariation = "PanelStatusPink";
                _phaseTag.ThemeTypeVariation = "LabelPink";
                _phaseTag.Text = "CONVERGENZA";
                _statusDetail.ThemeTypeVariation = "LabelPinkBig";
                _statusDetail.Text = $"{_s.AtElevatorCount}/{_s.AliveCount} all'atrio";
                SetBar((float)_s.AtElevatorCount / Mathf.Max(1, _s.AliveCount),
                       Color.FromHtml("FF4D8D"));
                break;

            default:
                _status.ThemeTypeVariation = "PanelStatus";
                _phaseTag.ThemeTypeVariation = "LabelDim";
                _phaseTag.Text = "Vita Quotidiana · nessun evento in corso";
                _statusBar.Visible = false;
                _statusDetail.Visible = false;
                break;
        }
    }

    private string Variation(Phase p) => _s.CurrentPhase == p ? "ButtonPrimary" : "";

    private void SetBar(float ratio, Color fill)
    {
        _statusBar.Visible = true;
        _statusDetail.Visible = true;
        _statusBar.MinValue = 0;
        _statusBar.MaxValue = 1;
        _statusBar.Value = Mathf.Clamp(ratio, 0f, 1f);

        var box = new StyleBoxFlat { BgColor = fill };
        box.SetCornerRadiusAll(3);
        _statusBar.AddThemeStyleboxOverride("fill", box);

        var bg = new StyleBoxFlat { BgColor = fill.Darkened(0.72f) };
        bg.SetCornerRadiusAll(3);
        _statusBar.AddThemeStyleboxOverride("background", bg);
    }

    // -------------------------------------------------------------- edificio

    private void RefreshBuilding()
    {
        foreach (Node c in _schoolTower.GetChildren()) c.QueueFree();
        foreach (Node c in _dormTower.GetChildren()) c.QueueFree();

        foreach (var f in _s.Floors.Where(f => f.Tower == Tower.School))
            _schoolTower.AddChild(MakeSlab(f));

        _schoolTower.AddChild(MakeShaft());

        var basement = _s.Floors.FirstOrDefault(f => f.Tower == Tower.Basement);
        if (basement != null)
            _schoolTower.AddChild(MakeSlab(basement));

        foreach (var f in _s.Floors.Where(f => f.Tower == Tower.Dorm))
            _dormTower.AddChild(MakeSlab(f));
    }

    private FloorSlab MakeSlab(Floor f)
    {
        var here = _s.InFloor(f.Id).ToList();
        bool hasBody = _s.CurrentPhase != Phase.Exploration && f.Id == "scuola2";
        string? note = f.Tower == Tower.Basement
            ? (f.Unlocked ? "Class Trial" : "solo ascensore")
            : null;

        string fid = f.Id;
        return FloorSlab.Create(f, here, _selectedFloor == f.Id, hasBody, note,
            () => { _selectedFloor = fid; Refresh(); });
    }

    /// <summary>Il vano che collega l'atrio al basement. Si accende durante la convergenza.</summary>
    private Control MakeShaft()
    {
        bool active = _s.CurrentPhase == Phase.Convergence;

        var wrap = new CenterContainer { CustomMinimumSize = new Vector2(0, 30) };
        var shaft = new PanelContainer
        {
            CustomMinimumSize = new Vector2(22, 28),
            ThemeTypeVariation = "PanelShaft",
        };
        if (active)
        {
            var box = (StyleBoxFlat)shaft.GetThemeStylebox("panel").Duplicate();
            box.BorderColor = Color.FromHtml("FFA23A");
            shaft.AddThemeStyleboxOverride("panel", box);
        }

        shaft.AddChild(new ColorRect
        {
            Color = active ? Color.FromHtml("FFA23A") : Color.FromHtml("3A3A52"),
            CustomMinimumSize = new Vector2(10, 10),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            SizeFlagsVertical = active ? SizeFlags.ShrinkEnd : SizeFlags.ShrinkBegin,
        });
        wrap.AddChild(shaft);
        return wrap;
    }

    // ----------------------------------------------------------------- pianta

    private void RefreshPlan()
    {
        foreach (Node c in _planRows.GetChildren()) c.QueueFree();

        var floor = _s.FindFloor(_selectedFloor);
        if (floor == null) return;

        _planName.Text = floor.Name;
        int here = _s.InFloor(floor.Id).Count();
        _planCount.Text = here == 1 ? "1 presente" : $"{here} presenti";

        // Le stanze sono impaccate in righe da PlanColumns unità; dentro una riga
        // ognuna prende una frazione della larghezza pari alle sue colonne, così la
        // pianta si adatta al pannello invece di scorrere in orizzontale.
        HBoxContainer? row = null;
        int used = 0;

        foreach (var room in floor.Rooms)
        {
            int span = Mathf.Clamp(room.Cols, 1, PlanColumns);
            if (row == null || used + span > PlanColumns)
            {
                row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                row.AddThemeConstantOverride("separation", 8);
                _planRows.AddChild(row);
                used = 0;
            }

            bool body = _s.CurrentPhase != Phase.Exploration
                     && floor.Id == "scuola2" && room.Id == "biblioteca";
            bool elevator = room.Elevator && _s.CurrentPhase == Phase.Convergence;

            var cell = RoomCell.Create(room, _s.InRoom(floor.Id, room.Id).ToList(), elevator, body);
            cell.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            cell.SizeFlagsStretchRatio = span;
            row.AddChild(cell);
            used += span;
        }
    }

    // ---------------------------------------------------------------- roster

    private void RefreshRoster()
    {
        foreach (Node c in _rosterRows.GetChildren()) c.QueueFree();

        foreach (var p in _s.Participants)
        {
            var floor = _s.FindFloor(p.FloorId);
            var room = floor?.Rooms.FirstOrDefault(r => r.Id == p.RoomId);
            _rosterRows.AddChild(RosterRow.Create(p, room?.Name ?? "—", p.AtElevator));
        }
    }
}
