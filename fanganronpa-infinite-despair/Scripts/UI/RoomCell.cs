using System;
using System.Collections.Generic;
using Godot;
using Fanganronpa.Core;

namespace Fanganronpa.UI;

/// <summary>Una stanza nella pianta del piano, con i segnalini di chi ci si trova.</summary>
public partial class RoomCell : PanelContainer
{
    private static readonly PackedScene Scene = GD.Load<PackedScene>("res://Scenes/Components/RoomCell.tscn");

    /// <summary>Lato dei segnalini nella pianta.</summary>
    public const int MarkerSize = 44;

    private Label _name = null!;
    private Label _elevator = null!;
    private Label _items = null!;
    private HFlowContainer _occupants = null!;

    /// <summary>La stanza disegnata: serve al menu contestuale, che agisce su di lei.</summary>
    private Room _room = null!;

    /// <summary>Richiamato al tasto destro, con la stanza e il cursore in coordinate viewport:
    /// il menu lo possiede chi ha la scena, non la cella — così sopravvive al refresh della pianta.</summary>
    private Action<Room, Vector2>? _onMenuOpen;

    /// <summary>Richiamato al tasto destro su un segnalino, con l'alunno e il cursore:
    /// apre il menu degli strumenti dell'alunno, posseduto dalla schermata come l'altro.</summary>
    private Action<Participant, Vector2>? _onStudentMenu;

    /// <summary>I segnalini di questa stanza con il loro alunno: serve alla schermata per
    /// ritrovarli quando il tasto destro arriva dal fondo del menu aperto, che mangia
    /// l'evento prima che il segnalino lo veda.</summary>
    private readonly List<(Marker Segnalino, Participant Alunno)> _segnalini = new();

    /// <summary>I segnalini con i loro alunni, per l'hit-test della schermata.</summary>
    public IReadOnlyList<(Marker Segnalino, Participant Alunno)> Segnalini => _segnalini;

    /// <summary>Il segnale si collega una volta sola: <c>_Ready</c> corre due volte, a mano
    /// in <see cref="Create"/> e da Godot quando la cella entra nell'albero.</summary>
    private bool _wired;

    public override void _Ready()
    {
        _name = GetNode<Label>("Body/Head/RoomName");
        _elevator = GetNode<Label>("Body/Head/ElevatorIcon");
        _items = GetNode<Label>("Body/Head/Items");
        _occupants = GetNode<HFlowContainer>("Body/Occupants");
        if (!_wired)
        {
            GuiInput += OnGuiInput;
            _wired = true;
        }
    }

    public static RoomCell Create(Room room, IReadOnlyList<Participant> inside, bool elevatorActive,
        bool hasBody, Action<Room, Vector2>? onMenuOpen = null,
        Action<Participant, Vector2>? onStudentMenu = null)
    {
        var c = Scene.Instantiate<RoomCell>();
        c._Ready();
        c.Fill(room, inside, elevatorActive, hasBody, onMenuOpen, onStudentMenu);
        return c;
    }

    public void Fill(Room room, IReadOnlyList<Participant> inside, bool elevatorActive, bool hasBody,
        Action<Room, Vector2>? onMenuOpen = null,
        Action<Participant, Vector2>? onStudentMenu = null)
    {
        _room = room;
        _onMenuOpen = onMenuOpen;
        _onStudentMenu = onStudentMenu;

        ThemeTypeVariation = hasBody ? "PanelRoomBody"
                           : elevatorActive ? "PanelRoomElevator"
                           : "PanelRoom";

        _name.Text = room.PlanLabel;
        _elevator.Visible = room.Elevator;

        // Il nome può essere troncato in una cella stretta, quindi per esteso sta nel
        // tooltip insieme a cosa c'è dentro: la pianta resta leggibile, la descrizione
        // resta a portata di mouse.
        TooltipText = room.Description.Length > 0
            ? $"{room.Name}\n\n{room.Description}"
            : room.Name;

        if (room.Locked && room.LockNote.Length > 0)
            TooltipText += $"\n\n[chiusa] {room.LockNote}";

        // Ciò che giace nella stanza finisce nel tooltip: non merita una riga fissa nella
        // pianta finché gli oggetti sono pochi, ma deve trovarsi senza aprir nulla.
        var inv = GameSession.Instance?.ItemsIn(room.Id);
        if (inv != null && !inv.IsEmpty)
        {
            TooltipText += $"\n\nIn stanza: {inv.Describe()}";
            _items.Text = $"×{inv.Items.Count}";
            _items.Visible = true;
        }
        else
        {
            _items.Visible = false;
        }

        foreach (Node c in _occupants.GetChildren()) c.QueueFree();
        _segnalini.Clear();
        foreach (var p in inside)
        {
            var m = Marker.Create(p.Character, MarkerSize, !p.Alive, showName: false);
            var alunno = p;
            m.OnRightClick = pos => _onStudentMenu?.Invoke(alunno, pos);
            _occupants.AddChild(m);
            _segnalini.Add((m, alunno));
        }
    }

    private void OnGuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }) return;
        _onMenuOpen?.Invoke(_room, GetGlobalMousePosition());
    }
}
