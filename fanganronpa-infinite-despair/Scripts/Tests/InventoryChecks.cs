using System.Linq;
using Godot;
using Fanganronpa.Core;
using Fanganronpa.Data;

namespace Fanganronpa.Tests;

/// <summary>
/// Verifica l'inventario dei personaggi. È un deposito semplice, ma è il contenitore di
/// tutto ciò che servirà alle prove e alle precondizioni dell'omicidio: un oggetto che
/// sparisce, che si sposta da solo o che si rimuove quando non c'è è un alibi o una prova
/// che non regge.
/// </summary>
public static class InventoryChecks
{
    private static int _failures;

    private static void Check(bool ok, string what)
    {
        if (ok) return;
        GD.Print($"!! FALLITO: {what}");
        _failures++;
    }

    public static int Run()
    {
        _failures = 0;
        GD.Print("== Inventario");

        var martello = new Item { Id = "martello", Name = "Martello" };
        var giravite = new Item { Id = "giravite-croce", Name = "Giravite a croce" };
        var squadra = new Item { Id = "squadra", Name = "Squadra" };

        // Nasce vuoto.
        var inv = new Inventory();
        Check(inv.IsEmpty && inv.Items.Count == 0, "un inventario nuovo è vuoto");
        Check(inv.Describe() == "vuote", "descrizione dell'inventario vuoto");

        // Si aggiunge e si trova.
        inv.Add(martello);
        inv.Add(giravite);
        Check(inv.Has("martello") && inv.Has("giravite-croce"), "gli oggetti aggiunti si trovano");
        Check(!inv.Has("squadra"), "un oggetto mai aggiunto non c'è");

        // L'aggiunta istanzia: il prototipo entra come copia viva, col suo seriale — e la
        // descrizione lo dice, nell'ordine di inserimento.
        var descrizione = inv.Describe();
        Check(descrizione.StartsWith("Martello #") && descrizione.Contains(", Giravite a croce #"),
              "descrizione nell'ordine di inserimento, coi seriali d'istanza");

        // Remove toglie uno solo, e solo se c'è: restituisce la copia viva, non il prototipo.
        var tolto = inv.Remove("martello");
        Check(tolto != null && tolto.Id == "martello" && tolto.Serial != null,
              "Remove restituisce l'istanza tolta");
        Check(!inv.Has("martello") && inv.Has("giravite-croce"), "Remove toglie solo quello richiesto");
        Check(inv.Remove("martello") == null, "Remove su id assente restituisce null");
        Check(inv.Remove("squadra") == null, "Remove su id mai inserito restituisce null");

        // Copie ammesse: due martelli, due remove.
        var inv2 = new Inventory();
        inv2.Add(martello);
        inv2.Add(new Item { Id = "martello", Name = "Martello" });
        Check(inv2.Items.Count(i => i.Id == "martello") == 2, "due copie dello stesso id stanno insieme");
        Check(inv2.Remove("martello") != null && inv2.Has("martello"), "un remove esaurisce solo una copia");
        Check(inv2.Remove("martello") != null && !inv2.Has("martello"), "il secondo remove esaurisce le copie");

        // Il partecipante nasce con l'inventario a zero, e ognuno ha il suo.
        var def = new CharacterDefinition { Id = "a", DisplayName = "A", TrueName = "A", PackageId = "test" };
        var p = new Participant { Character = def, Salute = Salute.Nuova(16, new RandomNumberGenerator()) };
        Check(p.Inventory.IsEmpty, "il partecipante nasce senza nulla in tasca");
        Check(p.Salute.Sangue == Salute.SangueAdulto, "e con tutto il sangue di un adulto");
        p.Inventory.Add(martello);
        var altro = new Participant { Character = new CharacterDefinition { Id = "b", DisplayName = "B", TrueName = "B", PackageId = "test" }, Salute = Salute.Nuova(16, new RandomNumberGenerator()) };
        Check(altro.Inventory.IsEmpty, "l'inventario è per personaggio: due tasche non si parlano");

        GD.Print(_failures == 0 ? "   inventario: tutto ok" : $"   inventario: {_failures} problemi");
        return _failures;
    }
}
