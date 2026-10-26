using System.Collections.Generic;
using Godot;
using Fanganronpa.Core;

namespace Fanganronpa.UI;

/// <summary>Una stanza nella pianta del piano, con i segnalini di chi ci si trova.</summary>
public partial class RoomCell : PanelContainer
{
    private static readonly PackedScene Scene = GD.Load<PackedScene>("res://Scenes/Components/RoomCell.tscn");

    /// <summary>Lato dei segnalini nella pianta.</summary>
    public const int MarkerSize = 34;
    /// <summary>Altezza di una riga della pianta.</summary>
    public const int RowHeight = 86;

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

        _name.Text = room.Name;
        _elevator.Visible = room.Elevator;
        CustomMinimumSize = new Vector2(CustomMinimumSize.X, room.Rows * RowHeight);

        foreach (Node c in _occupants.GetChildren()) c.QueueFree();
        foreach (var p in inside)
            _occupants.AddChild(Marker.Create(p.Character, MarkerSize, !p.Alive, showName: true));
    }
}
