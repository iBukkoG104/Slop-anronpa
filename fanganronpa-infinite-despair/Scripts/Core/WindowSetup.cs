using Godot;

namespace Fanganronpa.Core;

/// <summary>
/// Gestione della finestra, registrata come autoload.
///
/// <para>Il progetto parte a schermo intero e lo <c>stretch</c> è <c>disabled</c>: un pixel
/// del viewport è un pixel dello schermo, quindi allargare la finestra dà <b>più spazio</b>
/// invece di ingrandire tutto. È ciò che serve alla pianta, che così mostra più stanze per
/// riga, e al roster, che mostra più partecipanti.</para>
///
/// <para>Con <c>canvas_items</c> accadeva il contrario: l'interfaccia veniva scalata da
/// 1280×720, quindi a schermo intero era la stessa identica schermata, solo zoomata.</para>
/// </summary>
public partial class WindowSetup : Node
{
    /// <summary>Sotto questa taglia i tre pannelli non ci stanno più affiancati.</summary>
    public static readonly Vector2I MinSize = new(1152, 648);

    public override void _Ready()
    {
        // Senza un minimo, la finestra si può stringere fino a far sparire la pianta
        // schiacciata fra i due pannelli laterali, che hanno una larghezza minima.
        DisplayServer.WindowSetMinSize(MinSize);
    }

    /// <summary>F11 entra ed esce dal fullscreen; serve soprattutto durante lo sviluppo.</summary>
    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.F11 }) return;

        bool pieno = DisplayServer.WindowGetMode() is DisplayServer.WindowMode.Fullscreen
                                                   or DisplayServer.WindowMode.ExclusiveFullscreen;

        DisplayServer.WindowSetMode(pieno
            ? DisplayServer.WindowMode.Windowed
            : DisplayServer.WindowMode.Fullscreen);

        GetViewport().SetInputAsHandled();
    }
}
