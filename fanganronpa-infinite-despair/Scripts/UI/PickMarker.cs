using Godot;
using Fanganronpa.Core;
using Fanganronpa.Data;

namespace Fanganronpa.UI;

/// <summary>
/// Un segnalino cliccabile nella schermata di selezione: il <see cref="Marker"/> dentro una
/// cornice che cambia stile quando è scelto, più un pulsante invisibile sovrapposto, perché
/// un <c>Button</c> non si dimensiona sul proprio contenuto (stesso pattern di
/// <see cref="FloorSlab"/>).
///
/// Quando l'invariante di identità lo blocca, il segnalino resta visibile ma spento, con il
/// motivo nel tooltip: <b>dire perché non si può</b> è meglio che far sparire una scelta.
/// </summary>
public partial class PickMarker : PanelContainer
{
    private static readonly PackedScene Scene = GD.Load<PackedScene>("res://Scenes/Components/PickMarker.tscn");

    private Marker _marker = null!;
    private Label _tag = null!;
    private Button _hit = null!;

    private System.Action? _onPressed;
    private bool _wired;
    private bool _markerReady;

    /// <summary>Il personaggio mostrato da questo segnalino.</summary>
    public CharacterDefinition Character { get; private set; } = null!;

    public override void _Ready()
    {
        _marker = GetNode<Marker>("Body/Marker");
        _tag = GetNode<Label>("Body/Tag");
        _hit = GetNode<Button>("Hit");

        // Il segnale si collega una volta sola e inoltra all'azione corrente. <see cref="Fill"/>
        // può essere richiamato a ogni cambio di stato senza accumulare sottoscrizioni, ed è
        // ciò che permette di aggiornare la griglia <b>sul posto</b> invece di ricrearla:
        // ricrearla sotto al cursore faceva saltare lo scorrimento e spostava il bersaglio
        // del clic successivo. _Ready viene chiamato due volte (a mano da Create, e da Godot
        // quando il nodo entra nell'albero), da cui la guardia.
        if (!_wired)
        {
            _hit.Pressed += () => _onPressed?.Invoke();
            _wired = true;
        }
    }

    /// <summary>
    /// Crea un segnalino selezionabile.
    /// </summary>
    /// <param name="check">
    /// L'esito dell'invariante per questo personaggio. Se bloccato, il segnalino non si
    /// clicca e il tooltip spiega il perché.
    /// </param>
    public static PickMarker Create(
        CharacterDefinition def, int size, bool selected, SelectionCheck? check, System.Action onPressed)
    {
        var p = Scene.Instantiate<PickMarker>();
        p._Ready();
        p.Fill(def, size, selected, check, onPressed);
        return p;
    }

    public void Fill(
        CharacterDefinition def, int size, bool selected, SelectionCheck? check, System.Action onPressed)
    {
        Character = def;
        _onPressed = onPressed;

        // Il Marker instanziato dalla scena non ha ancora avuto il suo _Ready: va chiamato
        // a mano prima di riempirlo, come fa Marker.Create. Una volta sola: il ritratto non
        // cambia, cambia solo lo stato di selezione.
        if (!_markerReady)
        {
            _marker._Ready();
            _marker.Fill(def, size, dead: false, showName: true);
            _markerReady = true;
        }

        bool blocked = !selected && check is { Accepted: false };
        bool adjusts = !selected && check is { Status: SelectionStatus.Adjusted };

        ThemeTypeVariation = selected ? "PanelRowHighlight" : "PanelRowPlain";

        // Un travestimento che cadrebbe va annunciato prima del clic, non dopo.
        _tag.Visible = selected || blocked || adjusts;
        if (selected) { _tag.Text = "scelto"; _tag.ThemeTypeVariation = "LabelAmber"; }
        else if (blocked) { _tag.Text = "non ammesso"; _tag.ThemeTypeVariation = "LabelFaint"; }
        else if (adjusts) { _tag.Text = "smaschera"; _tag.ThemeTypeVariation = "LabelPink"; }

        Modulate = blocked ? new Color(1, 1, 1, 0.35f) : Colors.White;

        TooltipText = blocked && check?.Note != null
            ? check.Note
            : adjusts && check?.Note != null
                ? check.Note
                : Describe(def, selected);

        _hit.Disabled = blocked;
    }

    private static string Describe(CharacterDefinition def, bool selected)
    {
        string s = $"{def.DisplayName}  ({def.SexTag})\n{def.DisplayUltimate}";
        if (def.IsDisguised) s += $"\n(in realtà {def.TrueName})";
        s += selected ? "\n\nClicca per togliere dal cast." : "\n\nClicca per aggiungere al cast.";
        return s;
    }
}
