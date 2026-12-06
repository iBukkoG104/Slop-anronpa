using Godot;

namespace Fanganronpa.UI;

/// <summary>
/// Menu principale. Layout, testi e stile vivono in <c>Scenes/MainMenu.tscn</c>:
/// qui restano solo i collegamenti dei pulsanti.
/// </summary>
public partial class MainMenu : Control
{
	public const string PackageSelectScene = "res://Scenes/PackageSelect.tscn";
	public const string OptionsScene = "res://Scenes/Options.tscn";

	public override void _Ready()
	{
		GetNode<Button>("Center/Column/PlayButton").Pressed +=
			() => GetTree().ChangeSceneToFile(PackageSelectScene);

		GetNode<Button>("Center/Column/OptionsButton").Pressed +=
			() => GetTree().ChangeSceneToFile(OptionsScene);

		GetNode<Button>("Center/Column/QuitButton").Pressed +=
			() => GetTree().Quit();
	}
}
