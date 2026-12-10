using Godot;

namespace Fanganronpa.UI;

/// <summary>
/// Lo stile condiviso dei menu contestuali in veste Project Zomboid: pannello nero
/// semi-trasparente, intestazioni su banda chiara, righe piatte che si schiariscono al
/// passaggio. Sta qui perché i menu sono più di uno — stanza e alunno — e la veste deve
/// restare la stessa senza che una copia la faccia derivare dall'altra.
/// </summary>
public static class MenuStile
{
    /// <summary>Il fondo nero semi-trasparente dei pannelli del menu.</summary>
    public static StyleBoxFlat FondoPannello()
    {
        var fondo = new StyleBoxFlat { BgColor = new Color(0.055f, 0.055f, 0.075f, 0.88f) };
        fondo.SetContentMarginAll(4);
        return fondo;
    }

    /// <summary>La banda chiara dietro ai titoli e alle testate di colonna.</summary>
    public static StyleBoxFlat BandaTitolo()
    {
        var banda = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.04f) };
        banda.ContentMarginLeft = 10;
        banda.ContentMarginRight = 8;
        banda.ContentMarginTop = 4;
        banda.ContentMarginBottom = 4;
        return banda;
    }

    /// <summary>La riga di intestazione di un menu.</summary>
    public static Label MakeTitolo(string testo)
    {
        var titolo = new Label { Text = testo };
        titolo.AddThemeStyleboxOverride("normal", BandaTitolo());
        titolo.AddThemeColorOverride("font_color", new Color(0.72f, 0.72f, 0.76f));
        return titolo;
    }

    /// <summary>
    /// Il bottone piatto e il contenitore a riga che tutte le voci condividono. Il Button
    /// da solo non misura i figli: chi aggiunge le label alla riga chiuda la costruzione
    /// leggendone la misura e mettendola in <c>CustomMinimumSize</c> — presa prima è
    /// zero, e il pannello collassa ai soli margini.
    /// </summary>
    public static (HBoxContainer Riga, Button Bottone) InfrastutturaRiga()
    {
        var b = new Button { Flat = true };
        var normale = new StyleBoxEmpty();
        normale.ContentMarginLeft = 10;
        normale.ContentMarginRight = 8;
        normale.ContentMarginTop = 4;
        normale.ContentMarginBottom = 4;
        var hover = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.10f) };
        hover.ContentMarginLeft = 10;
        hover.ContentMarginRight = 8;
        hover.ContentMarginTop = 4;
        hover.ContentMarginBottom = 4;
        b.AddThemeStyleboxOverride("normal", normale);
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", hover);

        var riga = new HBoxContainer();
        riga.AnchorRight = 1;
        riga.AnchorBottom = 1;
        b.AddChild(riga);
        return (riga, b);
    }

    /// <summary>La posizione di un pannello, fermata dentro <paramref name="screen"/>: a destra e in basso rientra, e il pavimento è 0,0.</summary>
    public static Vector2 ClampToScreen(Vector2 pos, Vector2 size, Rect2 screen)
    {
        float x = pos.X + size.X > screen.End.X ? screen.End.X - size.X : pos.X;
        float y = pos.Y + size.Y > screen.End.Y ? screen.End.Y - size.Y : pos.Y;
        return new Vector2(Mathf.Max(0, x), Mathf.Max(0, y));
    }
}
