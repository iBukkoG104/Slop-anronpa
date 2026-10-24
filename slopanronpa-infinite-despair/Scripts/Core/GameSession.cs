using System.Collections.Generic;
using System.Linq;
using Godot;
using Slopanronpa.Data;

namespace Slopanronpa.Core;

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

/// <summary>Dove si trova un partecipante e in che stato è.</summary>
public sealed class Participant
{
    public required CharacterDefinition Character { get; init; }
    public string FloorId { get; set; } = "";
    public string RoomId { get; set; } = "";
    public bool Alive { get; set; } = true;

    /// <summary>Vero quando è nell'atrio col l'ascensore, durante la convergenza.</summary>
    public bool AtElevator { get; set; }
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

    public CharacterPackage? Package { get; private set; }
    public List<Participant> Participants { get; } = new();
    public List<Floor> Floors { get; private set; } = new();

    public Phase CurrentPhase { get; set; } = Phase.Exploration;
    public int Chapter { get; set; } = 1;
    public int Turn { get; set; } = 1;

    /// <summary>Turni che mancano al Class Trial. Significativo solo in <see cref="Phase.Investigation"/>.</summary>
    public int TurnsToTrial { get; set; } = 10;

    /// <summary>Durata totale della finestra di investigazione, per disegnare la barra.</summary>
    public int InvestigationLength { get; set; } = 10;

    /// <summary>Note prodotte dalla costruzione del roster (es. travestimenti risolti).</summary>
    public List<string> SetupLog { get; } = new();

    public int AliveCount => Participants.Count(p => p.Alive);
    public int AtElevatorCount => Participants.Count(p => p.Alive && p.AtElevator);

    public override void _Ready() => Instance = this;

    /// <summary>
    /// Prepara una partita dal pacchetto scelto: estrae il roster e distribuisce
    /// i partecipanti nelle stanze sbloccate. La distribuzione è casuale e temporanea,
    /// serve solo a popolare la mappa finché la simulazione non esiste.
    /// </summary>
    public void StartSimulation(CharacterPackage pkg, int rosterSize = RosterBuilder.DefaultRosterSize)
    {
        Package = pkg;
        Participants.Clear();
        SetupLog.Clear();
        Floors = MapData.BuildFloors();
        CurrentPhase = Phase.Exploration;
        Chapter = 1;
        Turn = 1;

        var rng = new RandomNumberGenerator();
        rng.Randomize();

        var roster = RosterBuilder.Build(pkg, rosterSize, rng, SetupLog);

        var spots = Floors
            .Where(f => f.Unlocked && f.Tower != Tower.Basement)
            .SelectMany(f => f.Rooms.Select(r => (f.Id, r.Id)))
            .ToList();

        foreach (var def in roster)
        {
            PackageLoader.EnsureMarker(def);
            var (floorId, roomId) = spots.Count > 0
                ? spots[(int)(rng.Randi() % (uint)spots.Count)]
                : ("scuola1", "atrio");

            Participants.Add(new Participant
            {
                Character = def,
                FloorId = floorId,
                RoomId = roomId,
            });
        }

        GD.Print($"[GameSession] Partita avviata: {pkg.Name}, {Participants.Count} partecipanti.");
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
                    if (arriva) { p.FloorId = "scuola1"; p.RoomId = "atrio"; }
                }
                var bas = Floors.FirstOrDefault(f => f.Id == "basement");
                if (bas != null) bas.Unlocked = true;
                Turn = 21;
                break;
        }
    }

    public Floor? FindFloor(string id) => Floors.FirstOrDefault(f => f.Id == id);

    public IEnumerable<Participant> InFloor(string floorId) =>
        Participants.Where(p => p.FloorId == floorId);

    public IEnumerable<Participant> InRoom(string floorId, string roomId) =>
        Participants.Where(p => p.FloorId == floorId && p.RoomId == roomId);
}
