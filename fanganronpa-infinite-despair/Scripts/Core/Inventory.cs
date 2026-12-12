using System;
using System.Collections.Generic;
using System.Linq;

namespace Fanganronpa.Core;

/// <summary>
/// Un oggetto fisso, con un'id stabile e un nome leggibile. L'id è quello che la madre
/// usa per le precondizioni e per le prove; il nome è quello che finisce nei prompt e
/// nella cronaca. Non porta proprietà: quando servono (è un'arma? è una prova?) li decide
/// chi ha l'oggetto in mano, partendo da <see cref="Affordance"/> o dal registro delle prove.
/// </summary>
public sealed record Item
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>La categoria dal pacchetto json (es. «Strumenti»). Vuota se il file non la dichiara.</summary>
    public string Category { get; init; } = "";

    /// <summary>Cosa dice il pacchetto dell'oggetto. Entra nei ricordi di chi lo esamina.</summary>
    public string Description { get; init; } = "";

    /// <summary>Il pacchetto lo dichiara utilizzabile come arma: entra nella cascata «arma» e
    /// nella precondizione dura dell'omicidio. Danno e sanguinamento restano nel file, in
    /// attesa di chi li consuma.</summary>
    public bool IsWeapon { get; init; }

    /// <summary>Se è un contenitore, gli id completi di ciò che contiene. Il contenitore si
    /// porta intero: ciò che contiene sta «presente» dove sta lui, senza diventare oggetti a sé.</summary>
    public IReadOnlyList<string> Contains { get; init; } = Array.Empty<string>();

    public override string ToString() => Name;
}

/// <summary>
/// Cosa porta addosso un personaggio. È <b>per personaggio</b>, come la memoria: due
/// studenti nella stessa stanza non condividono nulla, e ciò che uno raccoglie esiste
/// solo nel suo inventario finché non lo posa o lo lascia cadere.
///
/// <para>Per ora è solo un deposito. La raccolta dalle stanze e il posare arriveranno
/// quando gli oggetti saranno distribuiti nella mappa; l'inventario esiste prima, perché
/// chi raccoglie deve avere dove metterlo.</para>
/// </summary>
public sealed class Inventory
{
    private readonly List<Item> _items = new();

    /// <summary>Gli oggetti, dal più vecchio. Non è modificabile da fuori: si passa da <see cref="Add"/> e <see cref="Remove"/>.</summary>
    public IReadOnlyList<Item> Items => _items;

    public bool IsEmpty => _items.Count == 0;

    /// <summary>Aggiunge un oggetto. Copie dello stesso id sono ammesse: due martelli sono due martelli.</summary>
    public void Add(Item item) => _items.Add(item);

    /// <summary>Vero se porta un oggetto con quell'id.</summary>
    public bool Has(string itemId) => _items.Any(i => i.Id == itemId);

    /// <summary>
    /// Toglie <b>uno</b> oggetto con quell'id — il più vecchio — e lo restituisce.
    /// <c>null</c> se non lo porta: chi chiama non deve prima controllare con <see cref="Has"/>.
    /// </summary>
    public Item? Remove(string itemId)
    {
        var item = _items.FirstOrDefault(i => i.Id == itemId);
        if (item != null) _items.Remove(item);
        return item;
    }

    /// <summary>L'inventario in una riga, per prompt e cronaca. Vuoto: «vuote».</summary>
    public string Describe() => _items.Count == 0 ? "vuote" : string.Join(", ", _items.Select(i => i.Name));
}
