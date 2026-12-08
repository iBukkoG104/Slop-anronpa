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
    /// <param name="cast">Serve solo a colorare i nomi dentro il testo.</param>
    public void Show(IReadOnlyList<SpokenThought> log, IReadOnlyList<CharacterDefinition> cast)
    {
        if (log.Count == _shown) return;
        _shown = log.Count;

        if (log.Count == 0)
        {
            _text.Text = $"[color={DimColor}]Ancora niente: la partita non è cominciata.[/color]";
            return;
        }

        var sb = new StringBuilder();

        // Dal più recente: quello che è appena successo sta in cima, dove si guarda.
        for (int i = log.Count - 1; i >= 0; i--)
        {
            var v = log[i];
            string colore = v.Who != null
                ? ThoughtBox.Hex(ThoughtBox.NameColor(v.Who))
                : ThoughtBox.Hex(Supervision.MonokumaColor);

            sb.Append($"[color={DimColor}]T{v.Turn}[/color]  ");
            sb.Append($"[b][color={colore}]{ThoughtBox.Escape(v.Speaker)}[/color][/b]\n");
            sb.Append(ThoughtBox.Colorize(v.Text, cast));
            if (i > 0) sb.Append("\n\n");
        }

        _text.Text = sb.ToString();

        // La voce nuova è in cima: si torna lì, altrimenti dopo ogni turno l'elenco resta
        // fermo a metà e sembra che non sia successo niente.
        _scroll.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, 0);
    }
}
