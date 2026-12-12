using System;
using System.Collections.Generic;
using System.Linq;
using Fanganronpa.Data;

namespace Fanganronpa.Core;

/// <summary>
/// Cosa offre una stanza a chi ci si trova dentro. Serve alle <b>precondizioni dure</b>
/// dell'omicidio, che il programma madre verifica sul game state senza mai chiederle a
/// Rizzo-Flow (vedi <c>docs/01-azioni-e-sensori.md</c>), e come materiale per le prove.
/// </summary>
[Flags]
public enum Affordance
{
    None = 0,

    /// <summary>C'è qualcosa di usabile come arma: è la precondizione dura dell'omicidio.</summary>
    Weapon = 1 << 0,

    /// <summary>Lame affilate: coltelli, forbici, bisturi. Implica <see cref="Weapon"/>.</summary>
    Blade = 1 << 1,

    /// <summary>Corpi contundenti: attrezzi, martelli, bokken.</summary>
    Blunt = 1 << 2,

    /// <summary>Acqua abbastanza profonda da annegarci.</summary>
    Water = 1 << 3,

    /// <summary>Fuoco vivo o brace.</summary>
    Fire = 1 << 4,

    /// <summary>Si può far sparire qualcosa: inceneritore, discarica.</summary>
    Disposal = 1 << 5,

    /// <summary>Si può nascondere un corpo o un oggetto: scaffali, scatoloni, armadi.</summary>
    Concealment = 1 << 6,

    /// <summary>Materiale medico: medicinali, sacche di sangue, raggi X.</summary>
    Medical = 1 << 7,

    /// <summary>Reagenti e sostanze pericolose.</summary>
    Chemicals = 1 << 8,

    /// <summary>Attrezzi da lavoro.</summary>
    Tools = 1 << 9,

    /// <summary>Si vede chi passa: telecamere o una posizione di osservazione.</summary>
    Surveillance = 1 << 10,

    /// <summary>Documenti e fascicoli: informazione sugli altri.</summary>
    Records = 1 << 11,

    /// <summary>Insonorizzata: da qui non si sentono le urla.</summary>
    Soundproof = 1 << 12,

    /// <summary>Si può chiudere dall'interno.</summary>
    Lockable = 1 << 13,
}

/// <summary>
/// Una stanza. Le stanze di un piano si aprono tutte sul <b>corridoio</b> di quel piano,
/// tranne quelle annidate, che si raggiungono solo passando da <see cref="ParentId"/>:
/// è la struttura della planimetria in <c>docs/mappa-completa.md</c>, ed è ciò che rende
/// verificabili gli alibi.
/// </summary>
public sealed record Room
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>Cosa si vede entrando. Finisce nel prompt verso il modello cloud.</summary>
    public string Description { get; init; } = "";

    /// <summary>Stanza madre: vuoto se si apre direttamente sul corridoio.</summary>
    public string ParentId { get; init; } = "";

    /// <summary>Vero per lo snodo del piano: ci passano tutti.</summary>
    public bool IsCorridor { get; init; }

    /// <summary>Id del piano a cui portano le scale. Vuoto se non sono scale.</summary>
    public string StairsTo { get; init; } = "";

    /// <summary>Vano dell'ascensore: da qui si scende al basement per il Class Trial.</summary>
    public bool Elevator { get; init; }

    /// <summary>Chiusa: nessuno entra finché qualcosa non la apre.</summary>
    public bool Locked { get; init; }

    /// <summary>Perché è chiusa, e cosa servirebbe per aprirla.</summary>
    public string LockNote { get; init; } = "";

    /// <summary>Esiste ma va scoperta: non compare finché qualcuno non la trova.</summary>
    public bool Hidden { get; init; }

    /// <summary>Collegamenti extra, come <c>"dorm1/corrscuola"</c>, per ciò che l'albero non copre.</summary>
    public IReadOnlyList<string> AlsoConnects { get; init; } = Array.Empty<string>();

    public Affordance Affordances { get; init; } = Affordance.None;

    /// <summary>
    /// Nome corto per la pianta, dove le celle strette troncano. Vuoto: si usa <see cref="Name"/>.
    ///
    /// <para>Serve perché il troncamento taglia la coda, che è spesso la parte che conta:
    /// «Camera di Anurak» diventa «Camera di…» e non dice più di chi è la stanza.</para>
    /// </summary>
    public string ShortName { get; init; } = "";

    /// <summary>Come va scritta questa stanza sulla pianta.</summary>
    public string PlanLabel => ShortName.Length > 0 ? ShortName : Name;

    /// <summary>
    /// Posizione e dimensione nella griglia del piano, in celle.
    ///
    /// <para>È una <b>posizione vera</b>, non un semplice ingombro: due stanze adiacenti
    /// sulla griglia sono adiacenti nell'edificio. Senza coordinate la pianta può solo
    /// impacchettare le stanze in righe, come un testo che va a capo, e per quanto giusto
    /// sia l'ordine non somiglierà mai a un edificio.</para>
    /// </summary>
    public int X { get; init; }

    public int Y { get; init; }
    public int W { get; init; } = 2;
    public int H { get; init; } = 2;

    /// <summary>Il rettangolo occupato, estremo destro e inferiore esclusi.</summary>
    public (int X0, int Y0, int X1, int Y1) Rect => (X, Y, X + W, Y + H);

    /// <summary>
    /// Vero se le due stanze condividono un tratto di muro. È il controllo che rende la
    /// planimetria verificabile: una porta fra stanze che non si toccano non esiste.
    /// </summary>
    public bool Touches(Room other)
    {
        var (ax0, ay0, ax1, ay1) = Rect;
        var (bx0, by0, bx1, by1) = other.Rect;

        bool sovrappostoX = ax0 < bx1 && bx0 < ax1;
        bool sovrappostoY = ay0 < by1 && by0 < ay1;

        // Muro verticale in comune, oppure orizzontale.
        return (sovrappostoY && (ax1 == bx0 || bx1 == ax0))
            || (sovrappostoX && (ay1 == by0 || by1 == ay0));
    }

    /// <summary>Vero se i due rettangoli si accavallano: non deve mai succedere.</summary>
    public bool Overlaps(Room other)
    {
        var (ax0, ay0, ax1, ay1) = Rect;
        var (bx0, by0, bx1, by1) = other.Rect;
        return ax0 < bx1 && bx0 < ax1 && ay0 < by1 && by0 < ay1;
    }

    /// <summary>Vero se la stanza è di uno studente, quindi insonorizzata e sua.</summary>
    public string OwnerId { get; init; } = "";
}

/// <summary>Un piano. <see cref="Tower"/> distingue la torre scolastica da quella dei dormitori.</summary>
public sealed class Floor
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public Tower Tower { get; init; }

    /// <summary>
    /// Capitolo in cui il piano si apre. 1 = disponibile dall'inizio.
    /// 0 = non segue i capitoli (il basement si apre solo per il Class Trial).
    /// </summary>
    public int UnlockChapter { get; init; } = 1;

    public bool Unlocked { get; set; }

    /// <summary>Id della stanza che fa da snodo del piano.</summary>
    public string CorridorId { get; init; } = "";

    /// <summary>Dimensioni della griglia del piano, in celle. La pianta ci si adatta dentro.</summary>
    public int GridWidth { get; init; } = MapData.SchoolGridWidth;

    public int GridHeight { get; init; } = MapData.SchoolGridHeight;

    public List<Room> Rooms { get; init; } = new();

    public Room? Find(string roomId) => Rooms.FirstOrDefault(r => r.Id == roomId);
}

public enum Tower { School, Dorm, Basement }

/// <summary>
/// La struttura dell'edificio, da <c>docs/mappa-completa.md</c>: cinque piani di scuola,
/// due di dormitorio, più il basement del Class Trial.
///
/// <para>Il modello di movimento è quello della planimetria: ogni piano ha un
/// <b>corridoio</b> su cui si affacciano le stanze, le sotto-stanze si raggiungono solo
/// attraversando la stanza madre, e i piani si collegano per le scale. Due personaggi
/// possono essersi visti solo se erano in stanze collegate, ed è su questo che poggiano
/// gli alibi.</para>
///
/// <para>Le <b>stanze degli studenti</b> non sono scritte qui: ne viene creata una per
/// partecipante, col kit che cambia col sesso del personaggio. Il roster va da 6 a 32, e
/// la planimetria si adatta.</para>
/// </summary>
public static class MapData
{
    /// <summary>Dove si trovano tutti all'inizio di una partita.</summary>
    public const string StartFloor = "dorm1";

    /// <summary>
    /// L'id della stanza di un personaggio. Comprende il pacchetto perché un cast misto può
    /// pescare da più pacchetti, e due pacchetti diversi possono usare lo stesso id interno.
    /// </summary>
    public static string StudentRoomId(CharacterDefinition c) => $"stanza-{c.PackageId}-{c.Id}";

    /// <summary>Il piano e la stanza dove si vota.</summary>
    public const string TrialFloor = "basement";
    public const string TrialRoom = "processo";

    /// <summary>Dove tutti devono arrivare per il Class Trial: l'atrio con l'ascensore.</summary>
    public const string ElevatorFloor = "scuola1";
    public const string ElevatorRoom = "atrioascensore";

    /// <summary>
    /// Costruisce l'edificio. Se <paramref name="students"/> è passato, aggiunge al
    /// dormitorio una stanza per ciascuno, con il kit corrispondente al sesso.
    /// </summary>
    public static List<Floor> BuildFloors(IReadOnlyList<CharacterDefinition>? students = null)
    {
        var floors = new List<Floor>
        {
            School5(), School4(), School3(), School2(), School1(),
            Dorm2(), Dorm1(students ?? Array.Empty<CharacterDefinition>()),
            Basement(),
        };

        foreach (var f in floors)
            f.Unlocked = f.UnlockChapter == 1;

        return floors;
    }

    // ---------------------------------------------------------------- scuola

    /// <summary>Larghezza della griglia dei piani della scuola, in celle.</summary>
    public const int SchoolGridWidth = 14;

    /// <summary>Altezza della griglia dei piani della scuola, in celle.</summary>
    public const int SchoolGridHeight = 5;

    // Tutti i piani della scuola seguono la stessa pianta, e il motivo è pratico: chi gioca
    // impara l'edificio una volta sola e poi sa sempre dove si trova.
    //
    //   x=0        x=1 .. x=12                 x=13
    //   ┌────┬───────────────────────────────┬────┐
    //   │    │  ala nord      (y=0, alta 2)  │    │
    //   │scala├───────────────────────────────┤scala│
    //   │ovest│  CORRIDOIO     (y=2, alta 1)  │ est │
    //   │    ├───────────────────────────────┤    │
    //   │    │  ala sud       (y=3, alta 2)  │    │
    //   └────┴───────────────────────────────┴────┘
    //
    // Le scale stanno nei due torrini alle estremità, come in un edificio vero. Ogni stanza
    // delle due ali tocca il corridoio; le stanze annidate toccano la loro stanza madre.
    // MapChecks verifica entrambe le cose sulla geometria, quindi una planimetria incoerente
    // non compila la partita.

    private const int NordY = 0, CorrY = 2, SudY = 3, BandaH = 2;

    /// <summary>Il corridoio di un piano della scuola: una fascia che corre fra i due torrini.</summary>
    private static Room SchoolCorridor(string id, string descrizione) => new()
    {
        Id = id, Name = "Corridoio", IsCorridor = true,
        X = 1, Y = CorrY, W = 12, H = 1,
        Description = descrizione,
    };

    private static Floor School1() => new()
    {
        Id = "scuola1", Name = "Scuola · 1°", Tower = Tower.School,
        UnlockChapter = 1, CorridorId = "corr1",
        // Una colonna in più delle altre: il vano dell'ascensore è largo il doppio, perché
        // è la porta del processo e deve pesare quanto conta.
        GridWidth = SchoolGridWidth + 1,
        Rooms =
        {
            SchoolCorridor("corr1",
                "Il corridoio del piano terra. A ovest la tromba delle scale, a est il vano "
              + "dell'ascensore, chiuso."),

            // --- torrino ovest ---
            new Room { Id = "scale1", Name = "Scale ↑ 2°", StairsTo = "scuola2",
                X = 0, Y = 0, W = 1, H = 5,
                Description = "La tromba delle scale all'estremità ovest, che sale ai piani "
                            + "superiori." },

            // --- ala nord ---
            new Room { Id = "palestra", Name = "Palestra", ParentId = "atriogym",
                X = 1, Y = NordY, W = 3, H = BandaH,
                Description = "Parquet lucido, canestri alle due estremità e spalti ripiegati "
                            + "contro le pareti lunghe. In fondo un palco con un microfono su "
                            + "un'asta, lasciato acceso. Si entra solo dall'atrio." },

            new Room { Id = "atriogym", Name = "Atrio della palestra", ShortName = "Atrio gym",
                X = 4, Y = NordY, W = 2, H = BandaH,
                Description = "Anticamera con una vetrina di trofei, coppe e medaglie vinte "
                            + "dalla Hope's Peak. Le targhe più recenti sono state tolte, e si "
                            + "vedono i chiodi nudi.",
                Affordances = Affordance.Blunt | Affordance.Weapon },

            new Room { Id = "mainhall", Name = "Atrio principale",
                X = 6, Y = NordY, W = 3, H = BandaH,
                Description = "L'ingresso della scuola, o quello che ne resta: una paratia "
                            + "blindata ricopre l'intera facciata, con due torrette fissate al "
                            + "soffitto che seguono chi passa. Sotto, una bacheca con gli "
                            + "handbook degli studenti deceduti.",
                Affordances = Affordance.Records },

            new Room { Id = "aula1a", Name = "Classe 1-A",
                X = 9, Y = NordY, W = 2, H = BandaH,
                Description = "Banchi in file ordinate, una cattedra, un orologio a muro e una "
                            + "lunga lavagna verde. Le finestre sono murate con lastre d'acciaio "
                            + "avvitate dall'interno." },

            new Room { Id = "aula1b", Name = "Classe 1-B",
                X = 11, Y = NordY, W = 2, H = BandaH,
                Description = "Identica alla 1-A, fino all'ultimo banco. Sulla lavagna è rimasta "
                            + "una data, scritta col gesso e mezza cancellata." },

            // --- ala sud ---
            new Room { Id = "bagnof1", Name = "Bagno [F]",
                X = 1, Y = SudY, W = 1, H = BandaH,
                Description = "Lavandini, uno specchio lungo quanto la parete, quattro cabine e "
                            + "un ripostiglio per le scope." },

            new Room { Id = "bagnom1", Name = "Bagno [M]",
                X = 2, Y = SudY, W = 1, H = BandaH,
                Description = "Lavandini, specchio, orinatoi, quattro cabine e un ripostiglio "
                            + "per le scope." },

            new Room { Id = "infermeria", Name = "Infermeria",
                X = 3, Y = SudY, W = 2, H = BandaH,
                Description = "Due lettini separati da una tenda, un armadietto di medicinali, "
                            + "un frigorifero con sacche di sangue etichettate per gruppo e, in "
                            + "fondo, una macchina a raggi X più nuova di tutto il resto.",
                Affordances = Affordance.Medical | Affordance.Chemicals | Affordance.Blade | Affordance.Weapon },

            new Room { Id = "monoshop", Name = "MonoShop",
                X = 5, Y = SudY, W = 2, H = BandaH,
                Description = "Scaffali di cianfrusaglie e una macchina MonoMono a gettoni che "
                            + "sputa premi a caso in cambio di monocoin. Sopra la cassa, un "
                            + "Monokuma di peluche grande quanto una persona.",
                Affordances = Affordance.Concealment },

            new Room { Id = "av", Name = "Sala A/V",
                X = 7, Y = SudY, W = 2, H = BandaH,
                Description = "Poltroncine rivolte a uno schermo, una parete di lettori "
                            + "CD/DVD/BluRay e casse alte quanto un uomo. La stanza è "
                            + "trattata acusticamente: da dentro non si sente il corridoio, e "
                            + "viceversa.",
                Affordances = Affordance.Soundproof },

            new Room { Id = "corrdorm", Name = "Passaggio ai dormitori", ShortName = "→ Dormitori",
                X = 9, Y = SudY, W = 2, H = BandaH,
                AlsoConnects = new[] { "dorm1/corrscuola" },
                Description = "Un corridoio vetrato che scavalca il cortile e collega la scuola "
                            + "al dormitorio. Di notte è l'unica via fra i due edifici." },

            new Room { Id = "sgabuzzino", Name = "Sgabuzzino",
                X = 11, Y = SudY, W = 2, H = BandaH,
                Description = "Il ripostiglio dei bidelli: secchi, stracci, una scala a pioli, "
                            + "detersivi industriali e una cassetta degli attrezzi lasciata "
                            + "aperta.",
                Affordances = Affordance.Tools | Affordance.Blunt | Affordance.Weapon
                            | Affordance.Chemicals | Affordance.Concealment },

            // --- torrino est: il vano dell'ascensore ---
            new Room { Id = "atrioascensore", Name = "Atrio dell'ascensore", ShortName = "Ascensore", Elevator = true,
                X = 13, Y = 0, W = 2, H = 5,
                Description = "Un vano alto e stretto chiuso da due ante d'acciaio, con il volto "
                            + "sogghignante di Monokuma dipinto a cavallo della fessura. Non c'è "
                            + "pulsantiera: l'ascensore si apre quando vuole lui." },
        },
    };

    private static Floor School2() => new()
    {
        Id = "scuola2", Name = "Scuola · 2°", Tower = Tower.School,
        UnlockChapter = 2, CorridorId = "corr2",
        Rooms =
        {
            SchoolCorridor("corr2", "Il corridoio del secondo piano, il piano dello studio."),

            new Room { Id = "scale2giu", Name = "Scale ↓ 1°", StairsTo = "scuola1",
                X = 0, Y = 0, W = 1, H = 5,
                Description = "Il torrino ovest, che scende al piano terra." },

            // --- ala nord: la libreria e i suoi annessi ---
            new Room { Id = "libreria", Name = "Libreria",
                X = 1, Y = NordY, W = 4, H = BandaH,
                Description = "Due piani di scaffali uniti da un ballatoio in ferro, tavoli "
                            + "lunghi con lampade verdi, e un bancone del prestito con il "
                            + "registro ancora aperto alla stessa pagina. È la stanza più "
                            + "silenziosa dell'edificio, e la più facile in cui sparire.",
                Affordances = Affordance.Concealment | Affordance.Records },

            new Room { Id = "archivio", Name = "Archivio", ParentId = "libreria",
                X = 5, Y = NordY, W = 2, H = BandaH,
                Description = "Dietro il bancone della libreria: schedari metallici dal "
                            + "pavimento al soffitto con i fascicoli di ogni studente passato "
                            + "per la Hope's Peak. Alcuni cassetti sono stati forzati.",
                Affordances = Affordance.Records | Affordance.Concealment },

            new Room { Id = "aula2a", Name = "Classe 2-A",
                X = 7, Y = NordY, W = 2, H = BandaH,
                Description = "Banchi, cattedra, orologio, lavagna verde. Finestre murate." },

            new Room { Id = "aula2b", Name = "Classe 2-B",
                X = 9, Y = NordY, W = 2, H = BandaH,
                Description = "Banchi, cattedra, orologio, lavagna verde. Finestre murate." },

            new Room { Id = "salalettura", Name = "Sala di lettura",
                X = 11, Y = NordY, W = 2, H = BandaH,
                Description = "Poltrone spaiate, un tappeto consumato e una teiera elettrica "
                            + "sempre accesa. Qualcuno ci ha lasciato una coperta." },

            // --- ala sud ---
            new Room { Id = "bagnof2", Name = "Bagno [F]",
                X = 1, Y = SudY, W = 1, H = BandaH,
                Description = "Lavandini, specchio e quattro cabine." },

            new Room { Id = "bagnom2", Name = "Bagno [M]",
                X = 2, Y = SudY, W = 1, H = BandaH,
                Description = "Lavandini, specchio, orinatoi e quattro cabine. L'ultima cabina "
                            + "in fondo non si apre: il muro suona vuoto." },

            new Room { Id = "segreta2", Name = "Stanza segreta", ParentId = "bagnom2", Hidden = true,
                X = 3, Y = SudY, W = 1, H = BandaH,
                Description = "Dietro la parete del bagno maschile, un ripostiglio dimenticato: "
                            + "uno scaffale di libri gonfi di umidità, un tavolino impolverato e "
                            + "una sedia girata verso il muro.",
                Affordances = Affordance.Concealment | Affordance.Records },

            new Room { Id = "informatica", Name = "Aula informatica",
                X = 4, Y = SudY, W = 3, H = BandaH,
                Description = "File di postazioni con monitor spenti e una lavagna interattiva "
                            + "che mostra solo rumore. La rete non esce dall'edificio.",
                Affordances = Affordance.Records },

            new Room { Id = "lingue", Name = "Aula di lingue",
                X = 7, Y = SudY, W = 3, H = BandaH,
                Description = "Banchi con cuffie e microfoni collegati a una consolle centrale, "
                            + "che permette di ascoltare una postazione per volta.",
                Affordances = Affordance.Surveillance },

            new Room { Id = "profs", Name = "Sala professori",
                X = 10, Y = SudY, W = 3, H = BandaH,
                Description = "Scrivanie accostate, pile di compiti mai corretti, una macchina "
                            + "del caffè e un armadio chiuso a chiave con i registri di classe.",
                Affordances = Affordance.Records | Affordance.Concealment },

            new Room { Id = "scale2su", Name = "Scale ↑ 3°", StairsTo = "scuola3",
                X = 13, Y = 0, W = 1, H = 5,
                Description = "Il torrino est, che sale al terzo piano." },
        },
    };

    private static Floor School3() => new()
    {
        Id = "scuola3", Name = "Scuola · 3°", Tower = Tower.School,
        UnlockChapter = 3, CorridorId = "corr3",
        Rooms =
        {
            SchoolCorridor("corr3",
                "Il corridoio del terzo piano. L'aria qui è umida e sa di cloro."),

            new Room { Id = "scale3giu", Name = "Scale ↓ 2°", StairsTo = "scuola2",
                X = 0, Y = 0, W = 1, H = 5,
                Description = "Il torrino ovest, che scende al secondo piano." },

            // --- ala nord: l'area natatoria ---
            new Room { Id = "atriopiscina", Name = "Atrio della piscina", ShortName = "Atrio piscina",
                X = 1, Y = NordY, W = 2, H = BandaH,
                Description = "Un disimpegno piastrellato con il regolamento della piscina "
                            + "appeso in una cornice e un distributore di bevande vuoto. Da qui "
                            + "si passa agli spogliatoi." },

            new Room { Id = "spogf", Name = "Spogliatoio [F]", ParentId = "atriopiscina",
                X = 3, Y = 0, W = 2, H = 1,
                Description = "Panche, armadietti a chiave e una rastrelliera di costumi interi "
                            + "forniti dalla scuola, ancora nel cellophane.",
                Affordances = Affordance.Concealment },

            new Room { Id = "spogm", Name = "Spogliatoio [M]", ParentId = "atriopiscina",
                X = 3, Y = 1, W = 2, H = 1,
                Description = "Panche, armadietti e una rastrelliera di slip da bagno della "
                            + "scuola. Una fila di armadietti è stata divelta.",
                Affordances = Affordance.Concealment },

            new Room { Id = "piscina", Name = "Piscina", ParentId = "spogf",
                X = 5, Y = NordY, W = 4, H = BandaH,
                AlsoConnects = new[] { "scuola3/spogm" },
                Description = "Vasca olimpionica coperta, corsie segnate da galleggianti, un "
                            + "trampolino e sdraio allineate lungo il bordo. L'acqua è limpida e "
                            + "qualcuno la tiene pulita. Si entra solo dagli spogliatoi.",
                Affordances = Affordance.Water },

            new Room { Id = "recroom", Name = "Sala ricreazione",
                X = 9, Y = NordY, W = 4, H = BandaH,
                Description = "Un tiro a segno meccanico con i fucili incatenati al bancone, tre "
                            + "flipper, un biliardo con le stecche nella rastrelliera e un "
                            + "divano sfondato. È la stanza dove ci si trova per non stare soli.",
                Affordances = Affordance.Blunt | Affordance.Weapon },

            // --- ala sud ---
            new Room { Id = "bagnof3", Name = "Bagno [F]",
                X = 1, Y = SudY, W = 1, H = BandaH,
                Description = "Lavandini, specchio e quattro cabine." },

            new Room { Id = "bagnom3", Name = "Bagno [M]",
                X = 2, Y = SudY, W = 1, H = BandaH,
                Description = "Lavandini, specchio, orinatoi e quattro cabine." },

            new Room { Id = "aula3a", Name = "Classe 3-A",
                X = 3, Y = SudY, W = 2, H = BandaH,
                Description = "Banchi, cattedra, orologio, lavagna verde. Finestre murate." },

            new Room { Id = "aula3b", Name = "Classe 3-B",
                X = 5, Y = SudY, W = 2, H = BandaH,
                Description = "Banchi, cattedra, orologio, lavagna verde. Finestre murate." },

            new Room { Id = "sauna", Name = "Sauna",
                X = 7, Y = SudY, W = 2, H = BandaH,
                Description = "Una cella di legno chiaro con panche su due livelli e una stufa "
                            + "di pietre roventi. La porta non ha serratura, ma si apre solo "
                            + "verso l'interno, e la clessidra sul muro dura mezz'ora.",
                Affordances = Affordance.Fire },

            new Room { Id = "magazzinosport", Name = "Magazzino sportivo", ShortName = "Mag. sport",
                X = 9, Y = SudY, W = 2, H = BandaH,
                Description = "Materassini accatastati, reti arrotolate, un carrello di palloni "
                            + "e, in fondo, mazze da baseball e fioretti da scherma in una "
                            + "rastrelliera senza lucchetto.",
                Affordances = Affordance.Blunt | Affordance.Blade | Affordance.Weapon
                            | Affordance.Concealment },

            new Room { Id = "lavanderia3", Name = "Stireria",
                X = 11, Y = SudY, W = 2, H = BandaH,
                Description = "Due assi da stiro, un armadio di divise di ricambio e tre ferri "
                            + "industriali che restano caldi per ore dopo lo spegnimento.",
                Affordances = Affordance.Blunt | Affordance.Weapon },

            new Room { Id = "scale3su", Name = "Scale ↑ 4°", StairsTo = "scuola4",
                X = 13, Y = 0, W = 1, H = 5,
                Description = "Il torrino est, che sale al quarto piano." },
        },
    };

    private static Floor School4() => new()
    {
        Id = "scuola4", Name = "Scuola · 4°", Tower = Tower.School,
        UnlockChapter = 4, CorridorId = "corr4",
        Rooms =
        {
            SchoolCorridor("corr4",
                "Il corridoio del quarto piano, il piano dei laboratori. Sul soffitto corrono "
              + "tubi dell'aspirazione che ronzano in continuazione."),

            new Room { Id = "scale4giu", Name = "Scale ↓ 3°", StairsTo = "scuola3",
                X = 0, Y = 0, W = 1, H = 5,
                Description = "Il torrino ovest, che scende al terzo piano." },

            // --- ala nord ---
            new Room { Id = "aulamusica", Name = "Aula musicale",
                X = 1, Y = NordY, W = 3, H = BandaH,
                Description = "Pannelli fonoassorbenti su ogni parete, un pianoforte a coda al "
                            + "centro, leggii sparsi e armadi a vetro con fiati e archi. "
                            + "Insonorizzata: è stata costruita perché da fuori non si senta "
                            + "nulla.",
                Affordances = Affordance.Soundproof | Affordance.Blunt | Affordance.Weapon },

            new Room { Id = "chimica", Name = "Laboratorio di chimica", ShortName = "Lab. chimica",
                X = 4, Y = NordY, W = 3, H = BandaH,
                Description = "Banconi in gres con rubinetti del gas, cappe aspiranti, vetreria "
                            + "allineata e una doccia d'emergenza accanto alla porta.",
                Affordances = Affordance.Chemicals | Affordance.Fire | Affordance.Weapon },

            new Room { Id = "depositochimico", Name = "Deposito reagenti", ShortName = "Reagenti", ParentId = "chimica",
                X = 7, Y = NordY, W = 2, H = BandaH,
                Description = "Un armadio-stanza ventilato dietro il laboratorio, con i reagenti "
                            + "ordinati per pericolosità. Lo scaffale in alto ha un lucchetto; "
                            + "gli altri no.",
                Affordances = Affordance.Chemicals | Affordance.Weapon | Affordance.Concealment },

            new Room { Id = "fisica", Name = "Aula di fisica",
                X = 9, Y = NordY, W = 4, H = BandaH,
                Description = "Modelli dell'atomo e del sistema solare appesi al soffitto, "
                            + "banconi con oscilloscopi e, montata su un basamento, una pressa "
                            + "idraulica da dimostrazione che schiaccia sfere d'acciaio.",
                Affordances = Affordance.Weapon | Affordance.Tools },

            // --- ala sud ---
            new Room { Id = "bagnof4", Name = "Bagno [F]",
                X = 1, Y = SudY, W = 1, H = BandaH,
                Description = "Lavandini, specchio e quattro cabine." },

            new Room { Id = "bagnom4", Name = "Bagno [M]",
                X = 2, Y = SudY, W = 1, H = BandaH,
                Description = "Lavandini, specchio, orinatoi e quattro cabine." },

            new Room { Id = "aula4a", Name = "Classe 4-A",
                X = 3, Y = SudY, W = 2, H = BandaH,
                Description = "Banchi, cattedra, orologio, lavagna verde. Finestre murate." },

            new Room { Id = "aula4b", Name = "Classe 4-B",
                X = 5, Y = SudY, W = 2, H = BandaH,
                Description = "Banchi, cattedra, orologio, lavagna verde. Finestre murate." },

            new Room { Id = "aulaarte", Name = "Aula d'arte",
                X = 7, Y = SudY, W = 3, H = BandaH,
                Description = "Cavalletti disposti a ferro di cavallo attorno a una statua di "
                            + "gesso, pareti coperte di tavole studentesche e un lavandino "
                            + "incrostato di colore.",
                Affordances = Affordance.Blunt | Affordance.Weapon | Affordance.Tools },

            new Room { Id = "depositoarte", Name = "Deposito d'arte", ParentId = "aulaarte",
                X = 10, Y = SudY, W = 3, H = BandaH,
                Description = "Telai vuoti impilati, scatoloni di gesso, barattoli di solvente e "
                            + "un trapano a colonna in un angolo. Non c'è luce naturale.",
                Affordances = Affordance.Concealment | Affordance.Tools | Affordance.Chemicals },

            new Room { Id = "scale4su", Name = "Scale ↑ 5°", StairsTo = "scuola5",
                X = 13, Y = 0, W = 1, H = 5,
                Description = "Il torrino est, che sale al quinto piano." },
        },
    };

    private static Floor School5() => new()
    {
        Id = "scuola5", Name = "Scuola · 5°", Tower = Tower.School,
        UnlockChapter = 5, CorridorId = "corr5",
        Rooms =
        {
            SchoolCorridor("corr5",
                "Il corridoio dell'ultimo piano. Qui le porte hanno serrature diverse dalle "
              + "altre, e tre non si aprono affatto."),

            new Room { Id = "scale5giu", Name = "Scale ↓ 4°", StairsTo = "scuola4",
                X = 0, Y = 0, W = 1, H = 5,
                Description = "Il torrino ovest, che scende al quarto piano. Oltre questo piano "
                            + "le scale non proseguono." },

            // --- ala nord ---
            new Room { Id = "biolab", Name = "Laboratorio di biologia (obitorio)", ShortName = "Lab. biologia", Locked = true,
                X = 1, Y = NordY, W = 3, H = BandaH,
                LockNote = "Porta refrigerata, chiusa a chiave.",
                Description = "Microscopi, vetrini e barattoli di formalina su tre pareti. Sulla "
                            + "quarta, una fila di celle d'acciaio refrigerate con la maniglia a "
                            + "leva: è qui che l'Accademia tiene i corpi.",
                Affordances = Affordance.Chemicals | Affordance.Blade | Affordance.Weapon
                            | Affordance.Concealment },

            new Room { Id = "giardino", Name = "Giardino botanico",
                X = 4, Y = NordY, W = 4, H = BandaH,
                Description = "Una serra sotto una volta di vetro opacizzato, con vialetti di "
                            + "ghiaia, un impianto di nebulizzazione a tempo e una fontanella al "
                            + "centro. L'unico posto dell'edificio dove cresce qualcosa.",
                Affordances = Affordance.Concealment | Affordance.Tools },

            new Room { Id = "dojo", Name = "Dojo",
                X = 8, Y = NordY, W = 5, H = BandaH,
                Description = "Tatami dal muro al muro, uno specchio lungo tutta una parete e "
                            + "rastrelliere di bokken, bo e manichini da colpire. Sopra la porta, "
                            + "un cartello dipinto a mano: «Lascia fuori quello che pesa».",
                Affordances = Affordance.Blunt | Affordance.Weapon },

            // --- ala sud: l'amministrazione, quasi tutta chiusa ---
            new Room { Id = "uffici", Name = "Uffici",
                X = 1, Y = SudY, W = 3, H = BandaH,
                Description = "Scrivanie a isola, classificatori, una fotocopiatrice e una "
                            + "pianta finta. Sulle pareti, planimetrie dell'edificio con alcune "
                            + "stanze cancellate a pennarello.",
                Affordances = Affordance.Records | Affordance.Concealment },

            new Room { Id = "preside", Name = "Ufficio del preside", Locked = true,
                X = 4, Y = SudY, W = 2, H = BandaH,
                LockNote = "Chiusa a chiave; la serratura è stata sostituita di recente.",
                Description = "Una scrivania di legno massiccio, una poltrona in pelle e due "
                            + "bandiere ai lati. Sul piano, una cornice girata verso il basso.",
                Affordances = Affordance.Records },

            new Room { Id = "datacenter", Name = "Sala server", Locked = true,
                X = 6, Y = SudY, W = 3, H = BandaH,
                LockNote = "Porta blindata con lettore di badge.",
                Description = "Armadi rack dal pavimento al soffitto, aria gelida e il rumore "
                            + "costante delle ventole. Tutti i cavi convergono verso la parete "
                            + "di fondo.",
                Affordances = Affordance.Surveillance },

            new Room { Id = "controllomonokuma", Name = "Sala di controllo", ShortName = "Controllo", ParentId = "datacenter",
                X = 9, Y = SudY, W = 2, H = BandaH,
                Description = "Oltre la sala server: una parete di monitor con le immagini di "
                            + "ogni stanza dell'Accademia, una consolle di leve e un solo "
                            + "sgabello, consumato. Da qui si muove Monokuma.",
                Affordances = Affordance.Surveillance | Affordance.Records },

            new Room { Id = "archiviostudenti", Name = "Archivio riservato", ShortName = "Archivio ris.",
                X = 11, Y = SudY, W = 2, H = BandaH,
                Description = "Un bugigattolo con due classificatori e una fotocopiatrice "
                            + "coperta da un telo. I cassetti contengono fascicoli con le foto "
                            + "degli studenti attuali, e date che non tornano.",
                Affordances = Affordance.Records | Affordance.Concealment },
        },
    };


    // ---------------------------------------------------------------- dormitorio

    /// <summary>Altezza della griglia del dormitorio: due bande comuni più l'ala delle camere.</summary>
    public const int DormGridHeight = 10;

    /// <summary>Larghezza della griglia del dormitorio: regge l'ala piena, 16 camere per fila.</summary>
    public const int DormGridWidth = 17;

    /// <summary>
    /// Il dormitorio. Pianta a due zone:
    ///
    /// <code>
    ///   y=0,1   ala comune nord   (caffetteria, cucina, lavanderia, magazzino…)
    ///   y=2     CORRIDOIO PRINCIPALE
    ///   y=3,4   ala comune sud    (bagni, terme, inceneritore, scale, passaggio scuola)
    ///   y=3..6  atrio delle camere, a x=0: la gola che scende all'ala notte
    ///   y=5,6   camere, fila nord
    ///   y=7     CORRIDOIO DELLE CAMERE
    ///   y=8,9   camere, fila sud
    /// </code>
    ///
    /// <para>Le camere sono <b>generate</b>, una per partecipante, distribuite sulle due file.
    /// Con 6 studenti l'ala è corta, con 32 è piena: la griglia non cambia, cambia quanto se
    /// ne riempie.</para>
    /// </summary>
    private static Floor Dorm1(IReadOnlyList<CharacterDefinition> students)
    {
        // Le camere si dividono fra le due file; la fila nord prende l'eventuale dispari.
        int perFila = Math.Max(1, (students.Count + 1) / 2);

        var floor = new Floor
        {
            Id = "dorm1", Name = "Dormitori · 1°", Tower = Tower.Dorm,
            UnlockChapter = 1, CorridorId = "corrdorm1",
            GridWidth = DormGridWidth, GridHeight = DormGridHeight,
            Rooms =
            {
                new Room { Id = "corrdorm1", Name = "Corridoio", IsCorridor = true,
                    X = 0, Y = 2, W = DormGridWidth, H = 1,
                    Description = "Il corridoio del dormitorio, moquette grigia e luci sempre "
                                + "accese. A ovest scende l'atrio verso le camere." },

                // --- ala comune nord ---
                new Room { Id = "caffetteria", Name = "Caffetteria",
                    X = 1, Y = 0, W = 4, H = 2,
                    Description = "La sala dove si ritrovano tutti la mattina: tavolini sparsi e "
                                + "un tavolone centrale con una sedia per ciascuno, né una di "
                                + "più né una di meno. Un orologio a muro, un bancone che dà "
                                + "sulla cucina, e una vetrata che mostra alberi finti illuminati "
                                + "sempre alla stessa ora. È qui che Monokuma fa i suoi annunci." },

                new Room { Id = "cucina", Name = "Cucina", ParentId = "caffetteria",
                    X = 5, Y = 0, W = 2, H = 2,
                    Description = "Dietro il bancone: fornelli industriali, pentole appese a una "
                                + "barra, un frigorifero a vetri pieno di carne e una "
                                + "rastrelliera magnetica di coltelli, affilati e in bella vista. "
                                + "Nessuno li ha mai contati.",
                    Affordances = Affordance.Blade | Affordance.Weapon | Affordance.Fire },

                new Room { Id = "dispensa", Name = "Dispensa", ParentId = "cucina",
                    X = 7, Y = 0, W = 2, H = 2,
                    Description = "Uno stanzino freddo oltre la cucina, con scaffali di scatolame "
                                + "e casse di verdura che si riempiono da sole ogni notte.",
                    Affordances = Affordance.Concealment },

                new Room { Id = "lavanderia", Name = "Lavanderia",
                    X = 9, Y = 0, W = 2, H = 2,
                    Description = "Sette lavatrici industriali in fila, stendini pieghevoli e un "
                                + "tavolo con delle riviste vecchie. Il rumore copre le voci.",
                    Affordances = Affordance.Concealment },

                new Room { Id = "magazzino", Name = "Magazzino",
                    X = 11, Y = 0, W = 3, H = 2,
                    Description = "Corridoi stretti fra scaffalature alte fino al soffitto: "
                                + "scatolame, ricambi, utensili, corda, nastro adesivo. Pare "
                                + "contenere qualunque cosa, purché la si cerchi abbastanza.",
                    Affordances = Affordance.Concealment | Affordance.Tools | Affordance.Weapon },

                new Room { Id = "salacomune", Name = "Sala comune",
                    X = 14, Y = 0, W = 3, H = 2,
                    Description = "Divani attorno a un tavolino basso, una libreria con qualche "
                                + "gioco da tavolo incompleto e un televisore che trasmette solo "
                                + "il canale interno." },

                // --- ala comune sud ---
                new Room { Id = "bagnofd1", Name = "Bagno [F]",
                    X = 1, Y = 3, W = 1, H = 2,
                    Description = "Lavandini, specchio e quattro cabine." },

                new Room { Id = "bagnomd1", Name = "Bagno [M]",
                    X = 2, Y = 3, W = 1, H = 2,
                    Description = "Lavandini, specchio, orinatoi e quattro cabine." },

                new Room { Id = "spogterme", Name = "Spogliatoio delle terme", ShortName = "Spogliatoio",
                    X = 3, Y = 3, W = 2, H = 2,
                    Description = "Ventilatori a soffitto, cassettiere numerate, due poltrone "
                                + "massaggianti, una bilancia e panche al centro. Pantofole "
                                + "spaiate sparse sul pavimento.",
                    Affordances = Affordance.Concealment },

                new Room { Id = "terme", Name = "Terme", ParentId = "spogterme",
                    X = 5, Y = 3, W = 3, H = 2,
                    Description = "Aria calda e densa di vapore. Dieci docce con lo specchio "
                                + "appannato, una vasca grande di acqua bollente e una piccola "
                                + "gelata. Dal corridoio non si vede nulla.",
                    Affordances = Affordance.Water },

                new Room { Id = "inceneritore", Name = "Discarica e inceneritore", ShortName = "Inceneritore",
                    X = 8, Y = 3, W = 2, H = 2,
                    Description = "Una botola dà su una scala che scende più di quanto abbia "
                                + "senso, chiusa da un lucchetto. In fondo alla stanza, un "
                                + "inceneritore con lo sportello annerito e il bruciatore "
                                + "funzionante.",
                    Affordances = Affordance.Fire | Affordance.Disposal | Affordance.Concealment },

                new Room { Id = "scaledorm", Name = "Scale ↕ 2°", StairsTo = "dorm2",
                    X = 10, Y = 3, W = 2, H = 2,
                    Description = "Le scale che portano al secondo piano del dormitorio." },

                new Room { Id = "corrscuola", Name = "Passaggio alla scuola", ShortName = "→ Scuola",
                    X = 12, Y = 3, W = 2, H = 2,
                    AlsoConnects = new[] { "scuola1/corrdorm" },
                    Description = "L'imbocco del corridoio vetrato che riporta all'edificio "
                                + "scolastico." },

                new Room { Id = "ripostiglio", Name = "Ripostiglio",
                    X = 14, Y = 3, W = 3, H = 2,
                    Description = "Scope, un carrello delle pulizie, lampadine di scorta e una "
                                + "cassetta del pronto soccorso con il sigillo ancora intatto.",
                    Affordances = Affordance.Tools | Affordance.Medical | Affordance.Concealment },

                // --- la gola verso l'ala notte ---
                new Room { Id = "atriocamere", Name = "Atrio delle camere", ShortName = "Atrio",
                    X = 0, Y = 3, W = 1, H = 4,
                    Description = "Un breve disimpegno che scende dal corridoio principale "
                                + "all'ala delle camere. Sul muro, la pianta del dormitorio con "
                                + "il nome di ciascuno accanto alla propria porta." },

                // Si passa di qui solo dall'atrio, non dal corridoio principale: l'ala notte
                // è un ramo, e volerlo nel grafo senza volerlo nel disegno è esattamente
                // l'incoerenza che faceva sembrare la pianta buttata lì a caso.
                new Room { Id = "corrcamere", Name = "Corridoio delle camere", ShortName = "Corridoio camere",
                    ParentId = "atriocamere",
                    X = 0, Y = 7, W = perFila + 1, H = 1,
                    Description = "Il corridoio dell'ala notte, camere su entrambi i lati. Le "
                                + "porte sono tutte identiche, a parte la targhetta." },
            },
        };

        // Le camere: fila nord sopra il corridoio dell'ala, fila sud sotto.
        for (int i = 0; i < students.Count; i++)
        {
            bool filaNord = i % 2 == 0;
            int colonna = 1 + i / 2;

            floor.Rooms.Add(StudentRoom(students[i], colonna, filaNord ? 5 : 8));
        }

        return floor;
    }

    /// <summary>
    /// La camera di uno studente: insonorizzata, con una porta che non si scassina.
    ///
    /// <para>Il kit nei cassetti cambia col sesso del personaggio — carpenteria per i
    /// maschi, cucito per femmine, enby e chi non lo dichiara, come per i pronomi neutri —
    /// e in entrambi i casi contiene qualcosa di tagliente o contundente — il che rende
    /// ogni camera un'occasione, e ogni serata chiusi dentro una scelta. È lo stesso
    /// criterio con cui <c>StartSimulation</c> depos <c>base.carpenteryKit</c> /
    /// <c>base.sewingKit</c> nella stanza: la descrizione dice, l'inventario conferma.</para>
    /// </summary>
    private static Room StudentRoom(CharacterDefinition c, int x, int y)
    {
        bool cucito = c.Sex != Sex.Male;

        string kit = cucito
            ? "un kit da cucito con aghi, filo di vari spessori, un puntaspilli, forbici da "
            + "sarta e una tavola anatomica con la posizione degli organi vitali"
            : "un kit di carpenteria con un martello, due giraviti, una squadra e una livella";

        string bagno = cucito
            ? "Il bagno si chiude dall'interno con un chiavistello."
            : "Il bagno non ha chiavistello né serratura: solo una maniglia.";

        return new Room
        {
            Id = StudentRoomId(c),
            Name = $"Camera di {c.ShortName}",
            ShortName = c.ShortName,
            OwnerId = c.Id,
            ParentId = "corrcamere",
            X = x, Y = y, W = 1, H = 2,
            Description = "Pareti insonorizzate e una porta che Monokuma garantisce "
                        + "inviolabile. Dentro: un letto, una scrivania con la sedia, un "
                        + "orologio a muro, un cestino, un blocco per appunti con la matita e "
                        + $"dei cassetti con {kit}. In fondo un bagno privato con doccia e WC. "
                        + bagno,
            Affordances = Affordance.Soundproof | Affordance.Weapon | Affordance.Concealment
                        | (cucito ? Affordance.Blade | Affordance.Lockable
                                  : Affordance.Blunt | Affordance.Tools),
        };
    }

    private static Floor Dorm2() => new()
    {
        Id = "dorm2", Name = "Dormitori · 2°", Tower = Tower.Dorm,
        UnlockChapter = 4, CorridorId = "corrdorm2",
        GridWidth = SchoolGridWidth, GridHeight = SchoolGridHeight,
        Rooms =
        {
            new Room { Id = "corrdorm2", Name = "Corridoio crollato", IsCorridor = true,
                X = 1, Y = CorrY, W = 12, H = 1,
                Description = "Il corridoio del secondo piano, o la metà che ne resta: oltre un "
                            + "certo punto il soffitto è venuto giù e i macigni arrivano "
                            + "all'altezza delle spalle. Si passa, ma di fianco." },

            new Room { Id = "scaledorm2", Name = "Scale ↕ 1°", StairsTo = "dorm1",
                X = 0, Y = 0, W = 1, H = 5,
                Description = "Le scale che riportano al piano delle camere." },

            new Room { Id = "armadietti", Name = "Stanza degli armadietti", ShortName = "Armadietti",
                X = 1, Y = NordY, W = 3, H = BandaH,
                Description = "Sulla porta, il graffito di una giraffa che sbuca da un "
                            + "armadietto. Dentro, due pareti di armadietti: quasi tutti vuoti o "
                            + "sfondati, i pochi integri hanno una serratura elettronica che "
                            + "l'handbook degli studenti non apre. Sei panche blu al centro.",
                Affordances = Affordance.Concealment },

            new Room { Id = "stanzadistrutta", Name = "Camera distrutta", ShortName = "Camera a soqquadro",
                X = 4, Y = NordY, W = 3, H = BandaH,
                Description = "Una camera come quelle di sotto, ma messa a soqquadro: il letto "
                            + "ribaltato, i cassetti rovesciati, intonaco ovunque. Qualcuno ha "
                            + "cercato qualcosa, e aveva fretta.",
                Affordances = Affordance.Concealment | Affordance.Blunt | Affordance.Weapon },

            new Room { Id = "alacrollata", Name = "Ala crollata", Locked = true,
                X = 7, Y = NordY, W = 6, H = BandaH,
                LockNote = "Il soffitto è venuto giù: non si passa.",
                Description = "Quello che era il resto del piano. Travi, calcinacci e una fila "
                            + "di porte che non si aprono più." },

            new Room { Id = "bagnofd2", Name = "Bagno [F]",
                X = 1, Y = SudY, W = 1, H = BandaH,
                Description = "Lavandini, specchio e quattro cabine. L'acqua esce marrone." },

            new Room { Id = "bagnomd2", Name = "Bagno [M]",
                X = 2, Y = SudY, W = 1, H = BandaH,
                Description = "Lavandini, specchio, orinatoi e quattro cabine." },

            new Room { Id = "headmaster", Name = "Stanza dell'headmaster", ShortName = "Headmaster",
                X = 3, Y = SudY, W = 4, H = BandaH,
                Description = "Una camera che non c'entra niente col resto: divano in pelle, "
                            + "letto matrimoniale, un armadio di abiti su misura, un tavolino e "
                            + "una dispensa di liquori. Su una scrivania, un computer acceso che "
                            + "chiede una password.",
                Affordances = Affordance.Records | Affordance.Concealment },

            new Room { Id = "segretahm", Name = "Stanza segreta", ParentId = "headmaster",
                Locked = true, Hidden = true,
                X = 7, Y = SudY, W = 2, H = BandaH,
                LockNote = "Si apre solo sbloccando il programma protetto da password.",
                Description = "Dietro la libreria della stanza dell'headmaster: uno studio "
                            + "piccolo e ordinato, con uno schedario di fascicoli riservati sugli "
                            + "studenti attuali e un registro dell'Accademia rilegato in pelle.",
                Affordances = Affordance.Records },

            new Room { Id = "depositod2", Name = "Deposito",
                X = 9, Y = SudY, W = 4, H = BandaH,
                Description = "Mobilio accatastato sotto teli di plastica, scatoloni sigillati e "
                            + "una pila di materassi. L'unica stanza del piano rimasta intera "
                            + "per caso.",
                Affordances = Affordance.Concealment },
        },
    };

    /// <summary>
    /// Il piano del processo. Non si raggiunge con le scale: ci si arriva <b>solo in
    /// ascensore</b>, e l'ascensore si apre solo quando Monokuma chiama tutti a raccolta.
    /// </summary>
    private static Floor Basement() => new()
    {
        Id = "basement", Name = "Sottosuolo", Tower = Tower.Basement,
        UnlockChapter = 0, CorridorId = "ascensore",
        GridWidth = 8, GridHeight = 3,
        Rooms =
        {
            new Room { Id = "ascensore", Name = "Ascensore", IsCorridor = true, Elevator = true,
                Locked = true,
                X = 0, Y = 0, W = 2, H = 3,
                LockNote = "Si apre solo quando Monokuma convoca il processo.",
                AlsoConnects = new[] { "scuola1/atrioascensore" },
                Description = "Una cabina d'acciaio senza specchi e senza pulsanti, con una "
                            + "sola destinazione. Scende per molto più tempo di quanto cinque "
                            + "piani giustifichino." },

            new Room { Id = "processo", Name = "Aula del Processo",
                X = 2, Y = 0, W = 6, H = 3,
                Description = "Un'arena circolare di leggii disposti in cerchio, uno per "
                            + "studente, con i ritratti dei morti sbarrati da una X rossa al "
                            + "posto dei loro. Sopra, il trono di Monokuma. Niente orologi.",
                Affordances = Affordance.Records },
        },
    };

    // ---------------------------------------------------------------- adiacenze

    /// <summary>
    /// Le stanze raggiungibili in un passo da <paramref name="roomId"/>, come coppie
    /// <c>(piano, stanza)</c>.
    ///
    /// <para>Le regole sono quelle della planimetria: una stanza annidata comunica solo con
    /// la sua stanza madre; le altre si affacciano sul corridoio; le scale portano al
    /// corridoio del piano collegato. Le stanze chiuse o non ancora scoperte, e i piani non
    /// sbloccati, restano fuori.</para>
    /// </summary>
    public static List<(string FloorId, string RoomId)> Reachable(
        IReadOnlyList<Floor> floors, string floorId, string roomId, bool ignoreLocks = false)
    {
        var result = new List<(string, string)>();

        var floor = floors.FirstOrDefault(f => f.Id == floorId);
        var room = floor?.Find(roomId);
        if (floor == null || room == null) return result;

        void Add(string fId, string rId)
        {
            var f = floors.FirstOrDefault(x => x.Id == fId);
            var r = f?.Find(rId);
            if (f == null || r == null) return;
            if (!ignoreLocks && (!f.Unlocked || r.Locked || r.Hidden)) return;
            if (!result.Contains((fId, rId))) result.Add((fId, rId));
        }

        // Le scale sbarcano sul pianerottolo gemello del piano collegato, non direttamente
        // nel suo corridoio: una rampa di scale e' la stessa cosa vista dai due piani, e
        // solo cosi' il collegamento risulta reciproco. Senza gemello si ripiega sul
        // corridoio, ma l'integrita' pretende che il gemello esista.
        if (room.StairsTo.Length > 0)
        {
            var dest = floors.FirstOrDefault(f => f.Id == room.StairsTo);
            if (dest != null)
            {
                var gemelle = dest.Rooms.FirstOrDefault(r => r.StairsTo == floor.Id);
                Add(dest.Id, gemelle?.Id ?? dest.CorridorId);
            }
        }

        if (room.IsCorridor)
        {
            // Dal corridoio si raggiunge tutto ciò che vi si affaccia.
            foreach (var r in floor.Rooms.Where(r => !r.IsCorridor && r.ParentId.Length == 0))
                Add(floor.Id, r.Id);
        }
        else if (room.ParentId.Length > 0)
        {
            // Stanza annidata: si esce solo da dove si è entrati.
            Add(floor.Id, room.ParentId);
        }
        else
        {
            // Stanza sul corridoio.
            Add(floor.Id, floor.CorridorId);
        }

        // Le stanze annidate dentro questa.
        foreach (var r in floor.Rooms.Where(r => r.ParentId == room.Id))
            Add(floor.Id, r.Id);

        // Collegamenti espliciti, anche fra piani diversi.
        foreach (string link in room.AlsoConnects)
        {
            int slash = link.IndexOf('/');
            if (slash <= 0) continue;
            Add(link[..slash], link[(slash + 1)..]);
        }

        // Chi è annidato dentro una stanza che a sua volta indica questa come collegamento
        // extra deve poter tornare indietro: il grafo è non orientato.
        foreach (var f in floors)
            foreach (var r in f.Rooms)
                if (r.AlsoConnects.Any(l => l == $"{floor.Id}/{room.Id}"))
                    Add(f.Id, r.Id);

        return result;
    }

    /// <summary>Apre i piani che spettano a questo capitolo. Il basement non segue i capitoli.</summary>
    public static void ApplyChapterUnlocks(IReadOnlyList<Floor> floors, int chapter)
    {
        foreach (var f in floors)
            if (f.UnlockChapter > 0 && chapter >= f.UnlockChapter)
                f.Unlocked = true;
    }

    /// <summary>
    /// Vero se nella stanza ci si può davvero entrare: non basta che sia aperta lei, deve
    /// esserlo anche tutta la catena di stanze da attraversare per arrivarci. La stanza di
    /// controllo di Monokuma è aperta, ma sta dentro il Datacenter blindato: nessuno ci
    /// entra, e nessuno ci si può trovare.
    /// </summary>
    /// <summary>
    /// Monokuma convoca il processo: l'ascensore si apre e il sottosuolo diventa
    /// raggiungibile. È l'unico modo di arrivare all'aula del processo.
    /// </summary>
    public static void SummonToTrial(IReadOnlyList<Floor> floors)
    {
        var sotto = floors.FirstOrDefault(f => f.Id == TrialFloor);
        if (sotto == null) return;

        sotto.Unlocked = true;

        var cabina = sotto.Find(sotto.CorridorId);
        if (cabina != null)
            sotto.Rooms[sotto.Rooms.IndexOf(cabina)] = cabina with { Locked = false };
    }

    /// <summary>Il processo è finito: l'ascensore torna chiuso.</summary>
    public static void CloseElevator(IReadOnlyList<Floor> floors)
    {
        var sotto = floors.FirstOrDefault(f => f.Id == TrialFloor);
        if (sotto == null) return;

        sotto.Unlocked = false;

        var cabina = sotto.Find(sotto.CorridorId);
        if (cabina != null)
            sotto.Rooms[sotto.Rooms.IndexOf(cabina)] = cabina with { Locked = true };
    }

    public static bool Accessible(Floor floor, Room room)
    {
        var corrente = room;
        var visti = new HashSet<string>();

        while (true)
        {
            if (corrente.Locked || corrente.Hidden) return false;
            if (corrente.ParentId.Length == 0) return true;
            if (!visti.Add(corrente.Id)) return false;   // ciclo: meglio chiusa che un loop

            var madre = floor.Find(corrente.ParentId);
            if (madre == null) return false;
            corrente = madre;
        }
    }

    /// <summary>Tutte le stanze dove un personaggio può trovarsi adesso, piano per piano.</summary>
    public static IEnumerable<(Floor Floor, Room Room)> OpenRooms(IReadOnlyList<Floor> floors) =>
        floors.Where(f => f.Unlocked && f.Tower != Tower.Basement)
              .SelectMany(f => f.Rooms.Where(r => Accessible(f, r)).Select(r => (f, r)));
}
