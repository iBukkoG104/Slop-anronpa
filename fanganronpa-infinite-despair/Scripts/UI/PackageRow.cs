using Godot;
using Fanganronpa.Data;

namespace Fanganronpa.UI;

/// <summary>Una riga nell'elenco dei pacchetti disponibili.</summary>
public partial class PackageRow : Button
{
	private static readonly PackedScene Scene = GD.Load<PackedScene>("res://Scenes/Components/PackageRow.tscn");

	private Label _name = null!;
	private Label _detail = null!;

	public override void _Ready()
	{
		_name = GetNode<Label>("Body/PackName");
		_detail = GetNode<Label>("Body/Detail");
	}

	public static PackageRow Create(CharacterPackage pkg, System.Action onPressed)
	{
		var r = Scene.Instantiate<PackageRow>();
		r._Ready();
		r.Fill(pkg, onPressed);
		return r;
	}

	/// <summary>
	/// Riempie la riga. Un pacchetto con pochi personaggi resta <b>sfogliabile</b>: da
	/// quando il cast si pesca da più pacchetti insieme, "troppo piccolo per giocarci da
	/// solo" non vuol più dire "inutilizzabile". Resta vuoto il caso senza personaggi.
	/// </summary>
	public void Fill(CharacterPackage pkg, System.Action onPressed)
	{
		_name.Text = pkg.Name;
		_detail.Text = $"{pkg.Characters.Count} personaggi"
					 + (pkg.Warnings.Count > 0 ? $"  ·  {pkg.Warnings.Count} avvisi" : "");

		Disabled = pkg.Characters.Count == 0;
		TooltipText = Disabled
			? "Nessun personaggio caricato da questo pacchetto."
			: pkg.IsPlayable
				? pkg.Description
				: $"{pkg.Description}\n\nHa meno di {CharacterPackage.MinCharacters} personaggi: "
				  + "da solo non basta, ma puoi usarlo in un cast misto.";

		if (!Disabled) Pressed += onPressed;
	}
}
