using System;
using Godot;
using Fanganronpa.Core.Llm;

namespace Fanganronpa.UI;

/// <summary>
/// Una riga nell'elenco dei provider: nome, se la chiave c'è, e il modello scelto.
/// Cliccabile tramite un pulsante invisibile sovrapposto, come <see cref="FloorSlab"/>,
/// perché un Button non si dimensiona sul proprio contenuto.
/// </summary>
public partial class ProviderRow : PanelContainer
{
    private static readonly PackedScene Scene =
        GD.Load<PackedScene>("res://Scenes/Components/ProviderRow.tscn");

    private Label _name = null!, _state = null!, _model = null!;
    private Button _hit = null!;

    private Action? _onPressed;
    private bool _wired;

    public override void _Ready()
    {
        _name = GetNode<Label>("Body/Head/Name");
        _state = GetNode<Label>("Body/Head/State");
        _model = GetNode<Label>("Body/Model");
        _hit = GetNode<Button>("Hit");

        // Una sola volta: _Ready viene chiamato a mano da Create prima dell'ingresso
        // nell'albero, e poi di nuovo da Godot.
        if (_wired) return;
        _wired = true;
        _hit.Pressed += () => _onPressed?.Invoke();
    }

    public static ProviderRow Create(
        LlmProviderConfig cfg, bool hasKey, bool selected, string model, Action onPressed)
    {
        var r = Scene.Instantiate<ProviderRow>();
        r._Ready();
        r.Fill(cfg, hasKey, selected, model, onPressed);
        return r;
    }

    public void Fill(LlmProviderConfig cfg, bool hasKey, bool selected, string model, Action onPressed)
    {
        _onPressed = onPressed;

        ThemeTypeVariation = selected ? "PanelRowHighlight" : "PanelRowPlain";

        _name.Text = cfg.DisplayName;

        // Tre stati distinti, e vanno tenuti distinti: una chiave trovata non è la stessa
        // cosa di una chiave che non serve, e confonderle manda fuori strada chi sta
        // cercando di capire perché un provider non risponde.
        var (testo, stile) = (hasKey, cfg.KeyOptional) switch
        {
            (true, _) => ("chiave trovata", "LabelAmber"),
            (false, true) => ("senza chiave", "LabelDim"),
            (false, false) => ("nessuna chiave", "LabelFaint"),
        };

        _state.Text = testo;
        _state.ThemeTypeVariation = stile;

        _model.Text = model.Length > 0 ? model : "nessun modello scelto";
        _model.ThemeTypeVariation = model.Length > 0 ? "LabelDim" : "LabelFaint";

        // Il nome della variabile d'ambiente è utile e non è un segreto; il valore non
        // viene mai letto qui.
        TooltipText = cfg.KeyOptional
            ? $"{cfg.DisplayName}\n{cfg.BaseUrl}\nNon richiede una chiave."
            : $"{cfg.DisplayName}\n{cfg.BaseUrl}\nChiave da {cfg.ApiKeyEnvVar} "
            + $"oppure da {cfg.ApiKeyUserFile}";
    }
}
