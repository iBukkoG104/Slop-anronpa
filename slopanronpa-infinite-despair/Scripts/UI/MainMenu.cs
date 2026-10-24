using Godot;

namespace Slopanronpa.UI;

/// <summary>
/// Menu principale. Per ora ha un solo pulsante attivo, "Gioca", che porta alla
/// selezione del pacchetto. Gli altri sono segnaposto disattivati.
/// </summary>
public partial class MainMenu : Control
{
    public const string PackageSelectScene = "res://Scenes/PackageSelect.tscn";

    public override void _Ready()
    {
        AnchorRight = 1;
        AnchorBottom = 1;
        AddChild(UiTheme.Background());

        var center = new CenterContainer { AnchorRight = 1, AnchorBottom = 1 };
        AddChild(center);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        center.AddChild(col);

        var title = UiTheme.MakeLabel("SLOPANRONPA", 44, UiTheme.Text);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(title);

        var sub = UiTheme.MakeLabel("Infinite Despair", 17, UiTheme.Accent);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(sub);

        var tag = UiTheme.MakeLabel("Una simulazione giocata da modelli di intelligenza artificiale", 12, UiTheme.TextDim);
        tag.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(tag);

        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 28) });

        var play = new Button { Text = "Gioca", CustomMinimumSize = new Vector2(260, 48) };
        UiTheme.StyleButton(play, filled: true, fontSize: 16);
        play.Pressed += () => GetTree().ChangeSceneToFile(PackageSelectScene);
        col.AddChild(play);

        col.AddChild(MakePlaceholder("Opzioni"));
        col.AddChild(MakePlaceholder("Crediti"));

        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 18) });

        var quit = new Button { Text = "Esci", CustomMinimumSize = new Vector2(260, 38) };
        UiTheme.StyleButton(quit, filled: false, fontSize: 13);
        quit.Pressed += () => GetTree().Quit();
        col.AddChild(quit);
    }

    /// <summary>Pulsante disattivato: la voce esiste nel menu ma non fa ancora nulla.</summary>
    private static Button MakePlaceholder(string text)
    {
        var b = new Button
        {
            Text = text,
            Disabled = true,
            CustomMinimumSize = new Vector2(260, 40),
            TooltipText = "Non ancora implementato",
        };
        UiTheme.StyleButton(b, filled: false, fontSize: 14);
        return b;
    }
}
