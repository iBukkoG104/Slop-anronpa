using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fanganronpa.Core.Llm;
using Fanganronpa.Data;

namespace Fanganronpa.Core;

/// <summary>
/// La risposta immediata di un personaggio nella chat privata: Monokuma ha detto una
/// cosa a lui solo, e lui replica adesso, fuori dal turno. Non è un pensiero di turno:
/// non muove nessuno e non tocca Rizzo-Flow — una battuta detta in privato al preside.
///
/// <para>Gira solo a turno fermo: la risposta scrive nella memoria del personaggio come
/// scriverebbe il turno, e le due cose non si devono sovrapporre. La guardia sta nella
/// schermata, la stessa degli annunci.</para>
/// </summary>
public static class ChatReply
{
    /// <summary>Quante righe di conversazione portare al modello, dall'ultima a ritroso.</summary>
    public const int RigheContesto = 12;

    /// <summary>Una battuta breve: la chat non è un pensiero di turno.</summary>
    public const int MaxTokens = 150;

    /// <summary>
    /// La richiesta di risposta: chi sei (il blocco del PromptBuilder, travestimento
    /// compreso) e la conversazione finora. Niente memoria né stanza: qui conta solo
    /// lo scambio in privato, che il personaggio ha già nella testa.
    /// </summary>
    public static LlmRequest Build(CharacterDefinition chi, IReadOnlyList<SpokenThought> scambi, string model = "")
    {
        var sb = new StringBuilder();

        sb.AppendLine("== CHI SEI ==");
        sb.AppendLine();
        sb.AppendLine(PromptBuilder.ChiSei(chi));

        sb.AppendLine();
        sb.AppendLine("== LA CONVERSAZIONE IN PRIVATO ==");
        sb.AppendLine();
        sb.AppendLine("Con Monokuma, il preside, sul canale privato della scuola:");
        sb.AppendLine();
        foreach (var v in scambi)
            sb.AppendLine($"{v.Speaker}: «{v.Text}»");

        sb.AppendLine();
        sb.AppendLine("Rispondi alla sua ultima frase con UNA battuta breve, detta come la direbbe");
        sb.AppendLine("il tuo personaggio. Solo la battuta: niente azioni, niente scene, niente nome.");

        return new LlmRequest
        {
            Model = model.Length > 0 ? model : AppSettings.CurrentModel,
            System = SystemPrompt(),
            User = sb.ToString(),
            Temperature = AppSettings.Temperature,
            MaxTokens = MaxTokens,
            Label = $"chat privata · {chi.Id}",
        };
    }

    /// <summary>Le istruzioni fisse della chat: la voce del personaggio, nient'altro.</summary>
    public static string SystemPrompt()
    {
        var sb = new StringBuilder();

        sb.AppendLine("Interpreti un personaggio in una simulazione narrativa in stile Danganronpa.");
        sb.AppendLine("Monokuma, il preside, ti ha appena scritto sul canale privato della scuola.");
        sb.AppendLine();
        sb.AppendLine("Il tuo compito è uno solo: la battuta con cui il tuo personaggio risponde.");
        sb.AppendLine("Regole, tutte vincolanti:");
        sb.AppendLine("- una battuta sola, breve: una o due frasi al massimo;");
        sb.AppendLine("- la dice il personaggio, con la sua voce e il suo carattere;");
        sb.AppendLine("- rispondi solo a quello che ti è stato detto, non inventare scene;");
        sb.AppendLine("- solo testo: niente formattazione, niente virgolette attorno alla battuta.");
        return sb.ToString();
    }

    /// <summary>
    /// Chiede la battuta al modello. Il fallimento è un risultato, come in tutto il
    /// resto del progetto: chi chiama decide cosa mostrare a chi guarda.
    /// </summary>
    public static async Task<LlmResult> AskAsync(
        CharacterDefinition chi, IReadOnlyList<SpokenThought> scambi, LlmProvider cloud,
        CancellationToken ct = default) =>
        await cloud.AskAsync(Build(chi, scambi), ct).ConfigureAwait(false);
}
