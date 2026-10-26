using System.Collections.Generic;

namespace Fanganronpa.Data;

/// <summary>
/// Un pacchetto personaggi: una cartella sotto <c>Assets/Characters/</c>
/// che contiene <c>metadata.json</c>, <c>character-code/</c> e <c>character-image/</c>.
/// </summary>
public sealed class CharacterPackage
{
    /// <summary>Nome della cartella (es. "dr-thh"). Identifica il pacchetto.</summary>
    public string Id { get; init; } = "";

    /// <summary>Nome leggibile, dal campo "name" di metadata.json.</summary>
    public string Name { get; init; } = "";

    public string Description { get; init; } = "";

    /// <summary>Valore del campo "characters" in metadata.json.</summary>
    public int DeclaredCount { get; init; }

    /// <summary>Percorso res:// della cartella del pacchetto.</summary>
    public string DirectoryPath { get; init; } = "";

    public List<CharacterDefinition> Characters { get; } = new();

    /// <summary>Problemi incontrati nel caricamento: voci saltate, file mancanti, JSON invalido.</summary>
    public List<string> Warnings { get; } = new();

    /// <summary>Vero quando "characters" non corrisponde al numero di voci caricate.</summary>
    public bool CountMismatch => DeclaredCount != Characters.Count;

    /// <summary>Un pacchetto è giocabile se ha abbastanza personaggi per una partita.</summary>
    public bool IsPlayable => Characters.Count >= MinCharacters;

    public const int MinCharacters = 4;

    public override string ToString() => $"{Name} ({Characters.Count})";
}
