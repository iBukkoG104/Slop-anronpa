namespace Fanganronpa.Core;

/// <summary>
/// Gli oggetti che la madre conosce, in un unico elenco. È il catalogo dal quale si
/// generano gli oggetti nelle stanze e, più avanti, la lista su cui l'autrice sta
/// raccogliendo: quando arriverà, qui si aggiungono righe — nient'altro da toccare.
///
/// <para>Perché un catalogo fisso e non generazione casuale: l'id è la chiave con cui la
/// madre verificherà precondizioni e prove; un oggetto inventato a runtime non ha
/// precondizioni verificabili, e due partite non sarebbero paragonabili.</para>
/// </summary>
public static class ItemCatalog
{
    /// <summary>Il kit di carpenteria, come richiesto dall'autrice, per ora l'unico oggetto esistente.</summary>
    public static readonly Item[] All =
    {
        new() { Id = "martello",       Name = "Martello" },
        new() { Id = "giravite-croce", Name = "Giravite a croce" },
        new() { Id = "giravite-taglio", Name = "Giravite a taglio" },
        new() { Id = "squadra",        Name = "Squadra" },
        new() { Id = "livella",        Name = "Livella" },
    };
}
