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

        // Gli id qualificati col pacchetto (<pack>.<id>) sono ciò che oggetti-stanze.json
        // cita e ciò che le camere chiedono: i kit devono trovarsi per id intero.
        Check(ItemCatalog.All.All(i => i.Id.Contains('.')), "gli id sono qualificati col pacchetto");
        Check(ItemCatalog.Find("base.carpenteryKit") != null, "il kit di carpenteria è nel catalogo");
        Check(ItemCatalog.Find("base.sewingKit") != null, "il kit da cucito è nel catalogo");
        Check(ItemCatalog.Find("inventato") == null, "un id che non c'è non trova nulla");

        // Ciò che il loop dei turni consuma dal pacchetto: la descrizione per «esamina»,
        // le armi per la cascata «arma», i contenuti per i kit che si portano interi.
        var kit = ItemCatalog.Find("base.carpenteryKit");
        Check(kit != null && kit.Contains.Contains("base.hammer") && kit.Description.Length > 0,
              "il kit di carpenteria porta contenuti e descrizione");
        Check(ItemCatalog.Find("base.screwdriverPH")?.IsWeapon == true,
              "il giravite è un'arma per il pacchetto");
        Check(ItemCatalog.Find("base.thimble")?.IsWeapon == false,
              "il ditale non è un'arma");

        // I prototipi del catalogo non portano seriale: diventano copie numerate solo
        // quando entrano in un inventario (lo copre OggettiChecks, nel loop).
        Check(ItemCatalog.Find("base.carpenteryKit")!.InstanceName == "Kit di carpenteria",
              "il prototipo del catalogo non porta seriale");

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

        // Il tooltip della pianta va a capo: righe sotto il limite, parole intere al taglio,
        // e gli a-capo che il testo già porta restano com'erano.
        var lungo = RoomCell.Spezza(new string('a', 250), RoomCell.MaxCaratteriTooltip);
        Check(lungo.Split('\n').Length == 3 && lungo.Split('\n').All(r => r.Length <= RoomCell.MaxCaratteriTooltip),
              "un testo lungo si spezza in righe da massimo 110 caratteri");

        var conSpazi = RoomCell.Spezza("uno due tre quattro cinque sei", 10);
        Check(conSpazi.Split('\n').All(r => r.Length <= 10 && r.Trim() == r && r.Length > 0),
              "il taglio preferisce lo spazio e le righe non iniziano né finiscono con esso");

        Check(RoomCell.Spezza("breve", RoomCell.MaxCaratteriTooltip) == "breve",
              "un testo corto non si tocca");
        Check(RoomCell.Spezza("prima\n\nseconda", RoomCell.MaxCaratteriTooltip) == "prima\n\nseconda",
              "gli a-capo esistenti restano");

        GD.Print(_failures == 0 ? "   menu: tutto ok" : $"   menu: {_failures} problemi");
        return _failures;
    }
}
