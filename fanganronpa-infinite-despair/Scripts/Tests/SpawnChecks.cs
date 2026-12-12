using System.Linq;
using Godot;
using Fanganronpa.Core;
using Fanganronpa.Data;

namespace Fanganronpa.Tests;

/// <summary>
/// Gli oggetti che una partita ha già all'avvio: la cucina con i coltelli che
/// oggetti-stanze.json scrive, e un kit per ciascuna camera — carpenteria per i maschi,
/// cucito per femmine, enby e chi non lo dichiara. È ciò che rende la distribuzione
/// «raccogliibile» e non solo descritta: se qui c'è, il giocatore lo trova in stanza.
/// </summary>
public static class SpawnChecks
{
    private static int _failures;

    private static void Check(bool ok, string what)
    {
        if (ok) return;
        GD.Print($"!! FALLITO: {what}");
        _failures++;
    }

    public static int Run(GameSession session)
    {
        _failures = 0;

        // La cucina è la stanza scritta nel file di authoring: cinque coltelli.
        Check(session.ItemsIn("cucina").Items.Count(i => i.Id == "base.kitchenKnife") == 5,
              "la cucina ha i cinque coltelli di oggetti-stanze.json");

        // Ogni camera ha il suo kit, secondo il sesso di chi la possiede.
        foreach (var p in session.Participants)
        {
            string kitId = p.Character.Sex == Sex.Male ? "base.carpenteryKit" : "base.sewingKit";
            Check(session.ItemsIn(MapData.StudentRoomId(p.Character)).Has(kitId),
                  $"la camera di {p.Character.Id} ({p.Character.SexTag}) ha {kitId}");
        }

        GD.Print(_failures == 0 ? "   oggetti di avvio: tutto ok" : $"   oggetti di avvio: {_failures} problemi");
        return _failures;
    }
}
