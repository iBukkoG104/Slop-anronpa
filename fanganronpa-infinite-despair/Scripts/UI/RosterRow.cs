using Godot;
using Fanganronpa.Core;

namespace Fanganronpa.UI;

/// <summary>Una riga dell'elenco partecipanti: segnalino, nome, sesso e ultimate, posizione.</summary>
public partial class RosterRow : PanelContainer
{
    private static readonly PackedScene Scene = GD.Load<PackedScene>("res://Scenes/Components/RosterRow.tscn");

    /// <summary>Lato dei segnalini nell'elenco.</summary>
    public const int MarkerSize = 26;

    private MarginContainer _slot = null!;
    private Label _name = null!;
    private Label _detail = null!;
    private Label _where = null!;

    public override void _Ready()
    {
        _slot = GetNode<MarginContainer>("Body/MarkerSlot");
        _name = GetNode<Label>("Body/Text/CharName");
        _detail = GetNode<Label>("Body/Text/Detail");
        _where = GetNode<Label>("Body/Where");
    }

    public static RosterRow Create(Participant p, string where, bool highlight)
    {
        var r = Scene.Instantiate<RosterRow>();
        r._Ready();
        r.Fill(p, where, highlight);
        return r;
    }

    public void Fill(Participant p, string where, bool highlight)
    {
        ThemeTypeVariation = highlight ? "PanelRowHighlight" : "PanelRowPlain";

        foreach (Node c in _slot.GetChildren()) c.QueueFree();
        _slot.AddChild(Marker.Create(p.Character, MarkerSize, !p.Alive));

        _name.Text = p.Character.DisplayName;
        _name.ThemeTypeVariation = p.Alive ? "LabelDim" : "LabelFaint";
        _detail.Text = $"{p.Character.SexTag} · {p.Character.DisplayUltimate}";
        _where.Text = p.Alive ? where : "† deceduto";
    }
}
