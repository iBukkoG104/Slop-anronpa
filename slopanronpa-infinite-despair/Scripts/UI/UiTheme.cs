using Godot;

namespace Slopanronpa.UI;

/// <summary>
/// Palette e costruttori di stile condivisi fra le schermate.
/// Tutta la UI è costruita da codice, non da file .tscn: le scene contengono
/// solo il nodo radice con lo script attaccato.
/// </summary>
public static class UiTheme
{
    public static readonly Color Bg        = Color.FromHtml("0C0C11");
    public static readonly Color Surface   = Color.FromHtml("12121A");
    public static readonly Color Surface2  = Color.FromHtml("1B1B27");
    public static readonly Color SurfaceSel= Color.FromHtml("241626");
    public static readonly Color Border    = Color.FromHtml("2A2A38");
    public static readonly Color BorderSoft= Color.FromHtml("33334A");
    public static readonly Color Text      = Color.FromHtml("EDEDF2");
    public static readonly Color TextDim   = Color.FromHtml("9C9CB2");
    public static readonly Color TextFaint = Color.FromHtml("6E6E85");
    public static readonly Color Accent    = Color.FromHtml("FF4D8D");
    public static readonly Color Amber     = Color.FromHtml("FFA23A");
    public static readonly Color AmberBg   = Color.FromHtml("2A1C0A");
    public static readonly Color AmberEdge = Color.FromHtml("7A4D12");
    public static readonly Color PinkBg    = Color.FromHtml("2A0A1B");
    public static readonly Color PinkEdge  = Color.FromHtml("7A1240");
    public static readonly Color BodyBg    = Color.FromHtml("241317");
    public static readonly Color BodyEdge  = Color.FromHtml("6B2230");

    /// <summary>Pannello con fondo, bordo e angoli arrotondati.</summary>
    public static StyleBoxFlat Panel(Color bg, Color border, int radius = 10, int borderWidth = 1)
    {
        var s = new StyleBoxFlat { BgColor = bg };
        s.SetCornerRadiusAll(radius);
        s.SetBorderWidthAll(borderWidth);
        s.BorderColor = border;
        return s;
    }

    /// <summary>Pannello con spaziatura interna uniforme.</summary>
    public static StyleBoxFlat Padded(Color bg, Color border, int radius, int pad, int borderWidth = 1)
    {
        var s = Panel(bg, border, radius, borderWidth);
        s.ContentMarginLeft = s.ContentMarginRight = pad;
        s.ContentMarginTop = s.ContentMarginBottom = pad;
        return s;
    }

    /// <summary>Etichetta con dimensione e colore espliciti.</summary>
    public static Label MakeLabel(string text, int size, Color color, bool bold = false)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color);
        if (bold) l.AddThemeConstantOverride("outline_size", 0);
        return l;
    }

    /// <summary>Applica a un Button lo stile pieno/vuoto usato nei menu.</summary>
    public static void StyleButton(Button b, bool filled, int fontSize = 14, int pad = 12)
    {
        Color bg = filled ? Accent : Surface2;
        Color fg = filled ? Color.FromHtml("15070D") : Text;

        var normal = Padded(bg, filled ? Accent : BorderSoft, 8, pad);
        var hover  = Padded(filled ? Accent.Lightened(0.12f) : SurfaceSel, Accent, 8, pad);
        var press  = Padded(filled ? Accent.Darkened(0.12f) : SurfaceSel, Accent, 8, pad);
        var disab  = Padded(Surface, Border, 8, pad);

        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", press);
        b.AddThemeStyleboxOverride("focus", hover);
        b.AddThemeStyleboxOverride("disabled", disab);
        b.AddThemeColorOverride("font_color", fg);
        b.AddThemeColorOverride("font_hover_color", fg);
        b.AddThemeColorOverride("font_pressed_color", fg);
        b.AddThemeColorOverride("font_disabled_color", TextFaint);
        b.AddThemeFontSizeOverride("font_size", fontSize);
    }

    /// <summary>Riempie lo schermo con il colore di fondo.</summary>
    public static ColorRect Background() => new()
    {
        Color = Bg,
        AnchorRight = 1,
        AnchorBottom = 1,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };
}
