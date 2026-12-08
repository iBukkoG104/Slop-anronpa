using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Fanganronpa.Data;

namespace Fanganronpa.Core;

/// <summary>
/// Lo stato e il blocco di domande per Rizzo-Flow, costruiti dal programma madre.
///
/// <para>È il gemello di <see cref="PromptBuilder"/>, per l'altro stadio. La differenza non
/// è di forma ma di <b>mestiere</b>: al modello cloud si chiede chi è il personaggio e cosa
/// vuole; a Rizzo si chiede <i>com'è fatta la situazione</i>. Mai cosa decide — misurato:
/// «decide di uccidere?» resta piatta (0.142 contro 0.148), «quanto è sorvegliata la
/// stanza?» reagisce 3.7×.</para>
///
/// <para>Due regole che valgono per tutto ciò che si scrive qui dentro:</para>
/// <list type="bullet">
/// <item><b>Fatti descrittivi, mai istruzioni.</b> «Ha un passato di scatti d'ira» funziona,
/// «sei paranoico, agisci di conseguenza» viene ignorato per design.</item>
/// <item><b>Niente aritmetica.</b> Rizzo ha risposto che 60 giorni non sono più di 30 con
/// p = 0.75. I confronti li fa la madre e li mette in <c>fatti_oggettivi</c> già risolti.</item>
/// </list>
/// </summary>
public static class RizzoTurn
{
    /// <summary>Gli argomenti di una conversazione, da <c>docs/01</c>.</summary>
    public static readonly IReadOnlyList<ChoiceOption> Topics = new[]
    {
        new ChoiceOption("se_stesso", "Parla di sé."),
        new ChoiceOption("sospetti", "Parla di chi sospetta."),
        new ChoiceOption("mappa_e_uscite", "Parla della scuola, delle stanze e delle vie d'uscita."),
        new ChoiceOption("banalita", "Parla del più e del meno."),
    };

    /// <summary>
    /// Quante volte di fila si può non fare niente prima che <c>resta</c> e
    /// <c>appostati</c> spariscano dalle opzioni. Rizzo ha un bias verso l'inazione:
    /// senza questo, un personaggio con pensieri vaghi si pianta in una stanza per tutta
    /// la partita — misurato su tre run, 29 azioni su 48 erano «non fa niente».
    ///
    /// <para>Era 3, ed erano troppe: tre turni fermi sono mezza giornata in cui non
    /// succede niente. Parlare e seguire <b>non</b> contano come stare fermi (vedi
    /// <c>TurnLoop.Apply</c>), quindi stringere qui non spezza le conversazioni.</para>
    /// </summary>
    public const int MaxStillTurns = 2;

    /// <summary>
    /// L'argomento in parole, per i ricordi e per il registro. Gli id vanno a Rizzo, le
    /// parole alle persone: «parla con Kyoko di chi sospetta» si legge, «di sospetti» no.
    /// </summary>
    public static string TopicWords(string id) => id switch
    {
        "se_stesso" => "sé stesso",
        "sospetti" => "chi sospetta",
        "mappa_e_uscite" => "la scuola e le vie d'uscita",
        "banalita" => "cose di poco conto",
        _ => id.Length > 0 ? id : "niente in particolare",
    };

    // ---------------------------------------------------------------- stato

    /// <summary>
    /// Lo stato del personaggio. <paramref name="memoryBudget"/> è quanto spazio resta alla
    /// memoria: il contesto è 8192 token e <b>nulla viene troncato</b>, oltre è un 422 e il
    /// turno si perde.
    /// </summary>
    public static JsonObject BuildState(
        Participant self, TurnContext ctx, CharacterMemory memory, int memoryBudget)
    {
        var def = self.Character;

        var persona = new JsonObject
        {
            // Il nome che usa lui, non quello vero: Rizzo valuta la situazione come la vive
            // il personaggio, e un travestito vive la propria copertura.
            ["nome"] = def.DisplayName,
        };

        if (def.DisplayUltimate.Length > 0) persona["titolo"] = def.DisplayUltimate;
        if (def.Description.Length > 0) persona["descrizione"] = def.Description.Trim();
        if (def.Behaviour.Length > 0) persona["carattere"] = def.Behaviour.Trim();

        var state = new JsonObject
        {
            ["personaggio"] = persona,
            ["contesto_attuale"] = CurrentContext(ctx),
            ["fatti_oggettivi"] = Facts(self, ctx),
        };

        if (self.PreviousNote.Length > 0) state["contesto_precedente"] = self.PreviousNote;
        if (ctx.LastThought.Length > 0) state["ultimo_pensiero"] = ctx.LastThought;

        string ricordi = memory.Render(
            Math.Max(0, memoryBudget),
            ctx.Phase is Phase.Investigation or Phase.Trial);

        if (ricordi.Length > 0) state["memoria_lungo_termine"] = ricordi;

        return state;
    }

    /// <summary>Quanto spazio resta alla memoria, misurato sullo stato senza memoria.</summary>
    public static int MemoryBudgetFor(Participant self, TurnContext ctx, IReadOnlyList<RizzoQuestion> questions)
    {
        var senza = BuildState(self, ctx, new CharacterMemory(self.Character.Id), 0);
        int statoTokens = TokenBudget.Estimate(senza.ToJsonString());
        int domandeTokens = TokenBudget.Estimate(string.Join(" ", questions.Select(q => q.Instructions)));

        return TokenBudget.RizzoContext - TokenBudget.RizzoHeadroom - statoTokens - domandeTokens;
    }

    private static string CurrentContext(TurnContext ctx)
    {
        var sb = new StringBuilder();
        sb.Append($"Capitolo {ctx.Chapter}, turno {ctx.Turn}. ");
        sb.Append($"Si trova in {ctx.RoomName} ({ctx.FloorName}). ");

        if (ctx.RoomDescription.Length > 0) sb.Append(ctx.RoomDescription.Trim()).Append(' ');

        sb.Append(ctx.Present.Count > 0
            ? $"Nella stanza ci sono anche: {string.Join(", ", ctx.Present.Select(p => p.DisplayName))}. "
            : "Nella stanza non c'è nessun altro. ");

        string cose = PromptBuilder.AffordanceWords(ctx.Affordances);
        if (cose.Length > 0) sb.Append($"Nella stanza ci sono: {cose}. ");

        foreach (string nota in ctx.RoomNotes) sb.Append(nota.TrimEnd('.')).Append(". ");

        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// I fatti che la madre ha già risolto. Qui non si chiede niente: si <b>dichiara</b>,
    /// perché i confronti e i conteggi Rizzo non li sa fare.
    /// </summary>
    private static JsonObject Facts(Participant self, TurnContext ctx) => new()
    {
        ["persone_presenti"] = ctx.Present.Count,
        ["uscite_dalla_stanza"] = ctx.Reachable.Count,
        ["arma_disponibile_in_stanza"] = ctx.Affordances.HasFlag(Affordance.Weapon),
        ["stanza_insonorizzata"] = ctx.Affordances.HasFlag(Affordance.Soundproof),
        ["stanza_sorvegliata"] = ctx.Affordances.HasFlag(Affordance.Surveillance),
        ["turni_di_fila_senza_fare_niente"] = self.StillTurns,
    };

    // ---------------------------------------------------------------- domande

    /// <summary>
    /// Il blocco del turno: azione primaria, sotto-domande e sensori, tutto in <b>una</b>
    /// richiesta perché il prefill dello stato è condiviso. Una richiesta per domanda è un
    /// anti-pattern esplicito del repo di Rizzo-Flow.
    ///
    /// <para>Le <c>choice</c> escono già mescolate: c'è un bias di posizione residuo.</para>
    /// </summary>
    public static List<RizzoQuestion> BuildQuestions(Participant self, TurnContext ctx, Random rng)
    {
        var questions = new List<RizzoQuestion>();

        // Serve sempre un'azione: l'astensione lascerebbe il turno senza decisione.
        Add(questions, rng, "azione", "Quale azione compie il personaggio adesso?",
            LegalActions(self, ctx));

        Add(questions, rng, "destinazione", "Se si sposta, in quale stanza va?",
            ctx.Reachable.Select(r => new ChoiceOption(r.Id, $"Va in {r.Name}.")).ToList());

        if (ctx.Present.Count > 0)
        {
            Add(questions, rng, "bersaglio_sociale", "Se parla con qualcuno, con chi parla?",
                ctx.Present.Select(p => new ChoiceOption(p.Id, $"Parla con {p.DisplayName}.")).ToList());

            Add(questions, rng, "argomento", "Se parla, di cosa parla?", Topics);
        }

        // I sensori: qui l'astensione è informazione, quindi resta permessa.
        questions.Add(new ScoreQuestion
        {
            Id = "qualita_occasione",
            Instructions = "Quanto è non sorvegliata questa stanza in questo momento?",
            Levels = new[]
            {
                "È sotto gli occhi di tutti.",
                "Ci passa gente di continuo.",
                "Qualcuno potrebbe arrivare.",
                "È quasi sempre deserta.",
                "Nessuno può vedere cosa succede qui.",
            },
        });

        questions.Add(new ScoreQuestion
        {
            Id = "stato_emotivo",
            Instructions = "Quanto è agitato il personaggio in questo momento?",
            Levels = new[]
            {
                "Calmo.", "Un po' teso.", "Nervoso.", "Molto agitato.", "Terrorizzato.",
            },
        });

        return questions;
    }

    /// <summary>
    /// Aggiunge una domanda a scelta <b>solo se ha almeno due opzioni</b>.
    ///
    /// <para>Il server rifiuta con un 422 una <c>choice</c> con una sola opzione, e il 422
    /// butta via l'<i>intera</i> richiesta: basta una domanda mal formata perché quel
    /// personaggio perda il turno. Succede davvero e spesso — dalla propria camera si
    /// raggiunge solo il corridoio, e in una stanza in due c'è un solo interlocutore.</para>
    ///
    /// <para>Quando l'opzione è una sola non c'è niente da decidere: la applica la madre,
    /// vedi <c>TurnLoop.Interpret</c>. Chiedere a un modello di scegliere fra una cosa sola
    /// sarebbe comunque spendere un turno di inferenza per una risposta già nota.</para>
    /// </summary>
    private static void Add(
        List<RizzoQuestion> questions, Random rng, string id, string instructions,
        IReadOnlyList<ChoiceOption> options)
    {
        if (options.Count < 2) return;

        questions.Add(new ChoiceQuestion
        {
            Id = id,
            Instructions = instructions,
            AllowAbstain = false,
            Options = options,
        }.Shuffled(rng));
    }

    /// <summary>
    /// Le azioni <b>legali</b> per questo personaggio adesso. Le opzioni sono sempre e solo
    /// queste: offrirne una che la madre non sa applicare produce un turno che non succede,
    /// senza che niente segnali l'errore.
    ///
    /// <para>Per questo mancano <c>prendi</c> ed <c>esamina</c>: non esistono ancora oggetti
    /// (punto 7). E manca <c>uccidi</c>, che non è una dimenticanza ma il progetto —
    /// chiederlo a Rizzo dà p = 0.0006, l'omicidio lo decide la policy della madre.</para>
    /// </summary>
    public static List<ChoiceOption> LegalActions(Participant self, TurnContext ctx)
    {
        var opts = new List<ChoiceOption>();

        if (ctx.Reachable.Count > 0)
            opts.Add(new ChoiceOption("muovi", "Lascia questa stanza e va in un'altra."));

        if (ctx.Present.Count > 0)
        {
            opts.Add(new ChoiceOption("parla", "Attacca discorso con qualcuno che è qui."));
            opts.Add(new ChoiceOption("segui", "Sta dietro a qualcuno che è qui."));
        }

        // Le tre che lasciano il personaggio dov'è. Il bias verso l'inazione e'
        // documentato: dopo MaxStillTurns turni senza far niente spariscono tutte,
        // altrimenti ci si pianta in una stanza per tutta la partita. Anche
        // <c>perquisisci</c>, che sembra attiva ma non lo e': in esplorazione non c'e'
        // ancora niente da trovare (punto 7), quindi frugare per la terza volta nella
        // stessa stanza e' solo un modo di non decidere. In investigazione invece e' il
        // mestiere, e li' resta.
        bool fermoDaTroppo = self.StillTurns >= MaxStillTurns && ctx.Phase != Phase.Investigation;

        // Se non resta nient'altro, si tengono: una lista vuota non e' una scelta, e il
        // personaggio si ritroverebbe a «resta» per ripiego della madre.
        if (!fermoDaTroppo || opts.Count == 0)
        {
            opts.Add(new ChoiceOption("perquisisci", "Cerca sistematicamente qualcosa in questa stanza."));
            opts.Add(new ChoiceOption("appostati", "Resta qui senza farsi notare, per vedere chi passa."));
            opts.Add(new ChoiceOption("resta", "Rimane qui senza fare niente di particolare."));
        }

        return opts;
    }
}
