using System;
using Godot;
using Fanganronpa.Data;

namespace Fanganronpa.UI;

/// <summary>
/// Segnalino di un personaggio: quadrato con bordo bianco, fondo del colore del
/// personaggio e ritratto dentro. Senza ritratto mostra le iniziali.
///
/// Il layout e lo stile vivono in <c>Scenes/Components/Marker.tscn</c> e nel tema;
/// qui resta solo il riempimento con i dati e la regola proporzionale del bordo.
/// </summary>
public partial class Marker : VBoxContainer
{
	/// <summary>Rapporto fra bordo bianco e lato, misurato sugli asset (20/296).</summary>
	public const float BorderRatio = 0.068f;
	/// <summary>Rapporto fra raggio degli angoli e lato.</summary>
	public const float RadiusRatio = 0.14f;

	private static readonly PackedScene Scene = GD.Load<PackedScene>("res://Scenes/Components/Marker.tscn");
	private static ShaderMaterial? _deadMaterial;
	private static StyleBoxFlat? _frameStyle;

	private PanelContainer _frame = null!;
	private PanelContainer _fill = null!;
	private TextureRect _portrait = null!;
	private Label _initials = null!;
	private Label _name = null!;

	/// <summary>Tasto destro sul segnalino, con la posizione in coordinate viewport.
	/// Lo chiama chi ha la scena, per aprire il menu degli strumenti dell'alunno.</summary>
	public Action<Vector2>? OnRightClick;

	/// <summary>Il segnale si collega una volta sola: <c>_Ready</c> corre due volte, a mano
	/// in <see cref="Create"/> e da Godot quando il segnalino entra nell'albero.</summary>
	private bool _wired;

	public override void _Ready()
	{
		_frame = GetNode<PanelContainer>("Frame");
		_fill = GetNode<PanelContainer>("Frame/Fill");
		_portrait = GetNode<TextureRect>("Frame/Fill/Portrait");
		_initials = GetNode<Label>("Frame/Fill/Initials");
		_name = GetNode<Label>("NameLabel");

		if (_wired) return;
		_wired = true;

		// Il tasto destro sul segnalino apre il menu dell'alunno: i figli non devono
		// mangiare l'evento, quindi passano tutto al segnalino che lo rimanda in alto.
		_portrait.MouseFilter = MouseFilterEnum.Ignore;
		_initials.MouseFilter = MouseFilterEnum.Ignore;
		_name.MouseFilter = MouseFilterEnum.Ignore;
		_fill.MouseFilter = MouseFilterEnum.Pass;
		GuiInput += OnGuiInput;
		_frame.GuiInput += OnGuiInput;
	}

	private void OnGuiInput(InputEvent e)
	{
		// La posizione dell'evento, non quella del cursore di sistema: con gli eventi
		// sintetici (server MCP, replay) il cursore di sistema sta dove l'ha lasciato
		// l'ultima mossa fisica, e il menu atterrerà nel posto sbagliato.
		if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } click)
			OnRightClick?.Invoke(GetGlobalRect().Position + click.Position);
	}

	/// <summary>Crea un segnalino pronto all'uso.</summary>
	public static Marker Create(CharacterDefinition def, int size, bool dead = false, bool showName = false)
	{
		var m = Scene.Instantiate<Marker>();
		m._Ready();
		m.Fill(def, size, dead, showName);
		return m;
	}

	/// <summary>Riempie il segnalino. Il bordo e il raggio sono proporzionali al lato.</summary>
	public void Fill(CharacterDefinition def, int size, bool dead, bool showName)
	{
		PackageLoader.EnsureMarker(def);

		int border = Mathf.Max(1, Mathf.RoundToInt(size * BorderRatio));
		int radius = Mathf.Max(2, Mathf.RoundToInt(size * RadiusRatio));

		_frame.CustomMinimumSize = new Vector2(size, size);
		_frame.TooltipText = Tooltip(def, dead);

		// Il bordo bianco e' il margine interno della cornice: scala con la dimensione
		// invece di essere fissato, cosi' il segnalino resta leggibile da 18px a 64px.
		var frameBox = (StyleBoxFlat)FrameStyle().Duplicate();
		frameBox.ContentMarginLeft = frameBox.ContentMarginRight = border;
		frameBox.ContentMarginTop = frameBox.ContentMarginBottom = border;
		frameBox.SetCornerRadiusAll(radius);
		_frame.AddThemeStyleboxOverride("panel", frameBox);

		var fillBox = new StyleBoxFlat { BgColor = def.Tint };
		fillBox.SetCornerRadiusAll(Mathf.Max(1, radius - border));
		_fill.AddThemeStyleboxOverride("panel", fillBox);

		bool hasPortrait = def.Marker != null;
		_portrait.Visible = hasPortrait;
		_initials.Visible = !hasPortrait;

		if (hasPortrait)
		{
			_portrait.Texture = def.Marker;
		}
		else
		{
			_initials.Text = Initials(def.DisplayName);
			_initials.AddThemeFontSizeOverride("font_size", Mathf.Max(7, Mathf.RoundToInt(size * 0.38f)));
			_initials.AddThemeColorOverride("font_color",
				IsLight(def.Tint) ? Color.FromHtml("141018") : Colors.White);
		}

		_name.Visible = showName;
		if (showName)
		{
			_name.Text = def.ShortName;
			_name.CustomMinimumSize = new Vector2(size + 6, 0);
			if (dead) _name.AddThemeColorOverride("font_color", Color.FromHtml("6E6E85"));
		}

		_frame.Material = dead ? DeadMaterial : null;
	}

	/// <summary>
	/// Lo stile della cornice, preso dal tema <b>come risorsa</b> invece che dal contesto del
	/// nodo. <see cref="Fill"/> viene chiamato da <see cref="Create"/> prima che il segnalino
	/// entri nell'albero, e li' <c>GetThemeStylebox</c> non ha un tema da cui pescare:
	/// restituisce il grigio di default di Godot, che l'override poi fissa per sempre. Il
	/// bordo bianco finiva cosi' dipinto quasi nero su fondo nero, invisibile — e l'unico
	/// bordo che si vedeva era quello gia' disegnato dentro i PNG.
	/// </summary>
	private static StyleBoxFlat FrameStyle() =>
		_frameStyle ??= (StyleBoxFlat)GD.Load<Theme>("res://UI/Theme.tres")
			.GetStylebox("panel", "PanelMarker");

	/// <summary>Materiale che desatura e attenua, condiviso da tutti i deceduti.</summary>
	private static ShaderMaterial DeadMaterial
	{
		get
		{
			_deadMaterial ??= new ShaderMaterial
			{
				Shader = GD.Load<Shader>("res://Shaders/grayscale.gdshader"),
			};
			return _deadMaterial;
		}
	}

	private static string Tooltip(CharacterDefinition def, bool dead)
	{
		string s = $"{def.DisplayName}  ({def.SexTag})\n{def.DisplayUltimate}";
		if (def.IsDisguised) s += $"\n(in realtà {def.TrueName})";
		if (dead) s += "\n† deceduto";
		return s;
	}

	private static string Initials(string name)
	{
		string res = "";
		foreach (string part in name.Split(' ', System.StringSplitOptions.RemoveEmptyEntries))
		{
			res += char.ToUpperInvariant(part[0]);
			if (res.Length >= 2) break;
		}
		return res.Length > 0 ? res : "?";
	}

	private static bool IsLight(Color c) => 0.299f * c.R + 0.587f * c.G + 0.114f * c.B > 0.59f;
}
