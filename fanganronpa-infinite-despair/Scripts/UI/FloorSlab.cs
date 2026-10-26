using System.Collections.Generic;
using Godot;
using Fanganronpa.Core;

namespace Fanganronpa.UI;

/// <summary>
/// Un piano nella sezione dell'edificio: nome, stato di blocco, badge del cadavere
/// e i segnalini dei presenti. Cliccabile tramite un pulsante invisibile sovrapposto,
/// perché un Button non si dimensiona sul proprio contenuto.
/// </summary>
public partial class FloorSlab : PanelContainer
{
    private static readonly PackedScene Scene = GD.Load<PackedScene>("res://Scenes/Components/FloorSlab.tscn");

    /// <summary>Lato dei segnalini dentro lo slab.</summary>
    public const int MarkerSize = 20;

    private Label _name = null!;
    private Label _badge = null!;
    private Label _empty = null!;
    private HFlowContainer _markers = null!;
    private Button _hit = null!;

    public override void _Ready()
    {
        _name = GetNode<Label>("Body/Head/FloorName");
        _badge = GetNode<Label>("Body/Head/Badge");
        _empty = GetNode<Label>("Body/EmptyLabel");
        _markers = GetNode<HFlowContainer>("Body/Markers");
        _hit = GetNode<Button>("Hit");
    }

    public static FloorSlab Create(
        Floor floor, IReadOnlyList<Participant> present, bool selected, bool hasBody,
        string? note, System.Action onPressed)
    {
        var s = Scene.Instantiate<FloorSlab>();
        s._Ready();
        s.Fill(floor, present, selected, hasBody, note, onPressed);
        return s;
    }

    public void Fill(
        Floor floor, IReadOnlyList<Participant> present, bool selected, bool hasBody,
        string? note, System.Action onPressed)
    {
        ThemeTypeVariation = !floor.Unlocked ? "PanelSlabLocked"
                           : selected ? "PanelSlabSelected"
                           : "PanelSlab";

        _name.Text = floor.Unlocked ? floor.Name : "🔒 " + floor.Name;
        _name.ThemeTypeVariation = floor.Unlocked ? "LabelDim" : "LabelFaint";
        TooltipText = floor.Unlocked ? $"{present.Count} presenti" : "Piano bloccato";

        _badge.Visible = hasBody || note != null;
        if (hasBody) { _badge.Text = "CORPO"; _badge.ThemeTypeVariation = "LabelPink"; }
        else if (note != null) { _badge.Text = note; _badge.ThemeTypeVariation = "LabelTiny"; }

        foreach (Node c in _markers.GetChildren()) c.QueueFree();
        foreach (var p in present)
            _markers.AddChild(Marker.Create(p.Character, MarkerSize, !p.Alive));

        _empty.Visible = present.Count == 0;
        _empty.Text = floor.Unlocked ? "vuoto" : "bloccato";

        _hit.Visible = floor.Unlocked;
        if (floor.Unlocked)
            _hit.Pressed += onPressed;
    }
}
