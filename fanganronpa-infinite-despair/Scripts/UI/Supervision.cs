using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Godot;
using Fanganronpa.Core.Llm;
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
	private string _selectedFloor = MapData.StartFloor;

	private Control _empty = null!, _margin = null!;
	private Label _chapter = null!, _turn = null!, _alive = null!, _clock = null!;
	private Label _phaseTag = null!, _statusDetail = null!;
	private ProgressBar _statusBar = null!;

	/// <summary>Il rosso con cui parla il preside. Non e' di nessun personaggio: e' suo.</summary>
	public static readonly Color MonokumaColor = new("#ff4d6d");

	/// <summary>
	/// Quanto resta a video una voce della cronaca prima che arrivi la successiva.
	///
	/// <para>I pensieri di un turno arrivano quasi tutti insieme — le richieste partono in
	/// parallelo — e senza questa pausa quindici scorrevano in un frame: a video restava
	/// l'ultimo e gli altri non li leggeva nessuno. Tre secondi sono il tempo di leggere
	/// due righe; sedici voci vogliono meno di un minuto, e un turno dura di piu'.</para>
	/// </summary>
	private const double ThoughtDelay = 3.0;

	/// <summary>Quante voci della cronaca sono già uscite, e da quanto c'è l'ultima.</summary>
	private int _visible;
	private double _sinceShown;

	/// <summary>L'ultimo avanzamento ricevuto, e quello già mostrato: vedi <see cref="OnTurnProgress"/>.</summary>
	private volatile TurnProgress? _progress;
	private TurnProgress? _progressShown;
	private PanelContainer _status = null!;
	private VBoxContainer _schoolTower = null!, _dormTower = null!, _planRows = null!, _rosterRows = null!;
	private Label _planName = null!, _planCount = null!, _packageName = null!;
	private ThoughtBox _thoughts = null!;
	private ThoughtHistory _history = null!;
	private Button _btnAnnounce = null!;
	private AcceptDialog _announceDialog = null!;
	private TextEdit _announceText = null!;
	private Button _btnExploration = null!, _btnInvestigation = null!, _btnConvergence = null!;
	private Button _btnTurn = null!;

	// I due servizi e il loop nascono al primo turno, non all'apertura della schermata:
	// guardare la supervisione non deve pretendere ne' un modello ne' Rizzo-Flow accesi.
	private LlmProvider? _cloud;
	private RizzoClient? _rizzo;
	private TurnLoop? _loop;
	private CancellationTokenSource? _running;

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
		_clock        = GetNode<Label>($"{bar}/Clock/Value");
		_status       = GetNode<PanelContainer>($"{bar}/Status");
		_phaseTag     = GetNode<Label>($"{bar}/Status/Row/PhaseTag");
		_statusBar    = GetNode<ProgressBar>($"{bar}/Status/Row/Bar");
		_statusDetail = GetNode<Label>($"{bar}/Status/Row/Detail");

		_btnExploration   = GetNode<Button>($"{bar}/PhaseButtons/Exploration");
		_btnInvestigation = GetNode<Button>($"{bar}/PhaseButtons/Investigation");
		_btnConvergence   = GetNode<Button>($"{bar}/PhaseButtons/Convergence");

		_btnTurn = GetNode<Button>($"{bar}/TurnButton");
		_btnTurn.Pressed += () => _ = RunTurnAsync();

		// Le tre fasi non si scelgono piu' a mano: le decide la partita. Restano a video
		// perche' dicono a che punto del ciclo siamo e cosa viene dopo, ma non si cliccano.
		foreach (var b in new[] { _btnExploration, _btnInvestigation, _btnConvergence })
		{
			b.MouseFilter = MouseFilterEnum.Ignore;
			b.FocusMode = FocusModeEnum.None;
			b.ToggleMode = false;
		}
		_btnAnnounce = GetNode<Button>($"{bar}/AnnounceButton");
		_btnAnnounce.Pressed += OpenAnnounce;
		BuildAnnounceDialog();
		BuildChat();

		GetNode<Button>($"{bar}/MenuButton").Pressed +=
			() => GetTree().ChangeSceneToFile(MainMenuScene);

		const string body = "Margin/Page/Body";
		_schoolTower = GetNode<VBoxContainer>($"{body}/BuildingPanel/Column/Towers/SchoolTower");
		_dormTower   = GetNode<VBoxContainer>($"{body}/BuildingPanel/Column/Towers/DormWrap/DormTower");
		_planName    = GetNode<Label>($"{body}/PlanPanel/Stack/Scroll/Column/Head/FloorName");
		_planCount   = GetNode<Label>($"{body}/PlanPanel/Stack/Scroll/Column/Head/Count");
		_planRows    = GetNode<VBoxContainer>($"{body}/PlanPanel/Stack/Scroll/Column/Rows");

		// La finestra dei pensieri sta sotto la pianta, fuori dallo Scroll: deve restare
		// ferma mentre si scorre il piano, altrimenti sparisce proprio quando serve.
		// La cronaca va in fondo alla colonna di sinistra, sotto i piani: si aggiunge da
		// qui invece che nella scena perche' e' l'ultimo figlio, e AddChild mette in fondo.
		_history = ThoughtHistory.Create();
		GetNode<VBoxContainer>($"{body}/BuildingPanel/Column").AddChild(_history);

		_thoughts = ThoughtBox.Create();
		GetNode<VBoxContainer>($"{body}/PlanPanel/Stack").AddChild(_thoughts);
		_packageName = GetNode<Label>($"{body}/RosterPanel/Scroll/Column/PackageName");
		_rosterRows  = GetNode<VBoxContainer>($"{body}/RosterPanel/Scroll/Column/Rows");

		_packageName.Text = _s.RosterTitle;
		Refresh();
	}

	/// <summary>
	/// Un clic sinistro fuori dal menu di stanza lo chiude: è il modo di dir «ho sbagliato»
	/// senza dover scegliere qualcosa. Va intercettato qui, prima della GUI, e la pressione
	/// <b>dentro</b> il menu non si tocca — quella è una voce che si sceglie.
	/// </summary>
	/// <summary>
	/// Fa girare un turno vero: i pensieri al modello configurato, le decisioni a
	/// Rizzo-Flow, e l'applicazione al mondo.
	///
	/// <para>Dura decine di secondi -- un round di 15 personaggi misurava ~41 s di sola
	/// inferenza locale -- quindi il pulsante si spegne mentre gira e la finestra dei
	/// pensieri si riempie man mano che arrivano, invece di restare ferma fino alla fine.</para>
	/// </summary>
	// ---------------------------------------------------------------- menu di stanza

	private RoomMenu? _roomMenu;
	private StudentMenu? _menuAlunno;

	/// <summary>La stanza su cui il menu è aperto: la scelta dell'oggetto atterra lì.</summary>
	private Room _menuRoom = null!;

	/// <summary>Le celle della pianta corrente, con la loro stanza: serve a trovare
	/// quale stanza sta sotto il cursore quando il tasto destro arriva dal fondo del menu
	/// (il menu mangia l'evento prima che la cella lo veda).</summary>
	private readonly List<(Control Cella, Room Stanza)> _cellePianta = new();

	/// <summary>
	/// Apre il menu di stanza sulla pianta. Lo possiede la schermata, non la cella: una
	/// cella si ricostruisce a ogni refresh, e un menu figlio della cella morirebbe con lei.
	/// La scelta dell'oggetto lo chiude, mette l'oggetto nella stanza e ridisegna.
	/// Pubblico perché lo verifica la scena senza simulare il mouse.
	/// </summary>
	public void ShowRoomMenu(Room room, Vector2 cursor)
	{
		_menuRoom = room;
		_roomMenu ??= RoomMenu.Create(item =>
		{
			_s.ItemsIn(_menuRoom.Id).Add(item);
			Refresh();
		});
		if (_roomMenu.GetParent() == null)
		{
			AddChild(_roomMenu);
			_roomMenu.OnOutsideRightClick = pos =>
			{
				var stanza = RoomAt(pos);
				if (stanza != null) ShowRoomMenu(stanza, pos);
				else _roomMenu.Hide();
			};
		}
		_roomMenu.Open(room, cursor, GetViewport().GetVisibleRect());
	}

	/// <summary>La stanza disegnata sotto il punto, o <c>null</c>. Le celle non si muovono
	/// finché la pianta non si ridisegna, quindi il rettangolo salvato al refresh basta.</summary>
	private Room? RoomAt(Vector2 pos)
	{
		foreach (var (cella, stanza) in _cellePianta)
			if (cella.GetGlobalRect().HasPoint(pos))
				return stanza;
		return null;
	}

	/// <summary>
	/// Come sopra, ma dalla sola stanza id: è la via che usano gli strumenti da fuori
	/// (server MCP, verifiche), che non hanno un <see cref="Room"/> in mano.
	/// </summary>
	public void ShowRoomMenu(string roomId, Vector2 cursor)
	{
		var room = _s.Floors.SelectMany(f => f.Rooms).FirstOrDefault(r => r.Id == roomId);
		if (room != null) ShowRoomMenu(room, cursor);
	}

	/// <summary>
	/// Apre il menu degli strumenti del character sul cursore, con la finestra
	/// dell'inventario pronta ad aprirsi al passaggio su «Ispeziona inventario», e la
	/// chat pronta ad aprirsi alla voce «Invia messaggio privato...». Posseduto
	/// dalla schermata, come il menu di stanza.
	/// </summary>
	public void ShowStudentMenu(Participant alunno, Vector2 cursor)
	{
		_menuAlunno ??= StudentMenu.Create(alunno => OpenChat(alunno));
		if (_menuAlunno.GetParent() == null)
		{
			AddChild(_menuAlunno);
			_menuAlunno.OnOutsideRightClick = pos =>
			{
				var qui = StudentAt(pos);
				if (qui != null) ShowStudentMenu(qui, pos);
				else _menuAlunno.Hide();
			};
		}
		_menuAlunno.Open(alunno, cursor, GetViewport().GetVisibleRect());
	}

	/// <summary>L'alunno il cui segnalino sta sotto il punto, o <c>null</c>. I segnalini
	/// non si muovono finché la pianta non si ridisegna, come le celle.</summary>
	private Participant? StudentAt(Vector2 pos)
	{
		foreach (var (cella, _) in _cellePianta)
		{
			if (cella is not RoomCell stanza) continue;
			foreach (var (segnalino, alunno) in stanza.Segnalini)
				if (segnalino.GetGlobalRect().HasPoint(pos))
					return alunno;
		}
		return null;
	}

	/// <summary>Come sopra, ma dal solo id del personaggio: la via degli strumenti esterni.</summary>
	public void ShowStudentMenu(string characterId, Vector2 cursor)
	{
		var alunno = _s.Participants.FirstOrDefault(p => p.Character.Id == characterId);
		if (alunno != null) ShowStudentMenu(alunno, cursor);
	}

	private async System.Threading.Tasks.Task RunTurnAsync()
	{
		if (_running != null) return;

		_running = new CancellationTokenSource();
		_btnTurn.Disabled = true;
		_btnAnnounce.Disabled = true;

		try
		{
			_cloud ??= AppSettings.CreateProvider();
			_rizzo ??= new RizzoClient(AppSettings.RizzoEndpoint);
			_loop ??= TurnLoop.ForServices(_s, _cloud, _rizzo);

			// Progress creato qui: cattura il contesto di sincronizzazione della scena, e
			// le richiamate tornano sul thread principale. Toccare nodi da un altro thread
			// e' il modo piu' rapido per far crashare Godot.
			var avanzamento = new Progress<TurnProgress>(OnTurnProgress);

			var report = await _loop.RunTurnAsync(avanzamento, _running.Token);

			Refresh();
			ReportTurn(report);
		}
		catch (Exception e)
		{
			_statusDetail.Text = "turno interrotto";
			_thoughts.ShowPlaceholder($"Il turno non e' andato a buon fine: {e.Message}");
			GD.PushWarning($"[Supervision] {e}");
		}
		finally
		{
			_running?.Dispose();
			_running = null;
			_btnTurn.Disabled = false;
			_btnAnnounce.Disabled = false;
		}
	}

	/// <summary>
	/// L'avanzamento arriva dai thread delle richieste, e <b>dai nodi di Godot non si tocca
	/// niente fuori dal thread principale</b>: qui si posa soltanto l'ultimo stato, e
	/// <see cref="_Process"/> lo mostra al frame dopo. Fidarsi di <c>Progress&lt;T&gt;</c>
	/// non bastava: nei turni veri il riquadro dei pensieri restava sul segnaposto fino
	/// alla fine, e la barra in alto non diceva mai a che punto fosse.
	///
	/// <para>Un avanzamento perso non è un danno: conta solo l'ultimo.</para>
	/// </summary>
	private void OnTurnProgress(TurnProgress p) => _progress = p;

	public override void _Process(double delta)
	{
		var p = _progress;
		if (p != null && !ReferenceEquals(p, _progressShown))
		{
			_progressShown = p;
			_statusDetail.Text = p.Total > 0 ? $"{p.Step} {p.Done}/{p.Total}" : p.Step;

			// In Vita Quotidiana la barra di stato è nascosta, e con lei finiva nascosto
			// anche l'avanzamento del turno: l'unica riga che dice a che punto siamo.
			_statusDetail.Visible = true;
		}

		AdvanceChronicle(delta);
	}

	/// <summary>
	/// Fa uscire la prossima voce della cronaca, se è passato il suo tempo.
	///
	/// <para>Il registro della partita si riempie man mano che le risposte arrivano; qui si
	/// tiene il segno di quanto ne è già uscito a video. La prima voce non aspetta — dopo
	/// un turno fermo si vuole vedere subito qualcosa — e le altre una ogni
	/// <see cref="ThoughtDelay"/>.</para>
	/// </summary>
	private void AdvanceChronicle(double delta)
	{
		_sinceShown += delta;

		if (_visible >= _s.ThoughtLog.Count) return;
		if (_visible > 0 && _sinceShown < ThoughtDelay) return;

		_visible++;
		_sinceShown = 0;
		RefreshThought();
	}

	/// <summary>
	/// Cosa e' successo nel turno, in chiaro. I problemi si dicono: un turno in cui meta'
	/// cast non ha risposto non deve somigliare a un turno riuscito.
	/// </summary>
	private void ReportTurn(TurnReport report)
	{
		GD.Print($"-- Turno {report.Turn}: {report.CloudSeconds:0.0}s di pensieri, "
			   + $"{report.RizzoSeconds:0.0}s di decisioni");

		foreach (var o in report.Outcomes)
			GD.Print($"   {o.Who.Character.DisplayName,-22} {o.Summary(_s)}"
				   + (o.Problem.Length > 0 ? $"   [{o.Problem}]" : ""));

		if (report.Problems.Count > 0)
		{
			_statusDetail.Text = $"turno {report.Turn}: {report.Problems.Count} non hanno deciso";
			foreach (string pb in report.Problems) GD.Print($"   !! {pb}");
		}
	}

	public override void _ExitTree()
	{
		_running?.Cancel();
		_cloud?.Dispose();
		_rizzo?.Dispose();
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
		RefreshThought();
	}

	/// <summary>
	/// Mostra la voce della cronaca a cui siamo arrivati, e l'elenco fin lì. Non è l'ultima
	/// prodotta: è l'ultima <b>uscita</b>, perché escono una ogni tanto (vedi
	/// <see cref="AdvanceChronicle"/>) e il riquadro e l'elenco devono dire la stessa cosa.
	/// </summary>
	private void RefreshThought()
	{
		var cast = _s.Participants.Select(p => p.Character).ToList();
		var log = _s.ThoughtLog;

		// Una partita nuova svuota il registro: il segno non può restare oltre la fine.
		_visible = Math.Min(_visible, log.Count);
		_history.Show(log, _visible, cast);

		if (_visible == 0)
		{
			_thoughts.ShowPlaceholder("Non c'e' ancora niente da mostrare.");
			return;
		}

		var voce = log[_visible - 1];

		// Chi parla puo' non essere un partecipante: il preside annuncia, e il suo
		// ritratto non viene dal pacchetto dei personaggi.
		if (voce.Who == null)
			_thoughts.ShowAnnouncement(
				voce.Speaker, voce.Text, Monokuma.PortraitPath, MonokumaColor, cast);
		else
			_thoughts.ShowThought(voce.Who, voce.Spoken ? $"«{voce.Text}»" : voce.Text, cast);
	}

	// --------------------------------------------------------------- annuncio

	/// <summary>
	/// Il riquadro per far dire qualcosa a Monokuma. Si costruisce qui e non nella scena
	/// perché è una finestra sopra la schermata, non un pezzo del suo impianto.
	/// </summary>
	private void BuildAnnounceDialog()
	{
		_announceText = new TextEdit
		{
			CustomMinimumSize = new Vector2(560, 170),
			PlaceholderText = "Puhuhuhu! …",
			WrapMode = TextEdit.LineWrappingMode.Boundary,
		};

		_announceDialog = new AcceptDialog
		{
			Title = "Annuncio di Monokuma",
			OkButtonText = "Manda a tutti",
			Name = "AnnounceDialog",
		};
		// Una finestra non eredita il tema della schermata: senza questa riga il riquadro
		// esce col grigio di sistema, in mezzo a tutto il resto che e' scuro.
		_announceDialog.Theme = Theme;

		_announceDialog.AddChild(_announceText);
		AddChild(_announceDialog);

		_announceDialog.Confirmed += SendAnnounce;

		// Un annuncio vuoto non si manda: sarebbe una riga di Monokuma senza parole,
		// nella memoria di tutti.
		_announceText.TextChanged += () =>
			_announceDialog.GetOkButton().Disabled = _announceText.Text.Trim().Length == 0;
	}

	private void OpenAnnounce()
	{
		_announceText.Text = "";
		_announceDialog.GetOkButton().Disabled = true;
		_announceDialog.PopupCentered();
		_announceText.GrabFocus();
	}

	/// <summary>
	/// Manda l'annuncio. <b>Mai durante un turno:</b> <c>Announce</c> scrive nella memoria
	/// di ciascuno, e durante un turno quelle stesse memorie le stanno leggendo i thread
	/// delle richieste — scriverci sopra mentre qualcuno le scorre fa crashare il turno,
	/// o peggio lo fa continuare con un ricordo a metà. Il pulsante è spento mentre il
	/// turno gira; questa è la seconda guardia, per la finestra già aperta.
	/// </summary>
	private void SendAnnounce()
	{
		string testo = _announceText.Text.Trim();
		if (testo.Length == 0) return;

		if (_running != null)
		{
			_statusDetail.Text = "annuncio rimandato: il turno sta girando";
			return;
		}

		_s.Announce(testo);

		// L'annuncio non si mette in coda dietro ai pensieri ancora da mostrare: l'ha
		// scritto chi guarda, in questo momento, e deve comparire adesso.
		_visible = _s.ThoughtLog.Count;
		Refresh();
	}

	// -------------------------------------------------------------- messaggio privato

	private Window _chat = null!;
	private RichTextLabel _chatLog = null!;
	private LineEdit _chatInput = null!;
	private Button _chatInvia = null!;
	private Participant? _chatCon;

	/// <summary>Vero finché il modello non ha risposto: una battuta alla volta, e il
	/// turno non parte nel frattempo — la risposta scrive in memoria come scriverebbe lui.</summary>
	private bool _rispostaInCorso;

	/// <summary>
	/// La chat con un character: si apre alla voce «Invia messaggio privato...» e resta
	/// aperta finché non la si chiude — ogni riga parte subito come messaggio privato
	/// (<see cref="GameSession.Whisper"/>) e la cronaca la mostra man mano. Stessa guardia
	/// del riquadro degli annunci; la conversazione già inviata si ricarica dal registro
	/// quando si riapre.
	/// </summary>
	private void BuildChat()
	{
		_chat = new Window
		{
			Title = "Chat privata",
			Name = "ChatWindow",
			Visible = false,
			Size = new Vector2I(520, 420),
			MinSize = new Vector2I(460, 320),
		};
		// Una finestra non eredita il tema della schermata: senza questa riga esce col
		// grigio di sistema, in mezzo a tutto il resto che e' scuro.
		_chat.Theme = Theme;
		_chat.CloseRequested += () => _chat.Hide();
		AddChild(_chat);

		var corpo = new MarginContainer();
		// Figlio di una Window non si espande da solo: senza gli anchor pieni il contenuto
		// resta alla dimensione minima e la conversazione, che non ha minima, sparisce.
		corpo.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		foreach (var lato in new[] { "margin_left", "margin_right" })
			corpo.AddThemeConstantOverride(lato, 10);
		corpo.AddThemeConstantOverride("margin_top", 8);
		corpo.AddThemeConstantOverride("margin_bottom", 10);
		var colonna = new VBoxContainer();
		colonna.AddThemeConstantOverride("separation", 6);

		colonna.AddChild(new Label
		{
			Text = "Solo lui sente: le righe restano tra voi.",
			ThemeTypeVariation = "LabelH3",
		});

		_chatLog = new RichTextLabel
		{
			Name = "Conversazione",
			BbcodeEnabled = true,
			ScrollFollowing = true,
			SizeFlagsVertical = SizeFlags.ExpandFill,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
		};
		colonna.AddChild(_chatLog);

		var riga = new HBoxContainer();
		riga.AddThemeConstantOverride("separation", 6);

		_chatInput = new LineEdit
		{
			Name = "Input",
			PlaceholderText = "Pssst…",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
		};
		_chatInput.TextSubmitted += _ => SendChat();
		riga.AddChild(_chatInput);

		_chatInvia = new Button { Name = "Invia", Text = "Manda in privato", Disabled = true };
		_chatInvia.Pressed += SendChat;
		riga.AddChild(_chatInvia);
		colonna.AddChild(riga);

		corpo.AddChild(colonna);
		_chat.AddChild(corpo);

		// Come per gli annunci: una riga vuota non si manda.
		_chatInput.TextChanged += newText =>
			_chatInvia.Disabled = newText.Trim().Length == 0;
	}

	/// <summary>
	/// Apre — o sposta — la chat sul character. Quanto già detto in privato si ricarica
	/// dal registro: tutta la conversazione con lui, dal primo turno.
	/// </summary>
	private void OpenChat(Participant to)
	{
		_chatCon = to;
		_chat.Title = $"Chat privata con {to.Character.DisplayName}";
		RicaricaChat();

		if (_chat.Visible)
		{
			_chatInput.GrabFocus();
			return;
		}
		_chat.PopupCentered();
		_chatInput.GrabFocus();
	}

	/// <summary>Riscrive la conversazione dal registro: i messaggi privati a lui, dal più vecchio.</summary>
	/// <summary>Riscrive la conversazione dal registro: chi ha detto cosa, dal più vecchio.
	/// I messaggi del giocatore parlano con la voce di Monokuma, le risposte col nome
	/// del personaggio.</summary>
	private void RicaricaChat()
	{
		var sb = new System.Text.StringBuilder();
		foreach (var v in _s.ThoughtLog)
		{
			if (!v.Privato) continue;
			if (v.Who != _chatCon?.Character && v.To != _chatCon?.Character) continue;

			string colore = ThoughtBox.Hex(v.Who != null
				? ThoughtBox.NameColor(v.Who)
				: MonokumaColor);
			sb.Append($"[b][color={colore}]{ThoughtBox.Escape(v.Speaker)}:[/color][/b] "
					+ $"«{ThoughtBox.Escape(v.Text)}»\n");
		}

		_chatLog.Text = sb.Length == 0
			? "[color=#6c6c80]Ancora niente: la conversazione comincia qui.[/color]"
			: sb.ToString();
	}

	/// <summary>Gli scambi in privato con lui, dall'ultimo a ritroso: il contesto della risposta.</summary>
	private System.Collections.Generic.IReadOnlyList<SpokenThought> Scambi(Participant con) =>
		_s.ThoughtLog.Where(v => v.Privato && (v.Who == con.Character || v.To == con.Character))
			.TakeLast(ChatReply.RigheContesto)
			.ToList();

	/// <summary>
	/// Manda la riga, con la stessa guardia degli annunci: mai durante un turno, perché
	/// <c>Whisper</c> scrive in una memoria che i thread delle richieste stanno leggendo.
	/// </summary>
	/// <summary>
	/// Manda la riga e fa rispondere subito il personaggio. Come per gli annunci, mai
	/// durante un turno: il messaggio e la risposta scrivono in memorie che i thread del
	/// turno stanno leggendo. E vale anche al contrario: finché la risposta non è
	/// arrivata, il turno resta spento, perché tocca le stesse memorie a turno fermo.
	/// </summary>
	private async void SendChat()
	{
		string testo = _chatInput.Text.Trim();
		if (testo.Length == 0 || _chatCon == null) return;

		if (_running != null)
		{
			_statusDetail.Text = "messaggio rimandato: il turno sta girando";
			return;
		}
		if (_rispostaInCorso) return; // una risposta per volta: il bottone è spento comunque

		var destinatario = _chatCon;

		_s.Whisper(destinatario, testo);
		_chatInput.Text = "";
		_chatInvia.Disabled = true;
		RicaricaChat();

		// L'ha scritto chi guarda, in questo momento: deve comparire adesso, non in coda.
		_visible = _s.ThoughtLog.Count;
		Refresh();

		// La risposta parte adesso, fuori dal turno. Il turno resta spento finché non è
		// arrivata: ReceiveReply scrive la memoria del personaggio, e un turno in corso
		// la starebbe leggendo.
		_rispostaInCorso = true;
		_chatInput.Editable = false;
		_chatInput.PlaceholderText = $"{destinatario.Character.ShortName} sta rispondendo…";
		_btnTurn.Disabled = true;
		_btnAnnounce.Disabled = true;
		try
		{
			_cloud ??= AppSettings.CreateProvider();
			var esito = await ChatReply.AskAsync(destinatario.Character, Scambi(destinatario), _cloud);

			if (!esito.Ok || esito.Text.Trim().Length == 0)
			{
				_statusDetail.Text = "il personaggio non ha risposto: "
					+ (esito.Error ?? "battuta vuota dal modello");
				return;
			}

			_s.ReceiveReply(destinatario, esito.Text);
			RicaricaChat();
			_visible = _s.ThoughtLog.Count;
			Refresh();
		}
		catch (System.Exception ex)
		{
			_statusDetail.Text = "il personaggio non ha risposto: " + ex.Message;
		}
		finally
		{
			_rispostaInCorso = false;
			_chatInput.Editable = true;
			_chatInput.PlaceholderText = "Pssst…";
			_chatInvia.Disabled = _chatInput.Text.Trim().Length == 0;
			_btnTurn.Disabled = _running != null;
			_btnAnnounce.Disabled = _running != null;
		}
	}

	// ------------------------------------------------------------------ barra

	private void RefreshTopBar()
	{
		_chapter.Text = _s.Chapter.ToString();
		_turn.Text = _s.Turn.ToString();
		_alive.Text = $"{_s.AliveCount}/{_s.Participants.Count}";
		_clock.Text = $"{_s.ClockHour:00}:00";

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

		// Ogni stanza va dove dicono le sue coordinate: la griglia si occupa del resto.
		// ShowRoomMenu: il tasto destro su una cella apre il menu lì; l'elenco delle celle
		// serve anche a ritrovarle quando il tasto destro arriva dal fondo del menu aperto.
		var grid = new PlanGrid { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_planRows.AddChild(grid);
		grid.Begin(floor.GridWidth, floor.GridHeight);
		_cellePianta.Clear();

		foreach (var room in floor.Rooms)
		{
			// Segnaposto: finché non esistono i cadaveri veri, il badge compare sempre
			// nella stessa stanza fuori dall'esplorazione.
			bool body = _s.CurrentPhase != Phase.Exploration
					 && floor.Id == "scuola2" && room.Id == "libreria";
			bool elevator = room.Elevator && _s.CurrentPhase == Phase.Convergence;

			var cella = RoomCell.Create(room, _s.InRoom(floor.Id, room.Id).ToList(), elevator, body,
				ShowRoomMenu, ShowStudentMenu);
			grid.Place(cella, room);
			_cellePianta.Add((cella, room));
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
