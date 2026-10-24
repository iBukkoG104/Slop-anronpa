using Godot;
using Slopanronpa.Data;

namespace Slopanronpa.UI;

/// <summary>
/// Costruisce i segnalini dei personaggi.
///
/// Il formato dell'asset è 296x296 con un bordo bianco di 20px, cioè il <b>6,8% del lato</b>.
/// Il bordo viene quindi ricalcolato in proporzione a ogni dimensione, invece di essere
/// fissato: così il segnalino resta leggibile da 18px a 64px senza che il bordo mangi il viso.
/// Stesso criterio per il raggio degli angoli (14%) e per le iniziali di ripiego (38%).
/// </summary>
public static class MarkerFactory
{
    /// <summary>Rapporto fra bordo bianco e lato, misurato sugli asset (20/296).</summary>
    public const float BorderRatio = 0.068f;
    public const float RadiusRatio = 0.14f;

    private static ShaderMaterial? _deadMaterial;

    /// <summary>Materiale che desatura e attenua, condiviso da tutti i segnalini dei deceduti.</summary>
    private static ShaderMaterial DeadMaterial
    {
        get
        {
            if (_deadMaterial == null)
            {
                var shader = GD.Load<Shader>("res://Shaders/grayscale.gdshader");
                _deadMaterial = new ShaderMaterial { Shader = shader };
            }
            return _deadMaterial;
        }
    }

    /// <summary>
    /// Un segnalino quadrato: fondo del colore del personaggio, bordo bianco proporzionale,
    /// ritratto dentro. Senza ritratto mostra le iniziali.
    /// </summary>
    public static Control Build(CharacterDefinition def, int size, bool dead = false)
    {
        PackageLoader.EnsureMarker(def);

        int border = Mathf.Max(1, Mathf.RoundToInt(size * BorderRatio));
        int radius = Mathf.Max(2, Mathf.RoundToInt(size * RadiusRatio));

        var frame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(size, size),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TooltipText = Tooltip(def, dead),
            ClipContents = true,
        };

        var box = new StyleBoxFlat { BgColor = Colors.White };
        box.SetCornerRadiusAll(radius);
        box.ContentMarginLeft = box.ContentMarginRight = border;
        box.ContentMarginTop = box.ContentMarginBottom = border;
        frame.AddThemeStyleboxOverride("panel", box);

        // fondo colorato: identifica il personaggio quando il viso è troppo piccolo da leggere
        var inner = new PanelContainer { ClipContents = true };
        var innerBox = new StyleBoxFlat { BgColor = def.Tint };
        innerBox.SetCornerRadiusAll(Mathf.Max(1, radius - border));
        inner.AddThemeStyleboxOverride("panel", innerBox);
        frame.AddChild(inner);

        if (def.Marker != null)
        {
            inner.AddChild(new TextureRect
            {
                Texture = def.Marker,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
            });
        }
        else
        {
            var initials = UiTheme.MakeLabel(
                Initials(def.DisplayName),
                Mathf.Max(7, Mathf.RoundToInt(size * 0.38f)),
                IsLight(def.Tint) ? Color.FromHtml("141018") : Colors.White);
            initials.HorizontalAlignment = HorizontalAlignment.Center;
            initials.VerticalAlignment = VerticalAlignment.Center;
            inner.AddChild(initials);
        }

        if (dead)
            frame.Material = DeadMaterial;

        return frame;
    }

    /// <summary>Segnalino con il nome di battesimo sotto, per la pianta del piano.</summary>
    public static Control BuildWithName(CharacterDefinition def, int size, bool dead, bool showName = true)
    {
        var col = new VBoxContainer { CustomMinimumSize = new Vector2(size + 6, 0) };
        col.AddThemeConstantOverride("separation", 2);
        col.AddChild(Build(def, size, dead));

        if (showName)
        {
            var name = UiTheme.MakeLabel(def.ShortName, 9, dead ? UiTheme.TextFaint : Color.FromHtml("B8B8CC"));
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            name.CustomMinimumSize = new Vector2(size + 6, 0);
            col.AddChild(name);
        }
        return col;
    }

    private static string Tooltip(CharacterDefinition def, bool dead)
    {
        string s = $"{def.DisplayName}\n{def.DisplayUltimate}";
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
