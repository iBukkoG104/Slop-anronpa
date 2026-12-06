using System.Collections.Generic;
using System.Linq;
using Godot;
using Fanganronpa.Core;
using Fanganronpa.Data;

namespace Fanganronpa.UI;

/// <summary>
/// Selezione degli studenti che giocano la partita. La struttura della schermata sta in
/// <c>Scenes/PackageSelect.tscn</c>; qui restano l'elenco, la scelta e l'avvio.
///
/// <para>Il cast si compone <b>a mano</b>, cliccando i segnalini, e può pescare da
/// <b>pacchetti diversi</b>: la lista a sinistra sceglie quale pacchetto sfogliare, non
/// quale giocare. Da <see cref="RosterBuilder.MinRosterSize"/> a
/// <see cref="RosterBuilder.MaxRosterSize"/> studenti.</para>
///
/// <para>"Riempi a caso" completa il cast pescando dai disponibili: è il comportamento
/// vecchio, tenuto perché provare una partita non deve costare venti clic.</para>
///
/// <para>L'invariante di identità passa da <see cref="RosterBuilder.CanAdd"/> e viene
/// <b>mostrata</b>: un segnalino che non può entrare resta visibile ma spento, col motivo
/// nel tooltip, invece di sparire o di far fallire l'avvio.</para>
/// </summary>
public partial class PackageSelect : Control
{
	public const string MainMenuScene = "res://Scenes/MainMenu.tscn";
	public const string SupervisionScene = "res://Scenes/Supervision.tscn";

	/// <summary>Lato dei segnalini nell'elenco del pacchetto sfogliato.</summary>
	private const int PreviewMarkerSize = 44;

	/// <summary>Lato dei segnalini nella barra del cast.</summary>
	private const int CastMarkerSize = 36;

	private List<CharacterPackage> _packages = new();

	/// <summary>Tutti i personaggi di tutti i pacchetti: il bacino da cui si pesca.</summary>
	private List<CharacterDefinition> _pool = new();

	/// <summary>Il cast scelto finora, in ordine di scelta.</summary>
	private readonly List<CharacterDefinition> _cast = new();

	/// <summary>Note sulla composizione: travestimenti caduti e simili.</summary>
	private readonly List<string> _notes = new();

	/// <summary>Le righe dell'elenco, appaiate al pacchetto che mostrano.</summary>
	private readonly List<(PackageRow Row, CharacterPackage Package)> _rows = new();
	private readonly RandomNumberGenerator _rng = new();

	private CharacterPackage? _viewing;

	/// <summary>Il pacchetto attualmente disegnato nella griglia, per sapere se va ricostruita.</summary>
	private CharacterPackage? _gridPackage;

	/// <summary>I segnalini della griglia, riusati fra un aggiornamento e l'altro.</summary>
	private readonly List<PickMarker> _gridMarkers = new();

	private int _target = RosterBuilder.DefaultRosterSize;
	private string _status = "";

	private VBoxContainer _list = null!, _errors = null!, _warnings = null!, _notesList = null!;
	private Label _found = null!, _detailName = null!, _detailDesc = null!;
	private Label _detailIds = null!, _detailComp = null!, _warningsTitle = null!, _pickHint = null!;
	private Label _count = null!, _targetLabel = null!, _castEmpty = null!, _statusLabel = null!;
	private HFlowContainer _markerGrid = null!, _castGrid = null!;
	private ScrollContainer _rightScroll = null!;
	private Button _start = null!, _fill = null!, _clear = null!, _up = null!, _down = null!;

	public override void _Ready()
	{
		const string page = "Margin/Page";
		const string detail = $"{page}/Split/RightScroll/Detail";
		const string head = $"{page}/CastPanel/Cast/CastHead";

		_found         = GetNode<Label>($"{page}/FoundLabel");
		_errors        = GetNode<VBoxContainer>($"{page}/Errors");
		_list          = GetNode<VBoxContainer>($"{page}/Split/LeftScroll/PackageList");
		_rightScroll   = GetNode<ScrollContainer>($"{page}/Split/RightScroll");
		_detailName    = GetNode<Label>($"{detail}/DetailName");
		_detailDesc    = GetNode<Label>($"{detail}/DetailDescription");
		_detailIds     = GetNode<Label>($"{detail}/DetailIds");
		_detailComp    = GetNode<Label>($"{detail}/DetailComposition");
		_pickHint      = GetNode<Label>($"{detail}/PickHint");
		_markerGrid    = GetNode<HFlowContainer>($"{detail}/MarkerGrid");
		_warningsTitle = GetNode<Label>($"{detail}/WarningsTitle");
		_warnings      = GetNode<VBoxContainer>($"{detail}/WarningsList");

		_count         = GetNode<Label>($"{head}/CountLabel");
		_targetLabel   = GetNode<Label>($"{head}/TargetLabel");
		_down          = GetNode<Button>($"{head}/TargetDown");
		_up            = GetNode<Button>($"{head}/TargetUp");
		_fill          = GetNode<Button>($"{head}/FillButton");
		_clear         = GetNode<Button>($"{head}/ClearButton");
		_castGrid      = GetNode<HFlowContainer>($"{page}/CastPanel/Cast/CastScroll/CastGrid");
		_castEmpty     = GetNode<Label>($"{page}/CastPanel/Cast/CastEmpty");
		_notesList     = GetNode<VBoxContainer>($"{page}/CastPanel/Cast/NotesList");

		_statusLabel   = GetNode<Label>($"{page}/BottomBar/StatusLabel");
		_start         = GetNode<Button>($"{page}/BottomBar/StartButton");

		GetNode<Button>($"{page}/BottomBar/BackButton").Pressed +=
			() => GetTree().ChangeSceneToFile(MainMenuScene);

		_start.Pressed += OnStart;
		_fill.Pressed  += OnFill;
		_clear.Pressed += OnClear;
		_down.Pressed  += () => NudgeTarget(-1);
		_up.Pressed    += () => NudgeTarget(+1);

		_rng.Randomize();

		_packages = PackageLoader.ScanPackages();
		_pool = _packages.SelectMany(p => p.Characters).ToList();

		_found.Text = $"{_packages.Count} pacchetti trovati in {PackageLoader.PackagesRoot}"
					+ $"  ·  {_pool.Count} personaggi disponibili in tutto";

		foreach (string err in PackageLoader.LastErrors)
			_errors.AddChild(MakeLine("⚠  " + err, "LabelAmber"));

		BuildList();

		_viewing = _packages.FirstOrDefault(p => p.Characters.Count > 0);
		RefreshAll();
	}

	// ------------------------------------------------------------------ elenco pacchetti

	private void BuildList()
	{
		Clear(_list);
		_rows.Clear();

		if (_packages.Count == 0)
		{
			_list.AddChild(MakeLine(
				"Nessun pacchetto trovato.\nServe una cartella con metadata.json.", "LabelDim"));
			return;
		}

		foreach (var pkg in _packages)
		{
			var local = pkg;
			var row = PackageRow.Create(pkg, () => View(local));
			_rows.Add((row, pkg));
			_list.AddChild(row);
		}
	}

	/// <summary>Mostra il contenuto di un pacchetto a destra. Non cambia il cast.</summary>
	private void View(CharacterPackage pkg)
	{
		_viewing = pkg;
		RefreshAll();
	}

	// ------------------------------------------------------------------ scelta

	/// <summary>
	/// Aggiunge o toglie un personaggio dal cast. Quando l'invariante blocca l'aggiunta, il
	/// motivo finisce nella barra di stato: niente clic che non fanno niente in silenzio.
	/// </summary>
	private void Toggle(CharacterDefinition def)
	{
		var already = _cast.FirstOrDefault(c => c.Id == def.Id && c.PackageId == def.PackageId);
		if (already != null)
		{
			_cast.Remove(already);
			_status = $"{already.DisplayName} esce dal cast.";
			RefreshAll();
			return;
		}

		if (_cast.Count >= RosterBuilder.MaxRosterSize)
		{
			_status = $"Il cast è pieno: massimo {RosterBuilder.MaxRosterSize} studenti.";
			RefreshAll();
			return;
		}

		var check = RosterBuilder.CanAdd(def, _cast, _pool);
		if (!check.Accepted)
		{
			_status = check.Note ?? $"{def.DisplayName} non può entrare.";
			RefreshAll();
			return;
		}

		RosterBuilder.Add(_cast, check, _notes);
		_status = check.Status == SelectionStatus.Adjusted && check.Note != null
			? check.Note
			: $"{check.Entering!.DisplayName} entra nel cast.";
		RefreshAll();
	}

	private void OnFill()
	{
		int before = _cast.Count;
		int added = RosterBuilder.FillRandom(_cast, _pool, _target, _rng, _notes);

		_status = _cast.Count >= _target
			? $"Aggiunti {added} studenti a caso."
			: $"Aggiunti {added} studenti, ma i personaggi disponibili bastano solo per {_cast.Count}.";

		if (added == 0 && before > 0 && before >= _target)
			_status = $"Il cast ha già {before} studenti: alza il numero per aggiungerne altri.";

		RefreshAll();
	}

	private void OnClear()
	{
		_cast.Clear();
		_notes.Clear();
		_status = "Cast svuotato.";
		RefreshAll();
	}

	private void NudgeTarget(int delta)
	{
		_target = Mathf.Clamp(_target + delta, RosterBuilder.MinRosterSize, RosterBuilder.MaxRosterSize);
		_status = $"«Riempi a caso» porterà il cast a {_target} studenti.";
		RefreshAll();
	}

	// ------------------------------------------------------------------ disegno

	private void RefreshAll()
	{
		// Lo scorrimento va tenuto fermo a mano: il riquadro del cast che compare o cresce
		// rimescola il layout, e una lista che salta sotto il cursore sposta il bersaglio
		// del clic successivo. Si ripristina a fine frame, quando il layout si e' assestato.
		int scroll = _rightScroll.ScrollVertical;

		RefreshDetail();
		RefreshCast();

		CallDeferred(nameof(RestoreScroll), scroll);
	}

	private void RestoreScroll(int value) => _rightScroll.ScrollVertical = value;

	private void RefreshDetail()
	{
		foreach (var (row, pkg2) in _rows)
			row.SetPressedNoSignal(pkg2 == _viewing);

		bool rebuild = _viewing != _gridPackage;
		if (rebuild)
		{
			Clear(_markerGrid);
			_gridMarkers.Clear();
			_gridPackage = _viewing;
		}

		Clear(_warnings);

		if (_viewing == null)
		{
			_detailName.Text = "Nessun pacchetto";
			_detailDesc.Text = "";
			_detailIds.Text = "";
			_detailComp.Text = "";
			_pickHint.Visible = false;
			_warningsTitle.Visible = false;
			return;
		}

		var pkg = _viewing;
		_detailName.Text = pkg.Name;
		_detailDesc.Text = pkg.Description;
		_detailIds.Text = $"id: {pkg.Id}   ·   {pkg.Characters.Count} voci caricate"
						+ $"   ·   dichiarate: {pkg.DeclaredCount}";

		int m  = pkg.Characters.Count(c => c.Sex == Sex.Male);
		int f  = pkg.Characters.Count(c => c.Sex == Sex.Female);
		int nb = pkg.Characters.Count(c => c.Sex == Sex.NonBinary);
		int ns = pkg.Characters.Count(c => c.Sex == Sex.Unspecified);
		_detailComp.Text = $"{m} M · {f} F · {nb} NB" + (ns > 0 ? $" · {ns} non dichiarato" : "");

		int chosenHere = pkg.Characters.Count(c => IsChosen(c));
		_pickHint.Visible = true;
		// Testo di lunghezza stabile: una riga che diventa due farebbe muovere la griglia
		// sotto il cursore.
		_pickHint.Text = $"Clicca un segnalino per aggiungerlo o toglierlo.  "
					   + $"Da qui nel cast: {chosenHere}.";

		bool full = _cast.Count >= RosterBuilder.MaxRosterSize;

		if (rebuild)
			foreach (var def in pkg.Characters)
			{
				var local = def;
				var pick = PickMarker.Create(
					def, PreviewMarkerSize, IsChosen(def), null, () => Toggle(local));
				_gridMarkers.Add(pick);
				_markerGrid.AddChild(pick);
			}

		// Aggiornamento sul posto: gli stessi nodi cambiano stato. Ricostruirli a ogni clic
		// faceva saltare lo scorrimento e spostava il bersaglio del clic successivo.
		foreach (var pick in _gridMarkers)
		{
			var def = pick.Character;
			var local = def;
			bool chosen = IsChosen(def);

			SelectionCheck? check = chosen
				? null
				: full
					? new SelectionCheck(SelectionStatus.Blocked,
						$"Il cast è pieno: massimo {RosterBuilder.MaxRosterSize} studenti.", null)
					: RosterBuilder.CanAdd(def, _cast, _pool);

			pick.Fill(def, PreviewMarkerSize, chosen, check, () => Toggle(local));
		}

		_warningsTitle.Visible = pkg.Warnings.Count > 0;
		foreach (string w in pkg.Warnings)
			_warnings.AddChild(MakeLine("·  " + w, "LabelDim"));
	}

	/// <summary>
	/// Svuota un contenitore <b>subito</b>. <c>QueueFree</c> da solo libera a fine frame, e
	/// nel frattempo il contenitore terrebbe vecchi e nuovi figli insieme: nodi cliccabili
	/// fantasma sovrapposti a quelli buoni.
	/// </summary>
	private static void Clear(Node container)
	{
		foreach (Node c in container.GetChildren())
		{
			container.RemoveChild(c);
			c.QueueFree();
		}
	}

	private void RefreshCast()
	{
		_count.Text = $"Cast: {_cast.Count}";
		_targetLabel.Text = _target.ToString();
		_down.Disabled = _target <= RosterBuilder.MinRosterSize;
		_up.Disabled = _target >= RosterBuilder.MaxRosterSize;
		_clear.Disabled = _cast.Count == 0;
		_fill.Disabled = _cast.Count >= _target;

		Clear(_castGrid);
		foreach (var def in _cast)
		{
			var local = def;
			_castGrid.AddChild(PickMarker.Create(
				def, CastMarkerSize, selected: true, check: null, onPressed: () => Toggle(local)));
		}

		_castEmpty.Visible = _cast.Count == 0;

		Clear(_notesList);
		foreach (string n in _notes.TakeLast(3))
			_notesList.AddChild(MakeLine("·  " + n, "LabelPink"));

		bool valid = RosterBuilder.IsValidSize(_cast.Count);
		_start.Disabled = !valid;
		_start.Text = valid ? $"Avvia con {_cast.Count} studenti" : "Avvia simulazione";

		_statusLabel.Text = _status.Length > 0
			? _status
			: $"Servono da {RosterBuilder.MinRosterSize} a {RosterBuilder.MaxRosterSize} studenti.";

		if (!valid && _cast.Count > 0 && _cast.Count < RosterBuilder.MinRosterSize)
			_statusLabel.Text = $"Ancora {RosterBuilder.MinRosterSize - _cast.Count} per arrivare "
							  + $"al minimo di {RosterBuilder.MinRosterSize}.";
	}

	private bool IsChosen(CharacterDefinition def) =>
		_cast.Any(c => c.Id == def.Id && c.PackageId == def.PackageId);

	// ------------------------------------------------------------------ avvio

	private void OnStart()
	{
		if (!RosterBuilder.IsValidSize(_cast.Count)) return;

		var session = GameSession.Instance;
		if (session == null)
		{
			GD.PushError("[PackageSelect] Autoload GameSession non registrato.");
			return;
		}

		// Un cast tutto dello stesso pacchetto conserva il nome del pacchetto; un cast
		// misto non appartiene a nessuno e lo dice.
		var sources = _cast.Select(c => c.PackageId).Distinct().ToList();
		var single = sources.Count == 1 ? _packages.FirstOrDefault(p => p.Id == sources[0]) : null;
		string title = single?.Name ?? $"Cast misto · {sources.Count} pacchetti";

		session.StartSimulation(_cast.ToList(), title, single, _notes);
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
