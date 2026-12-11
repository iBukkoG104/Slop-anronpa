using Godot;

namespace Fanganronpa.Data;

/// <summary>
/// Sesso del personaggio, dalla chiave <c>"sex"</c> del file di personaggio:
/// <c>"M"</c>, <c>"F"</c> o <c>"NB"</c>. Serve soprattutto ai pronomi usati
/// nei prompt verso i modelli cloud.
/// </summary>
public enum Sex
{
    /// <summary>Chiave assente o valore non riconosciuto. Trattato come neutro.</summary>
    Unspecified,
    Male,
    Female,
    NonBinary,
}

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

    /// <summary>Dalla chiave "sex": M, F o NB.</summary>
    public Sex Sex { get; init; } = Sex.Unspecified;

    /// <summary>
    /// L'età della persona, dalla chiave <c>"age"</c> del file di personaggio. Assente
    /// vuol dire adulto (16): la regola dei 3 litri di sangue scatta solo fino a 14.
    /// </summary>
    public int Eta { get; init; } = 16;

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

    /// <summary>Pronome soggetto in inglese, per i prompt. Il neutro è il ripiego.</summary>
    public string Subject => Sex switch
    {
        Sex.Male => "he",
        Sex.Female => "she",
        _ => "they",
    };

    /// <summary>Pronome complemento in inglese.</summary>
    public string Object => Sex switch
    {
        Sex.Male => "him",
        Sex.Female => "her",
        _ => "them",
    };

    /// <summary>Possessivo in inglese.</summary>
    public string Possessive => Sex switch
    {
        Sex.Male => "his",
        Sex.Female => "her",
        _ => "their",
    };

    /// <summary>Sigla breve per la UI: M, F, NB, oppure "?" se non dichiarato.</summary>
    public string SexTag => Sex switch
    {
        Sex.Male => "M",
        Sex.Female => "F",
        Sex.NonBinary => "NB",
        _ => "?",
    };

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

    /// <summary>Cognome, per colorare i nomi citati nei pensieri. Vuoto se il nome è di una parola sola.</summary>
    public string Surname
    {
        get
        {
            int i = DisplayName.LastIndexOf(' ');
            return i < 0 ? "" : DisplayName[(i + 1)..];
        }
    }

    public override string ToString() =>
        IsDisguised ? $"{DisplayName} (in realtà {TrueName})" : DisplayName;
}
