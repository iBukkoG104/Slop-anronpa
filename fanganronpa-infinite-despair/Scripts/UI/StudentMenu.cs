using System;
using System.Collections.Generic;
using Godot;
using Fanganronpa.Core;

namespace Fanganronpa.UI;

/// <summary>
/// Il menu degli strumenti di un alunno, in veste Project Zomboid come il menu di
/// stanza: tasto destro sul segnalino di uno studente nella pianta, e il menu compare
/// sul cursore con «Ispeziona inventario», che apre accanto la griglia degli oggetti
/// che porta addosso.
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
    private Texture2D? _icona;

    /// <summary>Tasto destro mentre il menu è aperto, da qualche parte della schermata:
    /// chi lo possiede cerca l'alunno sotto il cursore e lo riapre lì, come fa il menu
    /// di stanza con le stanze.</summary>
    public Action<Vector2>? OnOutsideRightClick;

    /// <summary>Crea il menu. La finestra d'inventario si riempie all'apertura, con
    /// l'alunno di turno.</summary>
    public static StudentMenu Create()
    {
        return new StudentMenu { Name = "StudentMenu" };
    }

    /// <summary>Il menu sul cursore, <b>dentro lo schermo</b>. Una nuova apertura su un
    /// altro alunno riparte da qui: la finestra d'inventario, se aperta, si chiude.</summary>
    public void Open(Participant alunno, Vector2 cursor, Rect2 screen)
    {
        _alunno = alunno;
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

        radice.AddChild(MenuStile.MakeTitolo("Strumenti alunno"));
        radice.AddChild(MakeVoceIspezione());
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
    }

    /// <summary>La voce «Ispeziona inventario»: apre la griglia accanto al menu.</summary>
    private Button MakeVoceIspezione()
    {
        var (riga, b) = MenuStile.InfrastutturaRiga();

        var nome = new Label { Text = "Ispeziona inventario" };
        nome.AddThemeColorOverride("font_color", new Color(0.90f, 0.90f, 0.92f));
        nome.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        nome.VerticalAlignment = VerticalAlignment.Center;
        riga.AddChild(nome);

        b.Name = "Ispeziona";
        b.CustomMinimumSize = riga.GetCombinedMinimumSize();
        b.Pressed += ApriInventario;
        return b;
    }

    /// <summary>
    /// La griglia dell'inventario dell'alunno, accanto al menu e <b>dentro lo schermo</b>:
    /// se a destra non ci sta, si apre a sinistra; se in basso sfora, rientra.
    /// </summary>
    private void ApriInventario()
    {
        _titoloFinestra.Text = $"Inventario di {_alunno.Character.DisplayName}";

        foreach (Node c in _griglia.GetChildren()) c.QueueFree();
        var oggetti = _alunno.Inventory.Items;
        if (oggetti.Count == 0)
            _griglia.AddChild(new Label { Text = "Inventario vuoto" });
        else
            foreach (var item in oggetti)
                _griglia.AddChild(MakeCella(item));

        _finestra.ResetSize();
        var schermo = GetViewport().GetVisibleRect();
        float x = _panel.Position.X + _panel.Size.X;
        float y = _panel.Position.Y;
        if (x + _finestra.Size.X > schermo.End.X)
            x = _panel.Position.X - _finestra.Size.X;
        if (y + _finestra.Size.Y > schermo.End.Y)
            y = schermo.End.Y - _finestra.Size.Y;
        _finestra.Position = new Vector2(Mathf.Max(0, x), Mathf.Max(0, y));
        _finestra.Show();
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
            Text = item.Name,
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
