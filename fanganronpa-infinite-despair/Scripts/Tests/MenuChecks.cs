using System.Linq;
using Godot;
using Fanganronpa.Core;
using Fanganronpa.UI;

namespace Fanganronpa.Tests;

/// <summary>
/// Verifica il menu «genera oggetto». Le due cose che possono romperlo non si vedono in
/// codice: un catalogo con id doppi (la madre non saprebbe più a quale martello punta una
/// prova) e un menu che si apre fuori dallo schermo (si apre, ma mezzo tagliato non si
/// clicca — e il difetto esce solo col cursore vicino ai bordi).
/// </summary>
public static class MenuChecks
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
        GD.Print("== Menu delle stanze");

        // Il catalogo: id unici e nomi che si possano leggere — è ciò che il menu mostra.
        Check(ItemCatalog.All.Length > 0, "il catalogo non è vuoto");
        Check(ItemCatalog.All.Select(i => i.Id).Count() == ItemCatalog.All.Select(i => i.Id).Distinct().Count(),
              "gli id del catalogo sono unici");
        Check(ItemCatalog.All.All(i => i.Name.Length > 0 && i.Id.Length > 0),
              "ogni oggetto ha id e nome");

        // Il clamp del menu: il cursore sta ai bordi, il menu deve restare dentro.
        var schermo = new Rect2(0, 0, 1280, 720);
        var dentro = RoomMenu.ClampToScreen(new Vector2(600, 300), new Vector2(120, 90), schermo);
        Check(dentro == new Vector2(600, 300), "il cursore in mezzo non si tocca");

        var destra = RoomMenu.ClampToScreen(new Vector2(1250, 300), new Vector2(120, 90), schermo);
        Check(destra.X == schermo.End.X - 120 && destra.Y == 300, "al bordo destro il menu rientra");

        var angolo = RoomMenu.ClampToScreen(new Vector2(1300, 800), new Vector2(120, 90), schermo);
        Check(angolo == schermo.End - new Vector2(120, 90), "in basso a destra il menu sta dentro");

        var fuori = RoomMenu.ClampToScreen(new Vector2(-50, -50), new Vector2(120, 90), schermo);
        Check(fuori == Vector2.Zero, "cursore fuori dallo schermo: il menu parte dallo 0,0");

        // Un menu più grande dello schermo: non c'è posto dove stia intero, e il pavimento
        // a zero vince — si ancora in alto a sinistra, che è il posto più leggibile.
        var enorme = RoomMenu.ClampToScreen(new Vector2(600, 300), new Vector2(2000, 1000), schermo);
        Check(enorme == Vector2.Zero, "menu più grande dello schermo: si ancora a 0,0");

        GD.Print(_failures == 0 ? "   menu: tutto ok" : $"   menu: {_failures} problemi");
        return _failures;
    }
}
