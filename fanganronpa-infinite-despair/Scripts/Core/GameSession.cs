using System.Collections.Generic;
using System.Linq;
using Godot;
using Fanganronpa.Data;

namespace Fanganronpa.Core;

/// <summary>Fase corrente della partita. Determina quali azioni sono possibili e cosa mostra la UI.</summary>
public enum Phase
{
    /// <summary>Vita Quotidiana: movimento libero, omicidi possibili.</summary>
    Exploration,
    /// <summary>Dopo la scoperta di un cadavere: raccolta prove, conto alla rovescia.</summary>
    Investigation,
    /// <summary>I personaggi devono raggiungere l'atrio e prendere l'ascensore.</summary>
    Convergence,
    /// <summary>Dibattito e voto nel basement. Non ancora implementata.</summary>
    Trial,
}

/// <summary>
/// Un pensiero, con chi l'ha pensato e quando. È quello che la schermata mostra nella
/// finestra dei pensieri, ed è l'unico punto in cui si vede la simulazione ragionare
/// invece che muoversi.
/// </summary>
/// <summary>
/// Una riga della cronaca: un pensiero di qualcuno, oppure un annuncio del preside.
///
/// <para><paramref name="Who"/> e' <c>null</c> quando a parlare e' Monokuma, che non e' un
/// partecipante: non ha una stanza, non pensa, non decide. Non e' un caso da gestire di
/// malavoglia — e' la differenza fra chi gioca e chi comanda.</para>
/// </summary>
public sealed record SpokenThought(CharacterDefinition? Who, string Text, int Turn, int Chapter)
{
    /// <summary>Vero quando e' il preside a parlare.</summary>
    public bool IsAnnouncement => Who == null;

    /// <summary>Il nome da scrivere davanti alla riga.</summary>
    public string Speaker => Who?.DisplayName ?? Monokuma.DisplayName;

    /// <summary>
    /// Vero quando la riga e' stata <b>detta a voce alta</b>, non pensata. E' la differenza
    /// che conta di piu' per chi guarda: un pensiero lo sa solo lui, una battuta l'ha
    /// sentita anche l'altro, e da li' nascono i sospetti.
    /// </summary>
    public bool Spoken { get; init; }

    /// <summary>A chi e' rivolta la battuta. <c>null</c> per un pensiero o un annuncio.</summary>
    public CharacterDefinition? To { get; init; }

    /// <summary>Vero quando la riga fa parte della chat privata col preside (tasto destro).</summary>
    public bool Privato { get; init; }
}

/// <summary>Dove si trova un partecipante e in che stato è.</summary>
public sealed class Participant
{
    public required CharacterDefinition Character { get; init; }
    public string FloorId { get; set; } = "";
    public string RoomId { get; set; } = "";
    public bool Alive { get; set; } = true;

    /// <summary>Vero quando è nell'atrio col l'ascensore, durante la convergenza.</summary>
    public bool AtElevator { get; set; }

    /// <summary>
    /// L'ultimo pensiero prodotto da questo personaggio. Torna nel prompt del turno dopo e
    /// nello stato per Rizzo: è la leva che domina i sensori, e un personaggio che riparte
    /// ogni turno da zero non ha un movente che duri.
    /// </summary>
    public string LastThought { get; set; } = "";

    /// <summary>Dove si trovava e cosa faceva nel turno precedente, in una riga.</summary>
    public string PreviousNote { get; set; } = "";

    /// <summary>
    /// Da quanti turni di fila non si muove. Serve a togliere <c>resta</c> dalle opzioni:
    /// Rizzo ha un bias verso l'inazione, e senza questo ci si pianta in una stanza.
    /// </summary>
    public int StillTurns { get; set; }

    /// <summary>Cosa porta addosso. Nasce vuoto a ogni partita: un nuovo personaggio non ha niente.</summary>
    public Inventory Inventory { get; } = new();

    /// <summary>
    /// La salute fisica: undici parti del corpo con i propri punti vita e il sangue col
    /// suo gruppo. Nasce all'avvio della partita, col gruppo sanguigno già pescato.
    /// </summary>
    public required Salute Salute { get; init; }
}

/// <summary>
/// Stato condiviso di una partita. Registrato come autoload <c>GameSession</c>,
/// così sopravvive ai cambi di scena fra menu, selezione e supervisione.
///
/// <b>Questo è un segnaposto.</b> Contiene abbastanza stato da disegnare la schermata di
/// supervisione, ma non simula nulla: nessun turno, nessuna decisione, nessun omicidio.
/// Il loop di gioco vero arriverà qui.
/// </summary>
public partial class GameSession : Node
{
    /// <summary>Istanza dell'autoload. Disponibile dopo _Ready della prima scena.</summary>
    public static GameSession? Instance { get; private set; }

    /// <summary>
    /// Il pacchetto di provenienza, quando il cast viene da uno solo. <c>null</c> per un
    /// cast misto: i personaggi possono arrivare da pacchetti diversi.
    /// </summary>
    public CharacterPackage? Package { get; private set; }

    /// <summary>Come si chiama questo cast nella schermata di supervisione.</summary>
    public string RosterTitle { get; private set; } = "";
    public List<Participant> Participants { get; } = new();
    public List<Floor> Floors { get; private set; } = new();

    /// <summary>
    /// Cosa ricorda ciascuno. <b>Per personaggio</b>, ed è il motivo per cui il gioco sta in
    /// piedi: una sola IA muove tutti, quindi se non fosse la memoria a separarli
    /// l'assassino sarebbe noto al turno dopo.
    /// </summary>
    public MemoryBook Memory { get; private set; } = new();

    public Phase CurrentPhase { get; set; } = Phase.Exploration;
    public int Chapter { get; set; } = 1;
    public int Turn { get; set; } = 1;

    /// <summary>Ora in cui comincia la partita. Un turno equivale a un'ora.</summary>
    public const int StartHour = 12;

    /// <summary>L'ora del giorno (0–23) a cui si trova la partita in questo turno.</summary>
    public int ClockHour => (StartHour + Turn - 1) % 24;

    /// <summary>
    /// Gli appuntamenti fissi della giornata: alle 22:00 e alle 07:00 il preside parla a
    /// tutti. Lo chiama il loop <b>prima</b> dei pensieri, così chi pensa sa già che ore
    /// sono e cosa ha appena sentito. È un annuncio normale: memoria, cronaca e ritratto.
    /// </summary>
    public void AnnounceClock()
    {
        if (ClockHour == 22) Announce(Monokuma.Nightfall);
        else if (ClockHour == 7) Announce(Monokuma.Morning);
    }

    /// <summary>Turni che mancano al Class Trial. Significativo solo in <see cref="Phase.Investigation"/>.</summary>
    public int TurnsToTrial { get; set; } = 10;

    /// <summary>Durata totale della finestra di investigazione, per disegnare la barra.</summary>
    public int InvestigationLength { get; set; } = 10;

    /// <summary>Note prodotte dalla costruzione del roster (es. travestimenti risolti).</summary>
    public List<string> SetupLog { get; } = new();

    /// <summary>
    /// La cronaca, dalla voce piu' vecchia: pensieri, battute e annunci. Non è la memoria
    /// dei personaggi — quella è in <see cref="MemoryBook"/> ed è per personaggio — questo è
    /// il registro di chi ha pensato o detto cosa, per noi che guardiamo.
    ///
    /// <para>E' un <b>vettore immutabile ripubblicato a ogni aggiunta</b>, non una lista, e
    /// non è un vezzo: i pensieri ci entrano man mano che arrivano, quindi ci scrivono i
    /// thread delle richieste mentre la schermata lo scorre a ogni frame. Una
    /// <c>List&lt;T&gt;</c> letta durante un <c>Add</c> restituisce una casella ancora vuota
    /// o un vettore già sostituito; così invece chi legge tiene in mano una copia che non
    /// cambia più sotto le dita, e l'aggiunta costa una copia di qualche centinaio di
    /// puntatori qualche volta per turno.</para>
    /// </summary>
    public IReadOnlyList<SpokenThought> ThoughtLog => _log;

    private readonly object _logLock = new();
    private volatile SpokenThought[] _log = System.Array.Empty<SpokenThought>();

    private void AddToLog(SpokenThought v)
    {
        lock (_logLock)
        {
            var piu = new SpokenThought[_log.Length + 1];
            _log.CopyTo(piu, 0);
            piu[^1] = v;
            _log = piu;
        }

        GameLog.Voice(v);
    }

    /// <summary>L'ultimo pensiero prodotto, o <c>null</c> se non ne è ancora stato prodotto.</summary>
    public SpokenThought? LastThought => ThoughtLog.Count > 0 ? ThoughtLog[^1] : null;

    /// <summary>
    /// Manda un messaggio a <b>tutti</b> i partecipanti vivi, come annuncio di Monokuma:
    /// finisce a video nella cronaca e nella memoria di ciascuno, nello stesso turno.
    ///
    /// <para>E' l'unico modo che ha la partita di dire qualcosa a tutti insieme — le
    /// regole d'apertura, un movente, un cadavere trovato. I morti non ricevono niente:
    /// sembra ovvio, ma un morto che ricorda un annuncio successivo alla propria morte
    /// e' un alibi falso che nessuno si accorge di aver creato.</para>
    /// </summary>
    /// <param name="text">Il messaggio, parola per parola come lo sente chi ascolta.</param>
    public void Announce(string text) => Announce(text, new MemoryFact
    {
        Turn = Turn,
        Chapter = Chapter,
        Kind = FactKind.Annuncio,
        Text = $"Monokuma ha annunciato a tutti: «{text}»",
        Weight = 1f,
        Public = true,
    });

    /// <summary>
    /// Come sopra, ma il ricordo e' scritto a parte. Serve quando il discorso e' lungo e
    /// quello che conta ricordarne e' il succo: nella memoria va il succo, a video il
    /// discorso intero.
    /// </summary>
    public void Announce(string text, MemoryFact remembered)
    {
        AddToLog(new SpokenThought(null, text, Turn, Chapter));

        foreach (var p in Participants.Where(p => p.Alive))
            Memory.For(p.Character.Id).Remember(remembered);
    }

    /// <summary>
    /// Manda un messaggio privato a un solo partecipante, con la voce di Monokuma: finisce
    /// a video nella cronaca come battuta detta a lui, e nella sola memoria del
    /// destinatario. È la controparte individuale di <see cref="Announce"/>.
    ///
    /// <para>I morti non ricevono niente, come per gli annunci: un ricordo arrivato dopo
    /// la morte è un alibi falso che nessuno vede di aver creato. A loro resta solo la
    /// riga in cronaca.</para>
    /// </summary>
    /// <param name="to">Il destinatario.</param>
    /// <param name="text">Il messaggio, parola per parola come lo sente chi ascolta.</param>
    public void Whisper(Participant to, string text)
    {
        AddToLog(new SpokenThought(null, text, Turn, Chapter) { Spoken = true, Privato = true, To = to.Character });

        if (!to.Alive) return;

        // In memoria il succo, col tetto delle battute dette in giro (TurnLoop.Said): un
        // messaggio lungo di chi guarda non deve rubare lo spazio a ricordi piu' vecchi.
        // A video invece resta tutto, e con peso massimo: è la volontà di chi guarda.
        string ricordo = text.Trim();
        if (ricordo.Length > 180) ricordo = ricordo[..180].TrimEnd() + "…";

        Memory.Private(to.Character.Id, new MemoryFact
        {
            Turn = Turn,
            Chapter = Chapter,
            Kind = FactKind.Conversazione,
            Text = $"Monokuma ti ha detto in privato: «{ricordo}»",
            Weight = 1f,
        });
    }

    /// <summary>
    /// La battuta di risposta a un messaggio privato: il personaggio replica a Monokuma
    /// fuori dal turno, e la risposta entra nel registro e nella sua memoria, come il
    /// suo lato di una conversazione. Solo lui la ricorda: è privata.
    ///
    /// <para>La chiamata avviene sempre a turno fermo: la schermata non fa partire la
    /// risposta mentre il turno gira, e il turno non parte finché la risposta non è
    /// scritta — le due cose toccano le stesse memorie.</para>
    /// </summary>
    public void ReceiveReply(Participant chi, string text)
    {
        text = text.Trim();
        if (text.Length == 0) return;

        AddToLog(new SpokenThought(chi.Character, text, Turn, Chapter) { Spoken = true, Privato = true });

        if (!chi.Alive) return;

        string ricordo = text;
        if (ricordo.Length > 180) ricordo = ricordo[..180].TrimEnd() + "…";

        Memory.Private(chi.Character.Id, new MemoryFact
        {
            Turn = Turn,
            Chapter = Chapter,
            Kind = FactKind.Conversazione,
            Text = $"hai risposto a Monokuma in privato: «{ricordo}»",
            Weight = 1f,
        });
    }

    public int AliveCount => Participants.Count(p => p.Alive);
    public int AtElevatorCount => Participants.Count(p => p.Alive && p.AtElevator);

    private readonly Dictionary<string, Inventory> _roomItems = new();

    /// <summary>
    /// Cosa giace in una stanza, per id stanza. Gli id sono unici a scala di edificio — è
    /// verificato in <c>MapChecks</c> — quindi una chiave sola basta. Si creano al primo
    /// accesso: una stanza senza oggetti non consuma memoria e la chiave non va pre-dichiarata.
    /// </summary>
    public Inventory ItemsIn(string roomId)
    {
        if (!_roomItems.TryGetValue(roomId, out var inv))
        {
            inv = new Inventory();
            _roomItems[roomId] = inv;
        }
        return inv;
    }

    public override void _Ready()
    {
        Instance = this;

        // Le impostazioni si leggono qui, non nella schermata delle Opzioni: altrimenti
        // chi non l'ha mai aperta gioca coi valori di partenza -- provider sbagliato,
        // nessun modello -- e ogni chiamata fallisce senza che si capisca perche'.
        AppSettings.Load();
    }

    /// <summary>
    /// Prepara una partita dal pacchetto scelto: estrae il roster e mette ciascuno nella
    /// propria stanza del dormitorio.
    /// </summary>
    public void StartSimulation(CharacterPackage pkg, int rosterSize = RosterBuilder.DefaultRosterSize)
    {
        var rng = new RandomNumberGenerator();
        rng.Randomize();

        var notes = new List<string>();
        var roster = RosterBuilder.Build(pkg, rosterSize, rng, notes);
        StartSimulation(roster, pkg.Name, pkg, notes);
    }

    /// <summary>
    /// Prepara una partita da un cast <b>già scelto</b>, eventualmente pescato da pacchetti
    /// diversi. È la via che usa la schermata di selezione; l'altra pesca a caso da un solo
    /// pacchetto e finisce qui.
    /// </summary>
    /// <param name="roster">I partecipanti, già passati per l'invariante di identità.</param>
    /// <param name="title">Nome del cast, per la schermata di supervisione.</param>
    /// <param name="pkg">Il pacchetto, se il cast viene tutto da uno solo.</param>
    /// <param name="notes">Note sulla composizione, es. travestimenti caduti.</param>
    public void StartSimulation(
        IReadOnlyList<CharacterDefinition> roster,
        string title,
        CharacterPackage? pkg = null,
        IEnumerable<string>? notes = null)
    {
        Package = pkg;
        RosterTitle = title;
        Participants.Clear();
        SetupLog.Clear();
        lock (_logLock) _log = System.Array.Empty<SpokenThought>();
        Memory = new MemoryBook();
        _roomItems.Clear();

        // Un mondo nuovo ha copie nuove: la numerazione per tipo riparte da #01 a ogni
        // partita, come l'autrice se l'aspetta quando legge "Ago da cucito #01, #02".
        ItemCatalog.ResetSeriali();
        if (notes != null) SetupLog.AddRange(notes);
        Floors = MapData.BuildFloors(roster);
        CurrentPhase = Phase.Exploration;
        Chapter = 1;
        Turn = 1;

        // La partita comincia con ciascuno nella propria stanza del dormitorio: è il
        // risveglio del primo giorno. Le stanze esistono perché BuildFloors ne ha creata
        // una per partecipante, quindi la corrispondenza è garantita.
        // Il gruppo sanguigno di ciascuno si pesca qui, una volta per partita: è il dato
        // che le trasfusioni, quando arriveranno, non potranno inventarsi dopo.
        var semeSalute = new RandomNumberGenerator();
        semeSalute.Randomize();

        var dorm = FindFloor(MapData.StartFloor);

        foreach (var def in roster)
        {
            PackageLoader.EnsureMarker(def);

            string roomId = MapData.StudentRoomId(def);
            bool cameraTrovata = dorm?.Find(roomId) != null;
            if (!cameraTrovata)
            {
                // Non dovrebbe succedere: significherebbe che la mappa e il cast non
                // combaciano. Meglio il corridoio che una stanza inesistente.
                GD.PushWarning($"[GameSession] Nessuna stanza per {def.Id}: parte dal corridoio.");
                roomId = "corrdorm1";
            }

            Participants.Add(new Participant
            {
                Character = def,
                FloorId = MapData.StartFloor,
                RoomId = roomId,
                Salute = Salute.Nuova(def.Eta, semeSalute),
            });

            // Il kit nei cassetti della camera: carpenteria per i maschi, cucito per tutte
            // le altre (femmine, enby e chi non lo dichiara, come per i pronomi neutri).
            // La descrizione della stanza lo nomina da tempo; qui diventa raccogliibile.
            if (cameraTrovata)
            {
                string kitId = def.Sex == Sex.Male ? "base.carpenteryKit" : "base.sewingKit";
                var kit = ItemCatalog.Find(kitId);
                if (kit == null)
                    GD.PushWarning($"[GameSession] {kitId} non è nel catalogo: camera di {def.Id} senza kit.");
                else
                    ItemsIn(roomId).Add(kit);
            }
        }

        // Poi ciò che l'autrice ha scritto a mano per le stanze comuni (cucina, magazzini…).
        OggettiStanza.Spawn(this);

        // Il registro si apre prima dell'annuncio d'apertura: quello e' la prima voce
        // della partita, e una cronaca che comincia dal turno 2 non spiega niente.
        GameLog.Turn = Turn;
        GameLog.Start(title, Participants);

        // Il primo messaggio che riceve chiunque sono le regole, e sono anche il movente:
        // finche' nessuno sa che da qui si esce uccidendo, non c'e' partita. Entra nella
        // memoria prima del turno 1, cosi' il primo pensiero le ha gia' sotto gli occhi.
        Announce(Monokuma.Opening, Monokuma.OpeningFact(Turn, Chapter));

        GD.Print($"[GameSession] Partita avviata: {title}, {Participants.Count} partecipanti.");
        foreach (string note in SetupLog)
            GD.Print($"[GameSession] {note}");
    }

    /// <summary>
    /// Cambia fase e adegua lo stato visibile. <b>Segnaposto:</b> in convergenza sposta
    /// i partecipanti all'atrio invece di farceli arrivare con decisioni loro.
    /// </summary>
    public void SetPhase(Phase phase)
    {
        CurrentPhase = phase;

        switch (phase)
        {
            case Phase.Exploration:
                foreach (var p in Participants) p.AtElevator = false;
                Turn = 1;
                break;

            case Phase.Investigation:
                foreach (var p in Participants) p.AtElevator = false;
                TurnsToTrial = 6;
                Turn = 15;
                break;

            case Phase.Convergence:
                // segnaposto: tutti tranne un paio raggiungono l'atrio
                int i = 0;
                foreach (var p in Participants.Where(p => p.Alive))
                {
                    bool arriva = i++ % 7 != 6;
                    p.AtElevator = arriva;
                    if (arriva) { p.FloorId = MapData.ElevatorFloor; p.RoomId = MapData.ElevatorRoom; }
                }
                var bas = Floors.FirstOrDefault(f => f.Id == MapData.TrialFloor);
                if (bas != null) bas.Unlocked = true;
                Turn = 21;
                break;
        }
    }

    /// <summary>
    /// Registra un pensiero. Lo chiama il loop dei turni <b>appena</b> la risposta del
    /// modello arriva, da un thread qualsiasi: vedi <see cref="ThoughtLog"/>.
    /// </summary>
    public void RecordThought(CharacterDefinition who, string text)
    {
        if (text.Trim().Length == 0) return;
        AddToLog(new SpokenThought(who, text.Trim(), Turn, Chapter));
    }

    /// <summary>
    /// Registra una battuta: quello che un personaggio ha detto a voce alta a un altro.
    /// Finisce nella cronaca accanto ai pensieri, marcata come detta.
    /// </summary>
    public void RecordSpeech(CharacterDefinition who, CharacterDefinition to, string text)
    {
        if (text.Trim().Length == 0) return;
        AddToLog(new SpokenThought(who, text.Trim(), Turn, Chapter) { Spoken = true, To = to });
    }

    public Floor? FindFloor(string id) => Floors.FirstOrDefault(f => f.Id == id);

    public IEnumerable<Participant> InFloor(string floorId) =>
        Participants.Where(p => p.FloorId == floorId);

    public IEnumerable<Participant> InRoom(string floorId, string roomId) =>
        Participants.Where(p => p.FloorId == floorId && p.RoomId == roomId);
}
