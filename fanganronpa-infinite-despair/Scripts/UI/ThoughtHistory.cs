using System.Collections.Generic;
using System.Text;
using Godot;
using Fanganronpa.Core;
using Fanganronpa.Data;

namespace Fanganronpa.UI;

/// <summary>
/// La cronaca: tutto quello che è stato pensato e annunciato, dal più recente.
///
/// <para>La finestra in basso mostra <b>un</b> pensiero per volta, e un turno da sedici
/// personaggi ne produce sedici: senza questo elenco quindici scorrono via e nessuno li
/// legge. Qui restano, col numero di turno davanti, finché la partita dura.</para>
///
/// <para>Pensieri e battute stanno nello stesso elenco e si distinguono a vista: il
/// pensiero lo sa solo chi l'ha pensato, la battuta l'ha sentita anche l'altro.</para>
///
/// <para>È un solo <c>RichTextLabel</c> e non una riga per voce: a venti turni le voci
/// sono trecento, e trecento nodi ricostruiti a ogni aggiornamento della schermata si
/// sentono. Si riscrive solo quando il numero di voci cambia davvero.</para>
/// </summary>
public partial class ThoughtHistory : VBoxContainer
{
    private const string DimColor = "#6c6c80";

    private RichTextLabel _text = null!;
    private ScrollContainer _scroll = null!;

    /// <summary>Quante voci sono già scritte. −1 = mai scritto niente.</summary>
    private int _shown = -1;

    public static ThoughtHistory Create()
    {
        var h = new ThoughtHistory
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Name = "ThoughtHistory",
        };
        h.AddThemeConstantOverride("separation", 6);

        var titolo = new Label { Text = "Pensieri passati", ThemeTypeVariation = "LabelH3" };
        h.AddChild(titolo);

        h._scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        h.AddChild(h._scroll);

        h._text = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        h._scroll.AddChild(h._text);

        return h;
    }

    /// <summary>
    /// Riscrive l'elenco, se c'è qualcosa di nuovo da scrivere.
    /// </summary>
    /// <param name="log">La cronaca, in ordine di accadimento: la più vecchia per prima.</param>
    /// <param name="count">
    /// Quante voci mostrare, dalla prima. La cronaca si riempie tutta insieme mentre i
    /// pensieri arrivano, ma a video escono una ogni tanto: è la schermata a tenere il
    /// segno, e lo passa qui. Oltre la lunghezza del registro vale la lunghezza.
    /// </param>
    /// <param name="cast">Serve solo a colorare i nomi dentro il testo.</param>
    public void Show(IReadOnlyList<SpokenThought> log, int count, IReadOnlyList<CharacterDefinition> cast)
    {
        count = Mathf.Clamp(count, 0, log.Count);
        if (count == _shown) return;
        _shown = count;

        if (count == 0)
        {
            _text.Text = $"[color={DimColor}]Ancora niente: la partita non è cominciata.[/color]";
            return;
        }

        var sb = new StringBuilder();

        // Dal più recente: quello che è appena successo sta in cima, dove si guarda.
        for (int i = count - 1; i >= 0; i--)
        {
            var v = log[i];
            string colore = v.Who != null
                ? ThoughtBox.Hex(ThoughtBox.NameColor(v.Who))
                : ThoughtBox.Hex(Supervision.MonokumaColor);

            sb.Append($"[color={DimColor}]T{v.Turn}[/color]  ");
            sb.Append($"[b][color={colore}]{ThoughtBox.Escape(v.Speaker)}[/color][/b]");

            // Una battuta si vede che è detta: a chi, e fra virgolette. È l'unica cosa
            // della cronaca che un altro personaggio ha sentito davvero. Nella chat
            // privata le risposte tornano a Monokuma, che non è un personaggio ma il
            // destinatario si vede lo stesso.
            if (v.Spoken && v.To != null)
                sb.Append($" [color={DimColor}]→[/color] "
                        + $"[color={ThoughtBox.Hex(ThoughtBox.NameColor(v.To))}]"
                        + $"{ThoughtBox.Escape(v.To.DisplayName)}[/color]");
            else if (v.Privato && v.Who != null)
                sb.Append($" [color={DimColor}]→[/color] "
                        + $"[color={ThoughtBox.Hex(Supervision.MonokumaColor)}]Monokuma[/color]");

            sb.Append('\n');
            sb.Append(v.Spoken
                ? $"[i]«{ThoughtBox.Colorize(v.Text, cast)}»[/i]"
                : ThoughtBox.Colorize(v.Text, cast));

            if (i > 0) sb.Append("\n\n");
        }

        _text.Text = sb.ToString();

        // La voce nuova è in cima: si torna lì, altrimenti dopo ogni turno l'elenco resta
        // fermo a metà e sembra che non sia successo niente.
        _scroll.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, 0);
    }
}
