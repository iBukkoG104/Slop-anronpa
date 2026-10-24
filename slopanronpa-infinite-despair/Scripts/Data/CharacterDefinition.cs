using Godot;

namespace Slopanronpa.Data;

/// <summary>
/// Un personaggio, come descritto dal suo file in <c>character-code/</c>.
/// Gli array <c>name</c> e <c>ultimate</c> hanno due slot: [usato, vero/segreto].
/// Lo slot 1 vuoto significa "nessun segreto".
/// </summary>
public sealed class CharacterDefinition
{
    /// <summary>Id della voce in metadata.json (es. "mukuro-disguise").</summary>
    public string Id { get; init; } = "";

    /// <summary>Nome con cui il personaggio si presenta agli altri.</summary>
    public string DisplayName { get; init; } = "";

    /// <summary>Nome reale. Uguale a DisplayName quando non c'è travestimento.</summary>
    public string TrueName { get; init; } = "";

    /// <summary>Ultimate dichiarato pubblicamente.</summary>
    public string DisplayUltimate { get; init; } = "";

    /// <summary>Ultimate segreto (Despair/Hope). Stringa vuota se assente.</summary>
    public string SecretUltimate { get; init; } = "";

    public string Description { get; init; } = "";
    public string Backstory { get; init; } = "";
    public string Behaviour { get; init; } = "";

    /// <summary>Percorso res:// del segnalino 296x296.</summary>
    public string ImagePath { get; init; } = "";

    /// <summary>Id del pacchetto di provenienza.</summary>
    public string PackageId { get; init; } = "";

    /// <summary>Colore di fondo del segnalino, ricavato dal PNG. Identifica il personaggio a colpo d'occhio.</summary>
    public Color Tint { get; set; } = new Color(0.5f, 0.5f, 0.55f);

    /// <summary>Texture del segnalino, caricata pigramente da <see cref="PackageLoader"/>.</summary>
    public Texture2D? Marker { get; set; }

    /// <summary>Vero quando il personaggio si presenta sotto falso nome.</summary>
    public bool IsDisguised => TrueName != DisplayName;

    /// <summary>Primo nome, per le etichette compatte sulla mappa.</summary>
    public string ShortName
    {
        get
        {
            int i = DisplayName.IndexOf(' ');
            return i < 0 ? DisplayName : DisplayName[..i];
        }
    }

    public override string ToString() =>
        IsDisguised ? $"{DisplayName} (in realtà {TrueName})" : DisplayName;
}
