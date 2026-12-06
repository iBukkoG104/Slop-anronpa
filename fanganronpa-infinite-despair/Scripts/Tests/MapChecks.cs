using System.Collections.Generic;
using System.Linq;
using Godot;
using Fanganronpa.Core;
using Fanganronpa.Data;

namespace Fanganronpa.Tests;

/// <summary>
/// Verifica la planimetria e il grafo di adiacenze: che non ci siano stanze orfane o
/// irraggiungibili, che i collegamenti siano reciproci, e che le due cose che la
/// simulazione dà per scontate reggano — si può arrivare all'ascensore da ovunque
/// (convergenza) e esiste un'arma raggiungibile dal primo capitolo (altrimenti non c'è
/// partita).
/// </summary>
public static class MapChecks
{
    private static int _failures;

    /// <summary>
    /// La stanza, o un fallimento che dice il suo nome. Serve perché una stanza spostata o
    /// rinominata dia un messaggio leggibile invece di una NullReferenceException.
    /// </summary>
    private static Room Need(Floor floor, string roomId)
    {
        var r = floor.Find(roomId);
        if (r != null) return r;

        Check(false, $"{floor.Id}: la stanza «{roomId}» non esiste più");
        return new Room { Id = roomId, Name = roomId };
    }

    private static void Check(bool ok, string what)
    {
        if (ok) return;
        GD.Print($"!! FALLITO: {what}");
        _failures++;
    }

    private static CharacterDefinition Dummy(string id, Sex sex) => new()
    {
        Id = id, DisplayName = $"Tizio {id}", TrueName = $"Tizio {id}", Sex = sex, PackageId = "test",
    };

    private static List<CharacterDefinition> Students(int n)
    {
        var list = new List<CharacterDefinition>();
        for (int i = 0; i < n; i++)
            list.Add(Dummy($"s{i}", i % 3 == 0 ? Sex.Female : i % 3 == 1 ? Sex.Male : Sex.NonBinary));
        return list;
    }

    public static int Run()
    {
        _failures = 0;
        GD.Print("== Planimetria");

        var floors = MapData.BuildFloors(Students(16));

        CheckIntegrity(floors);
        CheckGeometry(floors);
        CheckSymmetry(floors);
        CheckConnectivity(floors);
        CheckChapterUnlocks();
        CheckConvergenceReachable();
        CheckAccessibility();
        CheckWeaponsFromStart();
        CheckStudentRooms();
        CheckEveryoneStartsHome();
        CheckElevatorNeedsSummons();

        GD.Print(_failures == 0 ? "   planimetria: tutto ok" : $"   planimetria: {_failures} problemi");
        return _failures;
    }


    // ---------------------------------------------------------------- geometria

    /// <summary>
    /// La pianta deve reggere come disegno, non solo come grafo.
    ///
    /// <para>È il controllo che mancava quando la mappa "sembrava a soqquadro": le adiacenze
    /// erano giuste, ma niente verificava che due stanze collegate si <b>toccassero</b>, e
    /// una porta fra stanze che non confinano non esiste. Qui si verifica che nessuna stanza
    /// si accavalli a un'altra, che tutte stiano dentro la griglia del piano, e che ogni
    /// passaggio sullo stesso piano corrisponda a un muro in comune.</para>
    /// </summary>
    private static void CheckGeometry(List<Floor> floors)
    {
        foreach (var floor in floors)
        {
            // --- niente sovrapposizioni ---
            for (int i = 0; i < floor.Rooms.Count; i++)
            for (int j = i + 1; j < floor.Rooms.Count; j++)
            {
                var a = floor.Rooms[i];
                var b = floor.Rooms[j];
                Check(!a.Overlaps(b),
                    $"{floor.Id}: «{a.Name}» e «{b.Name}» si accavallano "
                  + $"({a.X},{a.Y},{a.W}×{a.H}) vs ({b.X},{b.Y},{b.W}×{b.H})");
            }

            // --- tutto dentro la griglia ---
            foreach (var r in floor.Rooms)
            {
                Check(r.W > 0 && r.H > 0, $"{floor.Id}/{r.Id}: dimensione nulla o negativa");
                Check(r.X >= 0 && r.Y >= 0 && r.X + r.W <= floor.GridWidth
                                           && r.Y + r.H <= floor.GridHeight,
                    $"{floor.Id}/{r.Id}: esce dalla griglia {floor.GridWidth}×{floor.GridHeight} "
                  + $"(sta a {r.X},{r.Y} ed è {r.W}×{r.H})");
            }

            // --- ogni passaggio sullo stesso piano è un muro in comune ---
            // I collegamenti fra piani (scale, ascensore) non hanno una geometria condivisa
            // e restano fuori: qui si controlla solo quello che sta sulla stessa pianta.
            foreach (var r in floor.Rooms)
            {
                foreach (var (fid, rid) in MapData.Reachable(floors, floor.Id, r.Id, ignoreLocks: true))
                {
                    if (fid != floor.Id) continue;

                    var vicina = floor.Find(rid);
                    if (vicina == null) continue;

                    Check(r.Touches(vicina),
                        $"{floor.Id}: si passa da «{r.Name}» a «{vicina.Name}» ma le due stanze "
                      + "non condividono un muro");
                }
            }
        }
    }

    // ------------------------------------------------- l'ascensore e la convocazione

    /// <summary>
    /// L'aula del processo si raggiunge solo quando Monokuma convoca tutti: prima della
    /// convocazione l'ascensore è chiuso, e nessun percorso porta al sottosuolo.
    /// </summary>
    private static void CheckElevatorNeedsSummons()
    {
        var floors = MapData.BuildFloors(Students(16));

        bool RaggiungeIlProcesso()
        {
            // Visita in ampiezza da una camera qualsiasi, con le serrature in vigore.
            var partenza = (MapData.StartFloor, MapData.StudentRoomId(Students(16)[0]));
            var visti = new HashSet<(string, string)> { partenza };
            var coda = new Queue<(string, string)>();
            coda.Enqueue(partenza);

            while (coda.Count > 0)
            {
                var (f, r) = coda.Dequeue();
                if (f == MapData.TrialFloor && r == MapData.TrialRoom) return true;

                foreach (var passo in MapData.Reachable(floors, f, r))
                    if (visti.Add(passo))
                        coda.Enqueue(passo);
            }

            return false;
        }

        Check(!RaggiungeIlProcesso(),
            "prima della convocazione l'aula del processo non deve essere raggiungibile");

        MapData.SummonToTrial(floors);

        Check(RaggiungeIlProcesso(),
            "dopo la convocazione l'aula del processo deve essere raggiungibile");
    }

    // ---------------------------------------------------------------- integrità

    private static void CheckIntegrity(List<Floor> floors)
    {
        var allIds = new HashSet<string>();

        foreach (var f in floors)
        {
            Check(f.CorridorId.Length > 0, $"[{f.Id}] deve dichiarare un corridoio");
            Check(f.Find(f.CorridorId) != null, $"[{f.Id}] il corridoio \"{f.CorridorId}\" deve esistere");

            var corridors = f.Rooms.Where(r => r.IsCorridor).ToList();
            Check(corridors.Count == 1, $"[{f.Id}] deve avere esattamente un corridoio (trovati {corridors.Count})");

            var ids = f.Rooms.Select(r => r.Id).ToList();
            Check(ids.Count == ids.Distinct().Count(), $"[{f.Id}] id di stanza duplicati");

            foreach (var r in f.Rooms)
            {
                if (!allIds.Add($"{f.Id}/{r.Id}"))
                    Check(false, $"[{f.Id}/{r.Id}] chiave globale duplicata");

                Check(r.Name.Length > 0, $"[{f.Id}/{r.Id}] senza nome");

                if (r.ParentId.Length > 0)
                    Check(f.Find(r.ParentId) != null,
                        $"[{f.Id}/{r.Id}] la stanza madre \"{r.ParentId}\" non esiste su questo piano");

                if (r.StairsTo.Length > 0)
                    Check(floors.Any(x => x.Id == r.StairsTo),
                        $"[{f.Id}/{r.Id}] le scale puntano al piano inesistente \"{r.StairsTo}\"");

                foreach (string link in r.AlsoConnects)
                {
                    var parts = link.Split('/');
                    bool valido = parts.Length == 2
                               && floors.FirstOrDefault(x => x.Id == parts[0])?.Find(parts[1]) != null;
                    Check(valido, $"[{f.Id}/{r.Id}] collegamento extra non valido: \"{link}\"");
                }

                // Una stanza annidata dentro sé stessa, o due che si annidano a vicenda,
                // renderebbero il grafo un vicolo cieco.
                Check(r.ParentId != r.Id, $"[{f.Id}/{r.Id}] è madre di sé stessa");
            }
        }

        // Le scale devono esistere in entrambi i versi fra piani adiacenti della stessa torre.
        foreach (var f in floors.Where(x => x.Tower != Tower.Basement))
        {
            foreach (var scala in f.Rooms.Where(r => r.StairsTo.Length > 0))
            {
                var dest = floors.First(x => x.Id == scala.StairsTo);
                bool ritorno = dest.Rooms.Any(r => r.StairsTo == f.Id);
                Check(ritorno, $"[{f.Id}] le scale verso \"{dest.Id}\" non hanno le scale di ritorno");
            }
        }
    }

    // ---------------------------------------------------------------- reciprocità

    private static void CheckSymmetry(List<Floor> floors)
    {
        MapData.ApplyChapterUnlocks(floors, 5);

        int coppie = 0;
        foreach (var f in floors)
        foreach (var r in f.Rooms)
        {
            foreach (var (fId, rId) in MapData.Reachable(floors, f.Id, r.Id, ignoreLocks: true))
            {
                coppie++;
                var indietro = MapData.Reachable(floors, fId, rId, ignoreLocks: true);
                if (!indietro.Contains((f.Id, r.Id)))
                {
                    Check(false, $"collegamento a senso unico: {f.Id}/{r.Id} → {fId}/{rId} "
                               + "ma non il contrario");
                    return;
                }
            }
        }

        GD.Print($"   {coppie} collegamenti, tutti reciproci");
    }

    // ---------------------------------------------------------------- raggiungibilità

    /// <summary>Visita in ampiezza dell'edificio a partire da una stanza.</summary>
    private static HashSet<(string, string)> Visit(
        List<Floor> floors, string floorId, string roomId, bool ignoreLocks)
    {
        var visti = new HashSet<(string, string)> { (floorId, roomId) };
        var coda = new Queue<(string, string)>();
        coda.Enqueue((floorId, roomId));

        while (coda.Count > 0)
        {
            var (fId, rId) = coda.Dequeue();
            foreach (var next in MapData.Reachable(floors, fId, rId, ignoreLocks))
                if (visti.Add(next))
                    coda.Enqueue(next);
        }

        return visti;
    }

    private static void CheckConnectivity(List<Floor> floors)
    {
        MapData.ApplyChapterUnlocks(floors, 5);

        var visti = Visit(floors, MapData.StartFloor, "corrdorm1", ignoreLocks: true);

        // Ogni stanza dell'edificio deve essere raggiungibile da dove inizia la partita.
        var orfane = new List<string>();
        foreach (var f in floors)
        foreach (var r in f.Rooms)
            if (!visti.Contains((f.Id, r.Id)))
                orfane.Add($"{f.Id}/{r.Id}");

        Check(orfane.Count == 0,
            $"stanze irraggiungibili dall'inizio: {string.Join(", ", orfane.Take(8))}"
            + (orfane.Count > 8 ? $" (+{orfane.Count - 8})" : ""));

        int totale = floors.Sum(f => f.Rooms.Count);
        if (orfane.Count == 0)
            GD.Print($"   {totale} stanze su {floors.Count} piani, tutte raggiungibili");
    }

    private static void CheckChapterUnlocks()
    {
        var floors = MapData.BuildFloors(Students(16));

        Check(floors.First(f => f.Id == "scuola1").Unlocked, "la scuola 1° è aperta dal capitolo 1");
        Check(floors.First(f => f.Id == "dorm1").Unlocked, "il dormitorio 1° è aperto dal capitolo 1");
        Check(!floors.First(f => f.Id == "scuola2").Unlocked, "la scuola 2° è chiusa al capitolo 1");
        Check(!floors.First(f => f.Id == "basement").Unlocked, "il basement è chiuso al capitolo 1");

        MapData.ApplyChapterUnlocks(floors, 3);
        Check(floors.First(f => f.Id == "scuola2").Unlocked, "la scuola 2° si apre entro il capitolo 3");
        Check(floors.First(f => f.Id == "scuola3").Unlocked, "la scuola 3° si apre al capitolo 3");
        Check(!floors.First(f => f.Id == "scuola4").Unlocked, "la scuola 4° è ancora chiusa al capitolo 3");
        Check(!floors.First(f => f.Id == "basement").Unlocked,
            "il basement non segue i capitoli: si apre solo per il Class Trial");

        // Al capitolo 1 si deve poter girare fra dormitorio e scuola 1°, e nient'altro.
        var apertiCap1 = MapData.BuildFloors(Students(16));
        var visti = Visit(apertiCap1, MapData.StartFloor, "corrdorm1", ignoreLocks: false);
        var piani = visti.Select(v => v.Item1).Distinct().OrderBy(x => x).ToList();
        Check(piani.Count == 2 && piani.Contains("dorm1") && piani.Contains("scuola1"),
            $"al capitolo 1 si gira solo fra dorm1 e scuola1 (raggiunti: {string.Join(", ", piani)})");
    }

    private static void CheckConvergenceReachable()
    {
        // Punto 9 della roadmap: al Class Trial i personaggi devono raggiungere da soli
        // l'atrio dell'ascensore. Se da qualche stanza non ci si arriva, la convergenza
        // si blocca per sempre.
        var floors = MapData.BuildFloors(Students(16));
        MapData.ApplyChapterUnlocks(floors, 5);

        var bloccate = new List<string>();
        foreach (var (f, r) in MapData.OpenRooms(floors))
        {
            var visti = Visit(floors, f.Id, r.Id, ignoreLocks: false);
            if (!visti.Contains(("scuola1", "atrioascensore")))
                bloccate.Add($"{f.Id}/{r.Id}");
        }

        Check(bloccate.Count == 0,
            $"da queste stanze non si arriva all'ascensore: {string.Join(", ", bloccate.Take(6))}");

        if (bloccate.Count == 0)
            GD.Print("   l'atrio dell'ascensore è raggiungibile da ogni stanza aperta");
    }

    private static void CheckAccessibility()
    {
        // Una stanza aperta dentro una chiusa resta irraggiungibile: se finisse fra quelle
        // agibili, la simulazione ci piazzerebbe dentro un personaggio da cui non esce piu'.
        var floors = MapData.BuildFloors(Students(16));
        MapData.ApplyChapterUnlocks(floors, 5);

        var s5 = floors.First(f => f.Id == "scuola5");
        Check(!MapData.Accessible(s5, Need(s5, "datacenter")), "la sala server è blindata");
        Check(!MapData.Accessible(s5, Need(s5, "controllomonokuma")),
            "la sala di controllo è aperta, ma sta dentro la sala server blindata");
        Check(MapData.Accessible(s5, Need(s5, "dojo")), "il dojo è agibile");

        var s4 = floors.First(f => f.Id == "scuola4");
        Check(MapData.Accessible(s4, Need(s4, "aulamusica")), "l'aula musicale è agibile");

        var s2 = floors.First(f => f.Id == "scuola2");
        Check(!MapData.Accessible(s2, Need(s2, "segreta2")), "la stanza segreta non è ancora stata trovata");

        var s3 = floors.First(f => f.Id == "scuola3");
        Check(MapData.Accessible(s3, Need(s3, "piscina")), "la piscina si raggiunge dagli spogliatoi");

        // Nessuna stanza agibile deve essere un vicolo cieco.
        foreach (var (f, r) in MapData.OpenRooms(floors))
            Check(MapData.Reachable(floors, f.Id, r.Id).Count > 0,
                $"[{f.Id}/{r.Id}] è agibile ma non porta da nessuna parte");
    }

    private static void CheckWeaponsFromStart()
    {
        // Senza un'arma raggiungibile nel primo capitolo, la precondizione dura
        // dell'omicidio non è mai soddisfatta e la partita non parte mai.
        var floors = MapData.BuildFloors(Students(16));

        var armi = MapData.OpenRooms(floors)
            .Where(x => x.Room.Affordances.HasFlag(Affordance.Weapon))
            .Select(x => $"{x.Floor.Id}/{x.Room.Id}")
            .ToList();

        Check(armi.Count > 0, "al capitolo 1 deve esistere almeno una stanza con un'arma");

        // La cucina è il caso canonico: coltelli affilati in bella vista, aperta da subito.
        Check(armi.Contains("dorm1/cucina"), "la cucina deve essere disponibile dal primo capitolo");

        var cucina = floors.First(f => f.Id == "dorm1").Find("cucina")!;
        Check(cucina.Affordances.HasFlag(Affordance.Blade), "la cucina ha lame affilate");
        Check(cucina.ParentId == "caffetteria",
            "la cucina si raggiunge dalla caffetteria, non dal corridoio: chi ci entra passa da lì");

        var incen = floors.First(f => f.Id == "dorm1").Find("inceneritore")!;
        Check(incen.Affordances.HasFlag(Affordance.Disposal), "l'inceneritore permette di far sparire qualcosa");

        GD.Print($"   {armi.Count} stanze con un'arma raggiungibili al capitolo 1");
    }

    private static void CheckStudentRooms()
    {
        // Il roster va da 6 a 32: la planimetria deve seguirlo.
        foreach (int n in new[] { RosterBuilder.MinRosterSize, 16, RosterBuilder.MaxRosterSize })
        {
            var floors = MapData.BuildFloors(Students(n));
            var dorm = floors.First(f => f.Id == "dorm1");
            var stanze = dorm.Rooms.Where(r => r.OwnerId.Length > 0).ToList();

            Check(stanze.Count == n, $"con {n} studenti servono {n} stanze (trovate {stanze.Count})");
            Check(stanze.Select(r => r.Id).Distinct().Count() == n, $"con {n} studenti gli id devono essere unici");
            Check(stanze.All(r => r.Affordances.HasFlag(Affordance.Soundproof)),
                "le stanze degli studenti sono insonorizzate");
            Check(stanze.All(r => r.Affordances.HasFlag(Affordance.Weapon)),
                "ogni kit contiene qualcosa di usabile come arma: ogni stanza è un'occasione");
        }

        // Il kit cambia col sesso, e con esso l'affordance.
        var mix = MapData.BuildFloors(new List<CharacterDefinition>
        {
            Dummy("lei", Sex.Female), Dummy("lui", Sex.Male), Dummy("loro", Sex.NonBinary),
        });
        var d = mix.First(f => f.Id == "dorm1");

        var lei = d.Find(MapData.StudentRoomId(Dummy("lei", Sex.Female)))!;
        Check(lei.Affordances.HasFlag(Affordance.Blade), "il kit da cucito ha le forbici");
        Check(lei.Affordances.HasFlag(Affordance.Lockable), "la studentessa può chiudersi nel bagno");
        Check(lei.Description.Contains("cucito"), "la descrizione nomina il kit da cucito");

        var lui = d.Find(MapData.StudentRoomId(Dummy("lui", Sex.Male)))!;
        Check(lui.Affordances.HasFlag(Affordance.Blunt), "il kit di carpenteria ha il martello");
        Check(!lui.Affordances.HasFlag(Affordance.Lockable), "il bagno maschile non si chiude");
        Check(lui.Description.Contains("carpenteria"), "la descrizione nomina il kit di carpenteria");

        var loro = d.Find(MapData.StudentRoomId(Dummy("loro", Sex.NonBinary)))!;
        Check(loro.Affordances.HasFlag(Affordance.Weapon),
            "anche chi non dichiara il sesso ha una stanza utilizzabile");
    }

    private static void CheckEveryoneStartsHome()
    {
        // Ogni partecipante parte da casa propria: se un id non trova la sua stanza,
        // la partita comincia con qualcuno in una stanza inesistente.
        foreach (int n in new[] { RosterBuilder.MinRosterSize, 16, RosterBuilder.MaxRosterSize })
        {
            var cast = Students(n);
            var floors = MapData.BuildFloors(cast);
            var dorm = floors.First(f => f.Id == MapData.StartFloor);

            foreach (var c in cast)
                Check(dorm.Find(MapData.StudentRoomId(c)) != null,
                    $"con {n} studenti, {c.Id} non ha una stanza dove svegliarsi");
        }

        // Un cast misto può pescare lo stesso id interno da due pacchetti diversi: le due
        // stanze devono restare distinte, altrimenti i due si svegliano nello stesso letto.
        var omonimi = new List<CharacterDefinition>
        {
            new() { Id = "makoto", DisplayName = "Makoto A", TrueName = "Makoto A",
                    Sex = Sex.Male, PackageId = "pacco-uno" },
            new() { Id = "makoto", DisplayName = "Makoto B", TrueName = "Makoto B",
                    Sex = Sex.Male, PackageId = "pacco-due" },
        };

        var misto = MapData.BuildFloors(omonimi);
        var d = misto.First(f => f.Id == MapData.StartFloor);
        var stanze = omonimi.Select(MapData.StudentRoomId).ToList();

        Check(stanze.Distinct().Count() == 2,
            "due personaggi con lo stesso id da pacchetti diversi devono avere stanze diverse");
        Check(stanze.All(id => d.Find(id) != null), "entrambe le stanze omonime devono esistere");
    }
}
