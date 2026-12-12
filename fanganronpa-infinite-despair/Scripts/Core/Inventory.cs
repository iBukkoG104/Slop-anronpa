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

    /// <summary>Se è un contenitore, gli id completi di ciò che contiene <b>alla nascita</b>:
    /// è il manifest del pacchetto, da cui <see cref="ItemCatalog.NuovaIstanza"/> riempie
    /// <see cref="Contents"/>. Dopo, ciò che c'è dentro davvero si vede solo da lì.</summary>
    public IReadOnlyList<string> Contains { get; init; } = Array.Empty<string>();

    /// <summary>Seriale d'istanza, assegnato quando l'oggetto entra nel mondo: una numerazione
    /// <b>per tipo</b> che non si riutilizza mai, così due martelli restano distinguibili anche
    /// dopo che il primo è sparito. Null sui prototipi del catalogo e sugli oggetti fatti a mano.</summary>
    public int? Serial { get; init; }

    /// <summary>Il contenuto <b>vero</b> del contenitore, per le istanze nel mondo: qui dentro
    /// entrano e escono gli oggetti quando si ripongono e si estraggono. Null sui prototipi —
    /// allora come elenco vale <see cref="Contains"/>.</summary>
    public Inventory? Contents { get; set; }

    /// <summary>Il nome per il modello e la cronaca: le copie dello stesso tipo si distinguono
    /// col seriale («Ago da cucito #02»), come chiesto dall'autrice.</summary>
    public string InstanceName => Serial is int s ? $"{Name} #{s:00}" : Name;

    /// <summary>La chiave che punta UNA copia precisa: ciò che le cascate tornano alla madre.
    /// Un id senza seriale resta generico: punta «un martello qualsiasi».</summary>
    public string InstanceKey => Serial is int s ? $"{Id}#{s}" : Id;

    public override string ToString() => Name;
}

/// <summary>
/// Cosa porta addosso un personaggio, o cosa giace in una stanza (le due cose usano la
/// stessa classe: sono entrambe pile di oggetti). È <b>per possessore</b>, come la memoria:
/// due studenti nella stessa stanza non condividono nulla, e ciò che uno raccoglie esiste
/// solo nel suo inventario finché non lo ripone in un contenitore o lo lascia cadere./// </summary>
public sealed class Inventory
{
    private readonly List<Item> _items = new();

    /// <summary>Gli oggetti, dal più vecchio. Non è modificabile da fuori: si passa da <see cref="Add"/> e <see cref="Remove"/>.</summary>
    public IReadOnlyList<Item> Items => _items;

    public bool IsEmpty => _items.Count == 0;

    /// <summary>
    /// Aggiunge un oggetto. Copie dello stesso id sono ammesse: due martelli sono due martelli,
    /// e ognuno entra col suo seriale d'istanza — un prototipo del catalogo (o un oggetto fatto
    /// a mano, come nei test) diventa qui una copia viva che nessun altro inventario condivide.
    /// Un'istanza già seriale si sposta tale e quale: è così che un oggetto cambia posto senza
    /// cambiare identità.
    /// </summary>
    public void Add(Item item) =>
        _items.Add(item.Serial is int ? item : ItemCatalog.NuovaIstanza(item));

    /// <summary>Vero se porta un oggetto con quell'id (qualsiasi copia).</summary>
    public bool Has(string itemId) => _items.Any(i => i.Id == itemId);

    /// <summary>L'istanza con quella chiave («base.hammer#2»), o null.</summary>
    public Item? ByKey(string instanceKey) => _items.FirstOrDefault(i => i.InstanceKey == instanceKey);

    /// <summary>
    /// Toglie <b>una</b> copia precisa, per chiave d'istanza — quella scelta dalla cascata
    /// «oggetto» — e la restituisce. <c>null</c> se non c'è più.
    /// </summary>
    public Item? RemoveInstance(string instanceKey)
    {
        var item = _items.FirstOrDefault(i => i.InstanceKey == instanceKey);
        if (item != null) _items.Remove(item);
        return item;
    }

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

    /// <summary>L'inventario in una riga, per prompt e cronaca: nomi d'istanza, e per i
    /// contenitori anche cosa sta dentro. Vuoto: «vuote».</summary>
    public string Describe() => _items.Count == 0 ? "vuote" : Descrivi(_items);

    /// <summary>La lista in una riga: «Kit di carpenteria #01 (dentro: Martello #01, …)».
    /// È così che il modello sa cosa contiene un contenitore senza esaminarlo.</summary>
    public static string Descrivi(IEnumerable<Item> items) =>
        string.Join(", ", items.Select(i =>
            i.Contents is { IsEmpty: false } c
                ? $"{i.InstanceName} (dentro: {Descrivi(c.Items)})"
                : i.InstanceName));
}
