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
    private HFlowContainer _occupants = null!;

    public override void _Ready()
    {
        _name = GetNode<Label>("Body/Head/RoomName");
        _elevator = GetNode<Label>("Body/Head/ElevatorIcon");
        _occupants = GetNode<HFlowContainer>("Body/Occupants");
    }

    public static RoomCell Create(Room room, IReadOnlyList<Participant> inside, bool elevatorActive, bool hasBody)
    {
        var c = Scene.Instantiate<RoomCell>();
        c._Ready();
        c.Fill(room, inside, elevatorActive, hasBody);
        return c;
    }

    public void Fill(Room room, IReadOnlyList<Participant> inside, bool elevatorActive, bool hasBody)
    {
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

        foreach (Node c in _occupants.GetChildren()) c.QueueFree();
        foreach (var p in inside)
            _occupants.AddChild(Marker.Create(p.Character, MarkerSize, !p.Alive, showName: false));
    }
}
