using System.Collections.Generic;
using Godot;
using Fanganronpa.Core;

namespace Fanganronpa.UI;

/// <summary>
/// Disegna la pianta di un piano rispettando le <b>coordinate</b> delle stanze.
///
/// <para>Prima le stanze venivano impaccate in righe come parole in un paragrafo: andavano
/// a capo quando finiva lo spazio, e la pianta non somigliava a un edificio per quanto
/// giusto fosse l'ordine. Qui ogni stanza sta dove dice la sua <c>X,Y,W,H</c>, e la griglia
/// si allarga con il pannello: le celle cambiano larghezza, mai posto.</para>
/// </summary>
public partial class PlanGrid : Container
{
    /// <summary>Altezza di una cella della griglia, in pixel. Fissa: i piani scorrono.</summary>
    public const int CellHeight = 58;

    /// <summary>Spazio fra una stanza e l'altra. Metà per lato, così i muri hanno spessore.</summary>
    public const int Gap = 6;

    /// <summary>Larghezza minima di una cella: ci deve stare un segnalino coi suoi margini.</summary>
    public const int MinCellWidth = 62;

    private int _cols = MapData.SchoolGridWidth;
    private int _rows = MapData.SchoolGridHeight;

    private readonly List<(Control Node, Room Room)> _cells = new();

    /// <summary>Svuota la griglia e la prepara per un piano delle dimensioni date.</summary>
    public void Begin(int cols, int rows)
    {
        foreach (var (node, _) in _cells) node.QueueFree();
        _cells.Clear();

        _cols = Mathf.Max(1, cols);
        _rows = Mathf.Max(1, rows);

        UpdateMinimumSize();
    }

    /// <summary>Aggiunge una stanza. La posizione viene dalla stanza, non dall'ordine di arrivo.</summary>
    public void Place(Control node, Room room)
    {
        AddChild(node);
        _cells.Add((node, room));
        UpdateMinimumSize();
    }

    /// <summary>
    /// L'altezza di una cella: quella nominale, o quanto basta perché la stanza più
    /// esigente ci stia dentro.
    ///
    /// <para>Serve perché Godot non rimpicciolisce un figlio sotto il suo ingombro minimo:
    /// una cella che non ci sta nel proprio riquadro viene disegnata lo stesso, e sfonda
    /// quella accanto. Quindi è la griglia ad allargarsi, non la stanza a sbordare — ed è
    /// il motivo per cui questa misura non è una costante.</para>
    /// </summary>
    private float CellHeightNeeded()
    {
        float h = CellHeight;

        foreach (var (node, room) in _cells)
            h = Mathf.Max(h, (node.GetCombinedMinimumSize().Y + Gap) / Mathf.Max(1, room.H));

        return h;
    }

    public override Vector2 _GetMinimumSize() =>
        new(_cols * MinCellWidth, _rows * CellHeightNeeded());

    public override void _Notification(int what)
    {
        if (what == NotificationSortChildren) Arrange();
    }

    private void Arrange()
    {
        float cellW = Size.X / _cols;
        float cellH = CellHeightNeeded();

        foreach (var (node, room) in _cells)
        {
            var rect = new Rect2(
                room.X * cellW + Gap * 0.5f,
                room.Y * cellH + Gap * 0.5f,
                room.W * cellW - Gap,
                room.H * cellH - Gap);

            FitChildInRect(node, rect);
        }
    }
}
