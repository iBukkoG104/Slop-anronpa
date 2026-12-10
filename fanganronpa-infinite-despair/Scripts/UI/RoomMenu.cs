using System;
using Godot;
using Fanganronpa.Core;

namespace Fanganronpa.UI;

/// <summary>
/// Il menu di stanza, in stile Project Zomboid: tasto destro sulla cella della pianta, e
/// il menu compare sul cursore. La voce radice è «Strumenti», che apre al passaggio il
/// sottomenu «Genera oggetto» col catalogo; le categorie sono per ora «N/A» in attesa del
/// json degli oggetti.
///
/// <para>È un <see cref="Control"/> nella scena e non una finestra popup a sé: i popup di
/// Godot, mentre sono aperti, si prendono tutto l'input — né <c>_Input</c> né il segnale
/// <c>WindowInput</c> vedono più un clic fuori, e con gli eventi sintetici (server MCP,
/// replay) finisce nel nulla. Misurato. Da Control normale il routing è quello di sempre:
/// il clic fuori dal pannello colpisce il fondo trasparente, che chiude; il tasto destro
/// sul fondo è un «riapri qui» (<see cref="OnOutsideRightClick"/>), il clic su una voce
/// genera l'oggetto.</para>
///
/// <para>Costruito da codice e non in scena perché è una finestra sopra la schermata,
/// come il riquadro d'annuncio, e perché il suo contenuto cambia col catalogo.</para>
/// </summary>
public partial class RoomMenu : Control
{
    private Room _room = null!;
    private Action<Item>? _onPick;
    private PanelContainer _panel = null!;
    private PanelContainer _subPanel = null!;
    private Button _rigaStrumenti = null!;
    private VBoxContainer _catalog = null!;

    /// <summary>
    /// Tasto destro mentre il menu è aperto, da qualche parte della schermata: chi lo
    /// possiede decide se lì sotto c'è una stanza e lo riapre in quel punto. Il fondo
    /// mangia l'evento prima che arrivi alle celle, quindi non può bastare il routing
    /// normale — chi ha il menu sa dove rimandarlo.
    /// </summary>
    public Action<Vector2>? OnOutsideRightClick;

    /// <summary>Il menu sul cursore, <b>dentro lo schermo</b>: misura il pannello e tira
    /// indietro la posizione quando sborderebbe a destra o in basso, perché un menu mezzo
    /// fuori non si legge né si clicca. Una riapertura su un'altra stanza riparte da qui:
    /// il sottomenu, se aperto, si chiude e si riaprira al passaggio.</summary>
    public void Open(Room room, Vector2 cursor, Rect2 screen)
    {
        _room = room;
        _subPanel.Hide();
        _panel.ResetSize();
        _panel.Position = ClampToScreen(cursor, _panel.GetCombinedMinimumSize(), screen);
        Show();
    }

    /// <summary>La posizione del pannello, fermata dentro <paramref name="screen"/>. Puro: verificato in <c>MenuChecks</c>.</summary>
    public static Vector2 ClampToScreen(Vector2 pos, Vector2 size, Rect2 screen) =>
        MenuStile.ClampToScreen(pos, size, screen);

    /// <summary>
    /// Crea il menu. <paramref name="onPick"/> scatta quando si sceglie un oggetto dal
    /// catalogo, con l'oggetto scelto; la stanza corrente la conosce chi lo ha aperto.
    /// </summary>
    public static RoomMenu Create(Action<Item> onPick)
    {
        var m = new RoomMenu { Name = "RoomMenu" };
        m._onPick = onPick;
        return m;
    }

    public override void _Ready()
    {
        // Copre tutta la schermata: è il fondo che prende il clic «altrove» e chiude il
        // menu. Trasparente: non disegna niente, ma con MouseFilter Stop si mangia il clic
        // prima che arrivi alle celle sotto — chi ha sbagliato non vuole anche azionare
        // ciò che stava sotto il cursore. Il tasto destro invece lo passa a chi ha il
        // menu: è un «riapri qui», non un errore da annullare.
        AnchorRight = 1;
        AnchorBottom = 1;
        MouseFilter = MouseFilterEnum.Stop;
        GuiInput += OnBackdrop;

        // La veste è quella del menu contestuale di Project Zomboid (reference
        // 2026-12-10): pannello nero semi-trasparente, voci che si schiariscono al
        // passaggio, colonna categoria a destra.
        _panel = new PanelContainer { Name = "Radice" };
        _panel.AddThemeStyleboxOverride("panel", MenuStile.FondoPannello());
        var radice = new VBoxContainer();
        radice.AddThemeConstantOverride("separation", 0);

        radice.AddChild(MenuStile.MakeTitolo("Strumenti"));
        _rigaStrumenti = MakeRigaRadice("Genera oggetto");
        radice.AddChild(_rigaStrumenti);
        _panel.AddChild(radice);
        AddChild(_panel);

        _subPanel = new PanelContainer { Name = "Sottomenu", Visible = false };
        _subPanel.AddThemeStyleboxOverride("panel", MenuStile.FondoPannello());
        var sottomenu = new VBoxContainer();
        sottomenu.AddThemeConstantOverride("separation", 0);

        sottomenu.AddChild(MakeTestataColonne());
        _catalog = new VBoxContainer { Name = "Catalogo" };
        foreach (var item in ItemCatalog.All)
            _catalog.AddChild(MakeVoce(item));
        sottomenu.AddChild(_catalog);

        _subPanel.AddChild(sottomenu);
        AddChild(_subPanel);
        _panel.MouseExited += ForseChiudiSottomenu;
        _subPanel.MouseExited += ForseChiudiSottomenu;
    }

    
    
    
    /// <summary>
    /// Le due intestazioni di colonna del sottomenu — «Oggetto» e «Categoria» — sulla
    /// stessa geometria delle righe che stanno sotto, perché le colonne combacino.
    /// </summary>
    private static Control MakeTestataColonne()
    {
        var testa = new PanelContainer();
        testa.AddThemeStyleboxOverride("panel", MenuStile.BandaTitolo());
        var colonne = new HBoxContainer();

        var oggetto = new Label { Text = "Oggetto" };
        oggetto.AddThemeColorOverride("font_color", new Color(0.72f, 0.72f, 0.76f));
        oggetto.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        colonne.AddChild(oggetto);

        var categoria = new Label { Text = "Categoria", CustomMinimumSize = new Vector2(90, 0) };
        categoria.AddThemeColorOverride("font_color", new Color(0.72f, 0.72f, 0.76f));
        colonne.AddChild(categoria);

        testa.AddChild(colonne);
        return testa;
    }

    /// <summary>
    /// La voce radice «Strumenti»: al passaggio del cursore apre il sottomenu, con la
    /// freccia a destra che lo dice come in Project Zomboid.
    /// </summary>
    private Button MakeRigaRadice(string testo)
    {
        var (riga, b) = MenuStile.InfrastutturaRiga();

        var nome = new Label { Text = testo };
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

        b.CustomMinimumSize = riga.GetCombinedMinimumSize();
        b.MouseEntered += ApriSottomenu;
        return b;
    }

    /// <summary>
    /// Una riga del sottomenu: il nome a sinistra e la categoria a destra. La riga intera
    /// è cliccabile e si schiarisce al passaggio del cursore.
    /// </summary>
    private Button MakeVoce(Item item)
    {
        var (riga, b) = MenuStile.InfrastutturaRiga();

        var nome = new Label { Text = item.Name };
        nome.AddThemeColorOverride("font_color", new Color(0.90f, 0.90f, 0.92f));
        nome.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        nome.VerticalAlignment = VerticalAlignment.Center;
        riga.AddChild(nome);

        // La colonna categoria è a larghezza fissa: quando il json porterà le categorie
        // vere, basta cambiare questo testo.
        var categoria = new Label
        {
            Text = "N/A",
            CustomMinimumSize = new Vector2(90, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        categoria.AddThemeColorOverride("font_color", new Color(0.55f, 0.63f, 0.88f));
        riga.AddChild(categoria);

        b.CustomMinimumSize = riga.GetCombinedMinimumSize();

        b.Pressed += () => { Hide(); _onPick?.Invoke(item); };
        return b;
    }

    
    /// <summary>
    /// Apre il sottomenu accanto alla riga «Strumenti», <b>dentro lo schermo</b>: se a
    /// destra non ci sta, si apre a sinistra della radice; se in basso sfora, rientra.
    /// Un sottomenu fuori dallo schermo non si legge né si clicca.
    /// </summary>
    private void ApriSottomenu()
    {
        _subPanel.ResetSize();
        var schermo = GetViewport().GetVisibleRect();
        var riga = _rigaStrumenti.GetGlobalRect();
        float x = _panel.Position.X + _panel.Size.X;
        float y = riga.Position.Y;

        // A destra non c'è posto: si apre a sinistra della radice, come fa Project Zomboid.
        if (x + _subPanel.Size.X > schermo.End.X)
            x = _panel.Position.X - _subPanel.Size.X;
        if (y + _subPanel.Size.Y > schermo.End.Y)
            y = schermo.End.Y - _subPanel.Size.Y;
        _subPanel.Position = new Vector2(Mathf.Max(0, x), Mathf.Max(0, y));
        _subPanel.Show();
    }

    /// <summary>
    /// Al passaggio fuori dal pannello radice e dal sottomenu, il sottomenu si richiude —
    /// ma solo se il cursore non è già sopra l'altro: il passaggio da una colonna
    /// all'altra tocca prima l'uscita di una e poi l'entrata dell'altra, e chiudere in
    /// quel frangente spezzerebbe il gesto.
    ///
    /// <para>La permanenza si guarda sull'<b>intero pannello</b> e non sulla riga: fra
    /// riga e bordo ci sono i margini del pannello, e lì il cursore è fuori dalla riga
    /// ma dentro il menu — chiudere in quei pochi pixel era la scomparsa a intermittenza
    /// andando verso il sottomenu.</para>
    /// </summary>
    private void ForseChiudiSottomenu()
    {
        var mouse = GetGlobalMousePosition();
        if (_panel.GetGlobalRect().HasPoint(mouse)) return;
        if (_subPanel.GetGlobalRect().HasPoint(mouse)) return;
        _subPanel.Hide();
    }

    private void OnBackdrop(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            Hide();
        else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } click)
            OnOutsideRightClick?.Invoke(click.Position);
    }
}
