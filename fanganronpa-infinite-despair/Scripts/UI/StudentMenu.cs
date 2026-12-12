using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Fanganronpa.Core;

namespace Fanganronpa.UI;

/// <summary>
/// Il menu degli strumenti di un character, in veste Project Zomboid come il menu di
/// stanza: tasto destro sul segnalino di uno studente nella pianta, e il menu compare
/// sul cursore. «Informazioni» apre la finestra coi dati e la salute; «Ispeziona
/// inventario» apre al passaggio la griglia degli oggetti che porta addosso, come
/// «Genera oggetto» apre il suo catalogo; «Invia messaggio privato...» chiede alla
/// schermata la finestra di scrittura: il messaggio lo sente solo lui.
///
/// <para>È un <see cref="Control"/> nella scena e non una finestra popup a sé — vedi il
/// menu di stanza per il perché: i popup grabano l'input e con gli eventi sintetici
/// finisce nel nulla. Il clic fuori dal pannello colpisce il fondo trasparente, che
/// chiude tutto: menu e finestra d'inventario.</para>
///
/// <para>Ogni oggetto ha per ora la stessa immagine, un colore pieno 256×256 generato
/// qui: quando arriveranno le icone PNG dall'autrice, si caricano per id in
/// <see cref="Icona"/> e il resto non si tocca.</para>
/// </summary>
public partial class StudentMenu : Control
{
    private Participant _alunno = null!;
    private PanelContainer _panel = null!;
    private PanelContainer _finestra = null!;
    private Label _titoloFinestra = null!;
    private GridContainer _griglia = null!;
    private Button _ispezione = null!;
    private Button _messaggio = null!;
    private Texture2D? _icona;

    private Window _info = null!;
    private Button _tabInfo = null!;
    private Button _tabSalute = null!;
    private ScrollContainer _pagInfo = null!;
    private Control _pagSalute = null!;
    private Label _infoNome = null!;
    private Label _infoEtaSesso = null!;
    private Label _infoDescrizioneVoce = null!;
    private Label _infoDescrizione = null!;
    private Label _infoBackstoryVoce = null!;
    private Label _infoBackstory = null!;
    private ProgressBar _saluteBar = null!;
    private Label _saluteStato = null!;

    private Action<Participant>? _onMessage;

    /// <summary>Tasto destro mentre il menu è aperto, da qualche parte della schermata:
    /// chi lo possiede cerca l'alunno sotto il cursore e lo riapre lì, come fa il menu
    /// di stanza con le stanze.</summary>
    public Action<Vector2>? OnOutsideRightClick;

    /// <summary>Crea il menu. <paramref name="onMessage"/> scatta alla voce «Invia
    /// messaggio privato...», con l'alunno destinatario: la finestra di scrittura la
    /// possiede la schermata, come quella degli annunci. La finestra d'inventario si
    /// riempie all'apertura, con l'alunno di turno.</summary>
    public static StudentMenu Create(Action<Participant> onMessage)
    {
        var m = new StudentMenu { Name = "StudentMenu" };
        m._onMessage = onMessage;
        return m;
    }

    /// <summary>Il menu sul cursore, <b>dentro lo schermo</b>. Una nuova apertura su un
    /// altro alunno riparte da qui: la finestra d'inventario, se aperta, si chiude.</summary>
    public void Open(Participant alunno, Vector2 cursor, Rect2 screen)
    {
        _alunno = alunno;

        // I morti non ricevono niente (GameSession.Whisper). L'ispezione resta aperta a
        // tutti: guardare le tasche di un cadavere ha senso.
        _messaggio.Disabled = !_alunno.Alive;
        _info.Hide();
        _finestra.Hide();
        _panel.ResetSize();
        _panel.Position = MenuStile.ClampToScreen(cursor, _panel.GetCombinedMinimumSize(), screen);
        Show();
    }

    public override void _Ready()
    {
        // Fondo che chiude tutto col clic fuori: vedi il menu di stanza.
        AnchorRight = 1;
        AnchorBottom = 1;
        MouseFilter = MouseFilterEnum.Stop;
        GuiInput += OnBackdrop;

        _panel = new PanelContainer { Name = "Radice" };
        _panel.AddThemeStyleboxOverride("panel", MenuStile.FondoPannello());
        var radice = new VBoxContainer();
        radice.AddThemeConstantOverride("separation", 0);

        radice.AddChild(MenuStile.MakeTitolo("Strumenti character"));
        radice.AddChild(MakeVoceInformazioni());
        _ispezione = MakeVoceIspezione();
        radice.AddChild(_ispezione);
        _messaggio = MakeVoceMessaggio();
        radice.AddChild(_messaggio);
        _panel.AddChild(radice);
        AddChild(_panel);

        _finestra = new PanelContainer { Name = "Finestra", Visible = false };
        _finestra.AddThemeStyleboxOverride("panel", MenuStile.FondoPannello());
        var corpo = new VBoxContainer();
        corpo.AddThemeConstantOverride("separation", 6);

        _titoloFinestra = MenuStile.MakeTitolo("Inventario");
        corpo.AddChild(_titoloFinestra);

        _griglia = new GridContainer { Name = "Griglia", Columns = 4 };
        corpo.AddChild(_griglia);

        _finestra.AddChild(corpo);
        AddChild(_finestra);

        // Come il sottomenu del menu di stanza: usciti da entrambi i pannelli, la
        // finestra si richiude da sola.
        _panel.MouseExited += ForseChiudiFinestra;
        _finestra.MouseExited += ForseChiudiFinestra;

        _info = BuildInformazioni();
        AddChild(_info);
    }

    /// <summary>La voce «Informazioni» in cima al menu: apre la finestra coi dati e la
    /// salute del character di turno.</summary>
    private Button MakeVoceInformazioni()
    {
        var (riga, b) = MenuStile.InfrastutturaRiga();

        var nome = new Label { Text = "Informazioni" };
        nome.AddThemeColorOverride("font_color", new Color(0.90f, 0.90f, 0.92f));
        nome.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        nome.VerticalAlignment = VerticalAlignment.Center;
        riga.AddChild(nome);

        b.Name = "Info";
        b.CustomMinimumSize = riga.GetCombinedMinimumSize();
        b.Pressed += ApriInformazioni;
        return b;
    }

    /// <summary>
    /// La finestra «Informazioni»: due tab in veste Zomboid. «Info» porta nome, età,
    /// sesso, descrizione e backstory; «Salute» la condizione generale — barra
    /// verticale colorata e stringa di stato — col posto per lo sprite del corpo.
    /// Lo sprite lo darà l'autrice: per ora un pannello segnaposto ne fa le veci.
    /// </summary>
    private Window BuildInformazioni()
    {
        var w = new Window
        {
            Title = "Informazioni",
            Name = "Informazioni",
            Visible = false,
            Size = new Vector2I(640, 540),
            MinSize = new Vector2I(540, 430),
        };
        // Il tasto ✕ del titolo non nasconde da solo: il segnale va chiuso a mano.
        w.CloseRequested += () => w.Hide();

        var corpo = new MarginContainer();
        corpo.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        foreach (var lato in new[] { "margin_left", "margin_right" })
            corpo.AddThemeConstantOverride(lato, 10);
        corpo.AddThemeConstantOverride("margin_top", 8);
        corpo.AddThemeConstantOverride("margin_bottom", 10);
        var colonna = new VBoxContainer();
        colonna.AddThemeConstantOverride("separation", 8);
        corpo.AddChild(colonna);

        // Le tab: due bottoni piatti, la attiva si accende.
        var tabbe = new PanelContainer();
        tabbe.AddThemeStyleboxOverride("panel", MenuStile.BandaTitolo());
        var tabRiga = new HBoxContainer();
        tabbe.AddChild(tabRiga);
        _tabInfo = MakeTab("Info");
        _tabInfo.Name = "TabInfo";
        _tabSalute = MakeTab("Salute");
        _tabSalute.Name = "TabSalute";
        tabRiga.AddChild(_tabInfo);
        tabRiga.AddChild(_tabSalute);
        colonna.AddChild(tabbe);

        // --- pagina Info ---
        _pagInfo = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        var paginaInfo = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        paginaInfo.AddThemeConstantOverride("separation", 6);
        _pagInfo.AddChild(paginaInfo);

        _infoNome = new Label { Name = "Nome" };
        _infoNome.AddThemeFontSizeOverride("font_size", 20);
        paginaInfo.AddChild(_infoNome);

        _infoEtaSesso = new Label();
        _infoEtaSesso.AddThemeColorOverride("font_color", DimFont());
        paginaInfo.AddChild(_infoEtaSesso);

        (_infoDescrizioneVoce, _infoDescrizione) = MakeParagrafo("Descrizione");
        paginaInfo.AddChild(_infoDescrizioneVoce);
        paginaInfo.AddChild(_infoDescrizione);

        (_infoBackstoryVoce, _infoBackstory) = MakeParagrafo("Backstory");
        paginaInfo.AddChild(_infoBackstoryVoce);
        paginaInfo.AddChild(_infoBackstory);

        colonna.AddChild(_pagInfo);

        // --- pagina Salute ---
        _pagSalute = new HBoxContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _pagSalute.AddThemeConstantOverride("separation", 18);

        // Il posto dello sprite: pannello scuro in scala del corpo, finché l'autrice
        // non manda il disegno con la trasparenza.
        var segnaposto = new PanelContainer { CustomMinimumSize = new Vector2(130, 260) };
        var fondoCorpo = new StyleBoxFlat { BgColor = new Color(0.10f, 0.10f, 0.13f) };
        fondoCorpo.SetCornerRadiusAll(8);
        segnaposto.AddThemeStyleboxOverride("panel", fondoCorpo);
        var scritta = new Label
        {
            Text = "corpo\n\n(in attesa dello sprite\ndell'autrice)",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        scritta.AddThemeColorOverride("font_color", DimFont());
        segnaposto.AddChild(scritta);
        _pagSalute.AddChild(segnaposto);

        var colSalute = new VBoxContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        colSalute.AddThemeConstantOverride("separation", 8);
        _pagSalute.AddChild(colSalute);

        var condVoce = new Label { Text = "Condizione generale" };
        condVoce.AddThemeColorOverride("font_color", DimFont());
        colSalute.AddChild(condVoce);

        // Lo stato sta subito sotto la scritta, come nel pannello di Zomboid.
        _saluteStato = new Label { Name = "Stato" };
        colSalute.AddChild(_saluteStato);

        // La barra è una colonna stretta: senza il vincolo orizzontale si stende su
        // tutta la larghezza della pagina e sembra un muro verde.
        _saluteBar = new ProgressBar
        {
            CustomMinimumSize = new Vector2(22, 210),
            MinValue = 0,
            MaxValue = 1,
            FillMode = (int)ProgressBar.FillModeEnum.BottomToTop,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            ShowPercentage = false,
        };
        var fondoBarra = new StyleBoxFlat { BgColor = new Color(0.09f, 0.09f, 0.11f) };
        fondoBarra.SetCornerRadiusAll(4);
        _saluteBar.AddThemeStyleboxOverride("background", fondoBarra);
        colSalute.AddChild(_saluteBar);

        colonna.AddChild(_pagSalute);

        w.AddChild(corpo);
        MostraTab(true);
        return w;
    }

    /// <summary>Una tab della finestra: bottone piatto, la attiva si accende.</summary>
    private Button MakeTab(string testo)
    {
        var b = new Button { Text = testo, Flat = true };
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        b.AddThemeStyleboxOverride("hover", TabAccesa());
        b.AddThemeColorOverride("font_color", DimFont());
        b.Pressed += () => MostraTab(b == _tabInfo);
        return b;
    }

    /// <summary>Accende la tab scelta e mostra la sua pagina.</summary>
    private void MostraTab(bool info)
    {
        _pagInfo.Visible = info;
        _pagSalute.Visible = !info;
        _tabInfo.AddThemeStyleboxOverride("normal", info ? TabAccesa() : TabSpenta());
        _tabSalute.AddThemeStyleboxOverride("normal", info ? TabSpenta() : TabAccesa());
        _tabInfo.AddThemeColorOverride("font_color", info ? LightFont() : DimFont());
        _tabSalute.AddThemeColorOverride("font_color", info ? DimFont() : LightFont());
    }

    /// <summary>La coppia voce-dim + testo di un paragrafo della pagina Info.</summary>
    private static (Label Voce, Label Testo) MakeParagrafo(string voce)
    {
        var v = new Label { Text = voce };
        v.AddThemeColorOverride("font_color", DimFont());
        var t = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        t.AddThemeColorOverride("font_color", LightFont());
        return (v, t);
    }

    private static StyleBoxFlat TabAccesa()
    {
        var s = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.14f) };
        s.ContentMarginLeft = 12;
        s.ContentMarginRight = 12;
        s.ContentMarginTop = 4;
        s.ContentMarginBottom = 4;
        return s;
    }

    private static StyleBoxFlat TabSpenta()
    {
        var s = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.03f) };
        s.ContentMarginLeft = 12;
        s.ContentMarginRight = 12;
        s.ContentMarginTop = 4;
        s.ContentMarginBottom = 4;
        return s;
    }

    private static Color DimFont() => new(0.72f, 0.72f, 0.76f);

    private static Color LightFont() => new(0.90f, 0.90f, 0.92f);

    /// <summary>Il colore di uno stato di salute: verde quando tutto va, rosso quando no.</summary>
    private static Color ColoreStato(StatoSalute stato) => stato switch
    {
        StatoSalute.Ok => new Color(0.45f, 0.75f, 0.45f),
        StatoSalute.FeriteMinori => new Color(0.85f, 0.78f, 0.35f),
        StatoSalute.FeriteGravi => new Color(0.88f, 0.55f, 0.28f),
        _ => new Color(0.82f, 0.28f, 0.28f),
    };

    /// <summary>Apre — o aggiorna — la finestra delle informazioni sul character di turno.</summary>
    private void ApriInformazioni()
    {
        RiempInformazioni();
        if (!_info.Visible) _info.PopupCentered();
    }

    /// <summary>Compila la finestra col character di turno.</summary>
    private void RiempInformazioni()
    {
        var chi = _alunno.Character;

        _info.Title = $"Informazioni — {chi.DisplayName}";
        _infoNome.Text = chi.DisplayName;
        _infoNome.AddThemeColorOverride("font_color", ThoughtBox.NameColor(chi));
        _infoEtaSesso.Text = $"Età: {chi.Eta}   ·   Sesso: {chi.SexTag}";

        _infoDescrizioneVoce.Visible = chi.Description.Length > 0;
        _infoDescrizione.Visible = chi.Description.Length > 0;
        _infoDescrizione.Text = chi.Description;
        _infoBackstoryVoce.Visible = chi.Backstory.Length > 0;
        _infoBackstory.Visible = chi.Backstory.Length > 0;
        _infoBackstory.Text = chi.Backstory;

        var salute = _alunno.Salute;
        _saluteBar.Value = salute.Condizione;
        var colore = ColoreStato(salute.Stato);
        var riempimento = new StyleBoxFlat { BgColor = colore };
        riempimento.SetCornerRadiusAll(4);
        _saluteBar.AddThemeStyleboxOverride("fill", riempimento);
        _saluteStato.Text = Salute.Etichetta(salute.Stato);
        _saluteStato.AddThemeColorOverride("font_color", colore);
    }

    /// <summary>
    /// La voce «Ispeziona inventario»: al passaggio del cursore apre la finestra
    /// dell'inventario, come la voce «Genera oggetto» del menu di stanza apre il
    /// sottomenu. La freccia a destra lo dice come lì.
    /// </summary>
    private Button MakeVoceIspezione()
    {
        var (riga, b) = MenuStile.InfrastutturaRiga();

        var nome = new Label { Text = "Ispeziona inventario" };
        nome.AddThemeColorOverride("font_color", new Color(0.90f, 0.90f, 0.92f));
        nome.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        nome.VerticalAlignment = VerticalAlignment.Center;
        riga.AddChild(nome);

        var freccia = new Label
        {
            Text = "›",
            CustomMinimumSize = new Vector2(24, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        freccia.AddThemeColorOverride("font_color", new Color(0.55f, 0.63f, 0.88f));
        riga.AddChild(freccia);

        b.Name = "Ispeziona";
        b.CustomMinimumSize = riga.GetCombinedMinimumSize();
        b.MouseEntered += ApriInventario;
        return b;
    }

    /// <summary>La voce «Invia messaggio privato...»: chiude il menu e chiede alla
    /// schermata la finestra di scrittura per l'alunno di turno.</summary>
    private Button MakeVoceMessaggio()
    {
        var (riga, b) = MenuStile.InfrastutturaRiga();

        var nome = new Label { Text = "Invia messaggio privato..." };
        nome.AddThemeColorOverride("font_color", new Color(0.90f, 0.90f, 0.92f));
        nome.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        nome.VerticalAlignment = VerticalAlignment.Center;
        riga.AddChild(nome);

        b.Name = "Messaggio";
        b.CustomMinimumSize = riga.GetCombinedMinimumSize();
        b.Pressed += () => { Hide(); _onMessage?.Invoke(_alunno); };
        return b;
    }

    /// <summary>
    /// La griglia dell'inventario dell'alunno, accanto alla voce e <b>dentro lo schermo</b>:
    /// se a destra non ci sta, si apre a sinistra; se in basso sfora, rientra.
    /// </summary>
    private void ApriInventario()
    {
        _titoloFinestra.Text = $"Inventario di {_alunno.Character.DisplayName}";

        foreach (Node c in _griglia.GetChildren()) c.QueueFree();
        var oggetti = _alunno.Inventory.Items.OrderBy(i => i.InstanceName).ToList();
        if (oggetti.Count == 0)
            _griglia.AddChild(new Label { Text = "Inventario vuoto" });
        else
            foreach (var item in oggetti)
                _griglia.AddChild(MakeCella(item));

        _finestra.ResetSize();
        var schermo = GetViewport().GetVisibleRect();
        var voce = _ispezione.GetGlobalRect();
        float x = _panel.Position.X + _panel.Size.X;
        float y = voce.Position.Y;
        if (x + _finestra.Size.X > schermo.End.X)
            x = _panel.Position.X - _finestra.Size.X;
        if (y + _finestra.Size.Y > schermo.End.Y)
            y = schermo.End.Y - _finestra.Size.Y;
        _finestra.Position = new Vector2(Mathf.Max(0, x), Mathf.Max(0, y));
        _finestra.Show();
    }

    /// <summary>
    /// Usciti dal pannello e dalla finestra, la finestra si richiude — ma solo se il
    /// cursore non è già sopra l'altro: il gesto verso l'interno tocca prima l'uscita di
    /// un pannello e poi l'entrata dell'altro, e chiudere in quel frangente lo spezza.
    /// </summary>
    private void ForseChiudiFinestra()
    {
        var mouse = GetGlobalMousePosition();
        if (_panel.GetGlobalRect().HasPoint(mouse)) return;
        if (_finestra.GetGlobalRect().HasPoint(mouse)) return;
        _finestra.Hide();
    }

    /// <summary>La cella di un oggetto: l'immagine sopra, il nome sotto.</summary>
    private Control MakeCella(Item item)
    {
        var cella = new VBoxContainer();
        cella.AddThemeConstantOverride("separation", 2);

        var immagine = new TextureRect
        {
            Texture = Icona(),
            CustomMinimumSize = new Vector2(96, 96),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        };
        cella.AddChild(immagine);

        var nome = new Label
        {
            Text = item.InstanceName,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(96, 0),
        };
        nome.AddThemeColorOverride("font_color", new Color(0.90f, 0.90f, 0.92f));
        cella.AddChild(nome);
        return cella;
    }

    /// <summary>
    /// L'immagine dell'oggetto: per ora un colore pieno 256×256, uguale per tutti.
    /// Quando arriveranno le icone PNG dell'autrice, qui si carica quella dell'id.
    /// </summary>
    private Texture2D Icona()
    {
        if (_icona == null)
        {
            var img = Image.CreateEmpty(256, 256, false, Image.Format.Rgba8);
            img.Fill(new Color(0.47f, 0.43f, 0.36f));
            _icona = ImageTexture.CreateFromImage(img);
        }
        return _icona;
    }

    private void OnBackdrop(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            Hide();
        else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } click)
            OnOutsideRightClick?.Invoke(click.Position);
    }
}
