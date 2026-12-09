using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Fanganronpa.Core;

/// <summary>
/// Esito di una singola domanda. <b>Non</b> coincide con "ha risposto": una domanda può
/// tornare senza valore perché lo stato non contiene informazione sufficiente, e quella
/// è informazione utile (vedi <c>docs/01-azioni-e-sensori.md</c>, "Astensione").
/// </summary>
public enum RizzoStatus
{
    /// <summary>Risposta valida, i campi numerici sono popolati.</summary>
    Ok,

    /// <summary>Il modello si è astenuto: lo stato non dice abbastanza. I valori sono null.</summary>
    InsufficientEvidence,

    /// <summary>Stato non riconosciuto da questo client. Il testo originale è in <see cref="RizzoAnswer.RawStatus"/>.</summary>
    Unknown,
}

/// <summary>Una domanda da mettere nel blocco. Una domanda, <b>un solo criterio</b>: le domande
/// composite (due condizioni in OR) tornano misurabilmente indecise.</summary>
public abstract class RizzoQuestion
{
    /// <summary>Chiave con cui la risposta comparirà in <c>answers</c>.</summary>
    public required string Id { get; init; }

    /// <summary>La domanda, rivolta allo stato in terza persona.</summary>
    public required string Instructions { get; init; }

    /// <summary>
    /// Se falso, il modello è costretto a scegliere. Va messo a falso <b>solo</b> dove una
    /// risposta serve sempre (l'azione primaria); sui sensori l'astensione è informazione.
    /// Il default del server è "astensione permessa": verificato nel banco di prova, dove
    /// nessuna domanda dichiarava <c>policy</c> e alcune sono tornate astenute.
    /// </summary>
    public bool AllowAbstain { get; init; } = true;

    internal abstract string TypeName { get; }

    internal virtual JsonObject ToJson()
    {
        var o = new JsonObject
        {
            ["type"] = TypeName,
            ["instructions"] = Instructions,
        };
        // Emesso solo quando serve: il default del server è già true, e un campo
        // superfluo su un tipo che non lo prevede rischia un 422.
        if (!AllowAbstain)
            o["policy"] = new JsonObject { ["allow_abstain"] = false };
        return o;
    }
}

/// <summary>
/// Domanda sì/no. <b>Da non usare per decidere</b>: misurato, su due stati che differiscono
/// solo per i testimoni presenti, <c>intento_omicida</c> resta piatta (0.142 → 0.148).
/// Serve per fatti binari sullo stato, non per la volontà di un personaggio.
/// </summary>
public sealed class BooleanQuestion : RizzoQuestion
{
    public required string TrueDescription { get; init; }
    public required string FalseDescription { get; init; }

    internal override string TypeName => "boolean";

    internal override JsonObject ToJson()
    {
        var o = base.ToJson();
        o["true_description"] = TrueDescription;
        o["false_description"] = FalseDescription;
        return o;
    }
}

/// <summary>
/// Scala ordinata di livelli: il tipo di domanda su cui questo modello è forte, perché
/// valuta uno stato descritto da fatti. È il tipo di tutti i sensori.
/// </summary>
public sealed class ScoreQuestion : RizzoQuestion
{
    /// <summary>I livelli dal più basso al più alto. Cinque è la taglia usata dalla spec.</summary>
    public required IReadOnlyList<string> Levels { get; init; }

    internal override string TypeName => "score";

    internal override JsonObject ToJson()
    {
        var o = base.ToJson();
        var arr = new JsonArray();
        foreach (string l in Levels) arr.Add(l);
        o["levels"] = arr;
        return o;
    }
}

/// <summary>Una opzione di una <see cref="ChoiceQuestion"/>.</summary>
public sealed record ChoiceOption(string Id, string Description);

/// <summary>
/// Scelta fra opzioni. Le opzioni devono essere <b>solo quelle legali</b> in questo turno per
/// questo personaggio, e <b>sempre mescolate</b> con <see cref="Shuffled"/>: c'è bias di
/// posizione residuo.
/// </summary>
public sealed class ChoiceQuestion : RizzoQuestion
{
    public required IReadOnlyList<ChoiceOption> Options { get; init; }

    internal override string TypeName => "choice";

    /// <summary>Copia della domanda con le opzioni in ordine casuale. Da usare sempre.</summary>
    public ChoiceQuestion Shuffled(Random rng)
    {
        var list = Options.ToList();
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return new ChoiceQuestion
        {
            Id = Id,
            Instructions = Instructions,
            AllowAbstain = AllowAbstain,
            Options = list,
        };
    }

    internal override JsonObject ToJson()
    {
        var o = base.ToJson();
        var arr = new JsonArray();
        foreach (var opt in Options)
            arr.Add(new JsonObject { ["id"] = opt.Id, ["description"] = opt.Description });
        o["options"] = arr;
        return o;
    }
}

/// <summary>
/// La risposta a una domanda. I campi numerici sono <c>double?</c> di proposito: quando il
/// modello si astiene sono <c>null</c>, e il chiamante è costretto dal compilatore a dire
/// cosa fare in quel caso invece di leggere uno zero silenzioso.
/// </summary>
public sealed class RizzoAnswer
{
    public string Id { get; init; } = "";

    /// <summary>"boolean", "score" o "choice", come dichiarato dal server.</summary>
    public string Type { get; init; } = "";

    public RizzoStatus Status { get; init; }

    /// <summary>Lo stato come stringa originale, utile quando è <see cref="RizzoStatus.Unknown"/>.</summary>
    public string RawStatus { get; init; } = "";

    /// <summary>Token di input consumati da questa domanda. Il limite è 8192 e non c'è troncamento.</summary>
    public int InputTokens { get; init; }

    // --- boolean ---
    public bool? Value { get; init; }

    /// <summary>P(vero), rinormalizzata sulle due risposte disponibili.</summary>
    public double? ProbabilityTrue { get; init; }

    // --- score ---
    /// <summary>Valore atteso sulla scala, da 0 a <c>Levels.Count - 1</c>.</summary>
    public double? Score { get; init; }

    /// <summary>Lo stesso valore riportato a 0–1. È questo che entra nelle formule di policy.</summary>
    public double? NormalizedScore { get; init; }

    // --- choice ---
    /// <summary>L'opzione più probabile. <c>null</c> se astenuta.</summary>
    public string? Choice { get; init; }

    /// <summary>Probabilità per ciascuna opzione. Da qui si <b>campiona</b>, non si prende l'argmax.</summary>
    public IReadOnlyDictionary<string, double> Probabilities { get; init; }
        = new Dictionary<string, double>();

    /// <summary>Vero quando non c'è un valore utilizzabile.</summary>
    public bool Abstained => Status != RizzoStatus.Ok;

    /// <summary>Lo score normalizzato, oppure il ripiego dichiarato dal chiamante se astenuto.</summary>
    public double NormalizedOr(double fallback) => NormalizedScore ?? fallback;

    /// <summary>Campiona un'opzione dalla distribuzione. <c>null</c> se non ci sono probabilità.</summary>
    public string? Sample(Random rng)
    {
        if (Probabilities.Count == 0) return null;
        double total = Probabilities.Values.Sum();
        if (total <= 0) return null;
        double roll = rng.NextDouble() * total;
        foreach (var kv in Probabilities)
        {
            roll -= kv.Value;
            if (roll <= 0) return kv.Key;
        }
        return Probabilities.Keys.Last();
    }

    public override string ToString() => Type switch
    {
        "boolean" => $"{Id}: {Value?.ToString() ?? "—"} P={ProbabilityTrue?.ToString("F3") ?? "—"}",
        "score" => $"{Id}: {NormalizedScore?.ToString("F3") ?? "—"}",
        "choice" => $"{Id}: {Choice ?? "—"}",
        _ => $"{Id}: {RawStatus}",
    };
}

/// <summary>Tempi e dimensioni riportati dal server. Tutto nullable: è diagnostica, non logica.</summary>
public sealed record RizzoTiming(double? TotalSeconds, double? PrefillSeconds, int? SharedPrefixTokens);

/// <summary>Il blocco di risposte a una richiesta.</summary>
public sealed class RizzoDecisions
{
    public IReadOnlyDictionary<string, RizzoAnswer> Answers { get; init; }
        = new Dictionary<string, RizzoAnswer>();

    public RizzoTiming Timing { get; init; } = new(null, null, null);

    /// <summary>Il massimo dei token di input fra le domande. Va confrontato con il budget di contesto.</summary>
    public int MaxInputTokens => Answers.Count == 0 ? 0 : Answers.Values.Max(a => a.InputTokens);

    /// <summary>Le domande che si sono astenute. Un blocco con molte astensioni è un blocco mal costruito.</summary>
    public IEnumerable<RizzoAnswer> Abstentions => Answers.Values.Where(a => a.Abstained);

    public RizzoAnswer? this[string id] => Answers.TryGetValue(id, out var a) ? a : null;
}

/// <summary>Il server ha rifiutato o non ha risposto. Il messaggio contiene il corpo, che spiega il perché.</summary>
public sealed class RizzoException : Exception
{
    public HttpStatusCode? StatusCode { get; }

    public RizzoException(string message, HttpStatusCode? status = null, Exception? inner = null)
        : base(message, inner) => StatusCode = status;
}

/// <summary>
/// Client del server Rizzo-Flow locale.
///
/// <para><b>Rizzo-Flow fa da sensori, il programma madre fa da policy.</b> Questo client non
/// decide niente: manda uno stato e un blocco di domande, e restituisce numeri. Le decisioni
/// le compone <c>IntentPolicy</c> con una formula esplicita. Vedi <c>docs/01-azioni-e-sensori.md</c>.</para>
///
/// <para>Due vincoli che questo client applica da sé, perché violarli è un anti-pattern
/// documentato del repo Rizzo-Flow:</para>
/// <list type="bullet">
///   <item><b>Una richiesta per personaggio per turno</b>, con tutte le domande dentro: il
///   prefill dello stato è condiviso fra le domande. Una richiesta per domanda rifà il
///   prefill ogni volta.</item>
///   <item><b>Richieste in serie.</b> Il server è stateless e serializza comunque; il
///   parallelismo utile è quello <i>dentro</i> la richiesta. Un lucchetto interno garantisce
///   che anche un chiamante distratto non apra 15 richieste insieme.</item>
/// </list>
///
/// <para>Non chiedergli <b>aritmetica</b>: è una debolezza documentata (ha risposto che 60
/// giorni non sono più di 30, con p = 0.75). I confronti di orari e adiacenze li precalcola
/// il madre e li mette in <c>fatti_oggettivi</c>; Rizzo valuta solo quanto sono sospetti.</para>
/// </summary>
public sealed class RizzoClient : IDisposable
{
    public const string DefaultEndpoint = "http://127.0.0.1:8017/v1/decisions";

    /// <summary>Limite di domande per richiesta imposto dal server.</summary>
    public const int MaxQuestionsPerRequest = 64;

    /// <summary>
    /// Budget di contesto del server (<c>--ctx</c>). <b>Nulla viene troncato</b>: oltre il
    /// limite la richiesta è un 422. Con 15 personaggi e omicidi multipli si sfonda: serve
    /// la memoria a due livelli.
    /// </summary>
    public const int ContextBudgetTokens = 8192;

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _endpoint;

    /// <summary>Numero di richieste completate, per la diagnostica a fine round.</summary>
    public int RequestCount { get; private set; }

    /// <summary>Secondi di inferenza accumulati. Un round di 15 personaggi misurava ≈ 41 s.</summary>
    public double TotalInferenceSeconds { get; private set; }

    public RizzoClient(string endpoint = DefaultEndpoint, HttpClient? http = null, TimeSpan? timeout = null)
    {
        _endpoint = endpoint;
        _ownsHttp = http == null;
        _http = http ?? new HttpClient();
        if (_ownsHttp)
            _http.Timeout = timeout ?? TimeSpan.FromSeconds(300);
    }

    /// <summary>
    /// Manda uno stato e un blocco di domande, una sola volta, e attende i numeri.
    /// </summary>
    /// <param name="state">
    /// Lo stato del personaggio: <c>personaggio</c>, <c>memoria_lungo_termine</c>,
    /// <c>contesto_precedente</c>, <c>contesto_attuale</c>, <c>ultimo_pensiero</c>,
    /// <c>fatti_oggettivi</c>. Va scritto come <b>fatti descrittivi</b>: le istruzioni
    /// ("sei paranoico, agisci di conseguenza") vengono ignorate per design.
    /// </param>
    /// <param name="questions">Il blocco completo del turno. Mescolare le <c>choice</c> prima di passarle.</param>
    public async Task<RizzoDecisions> AskAsync(
        JsonObject state,
        IReadOnlyList<RizzoQuestion> questions,
        CancellationToken ct = default)
    {
        if (questions.Count == 0)
            throw new ArgumentException("Blocco di domande vuoto.", nameof(questions));
        if (questions.Count > MaxQuestionsPerRequest)
            throw new ArgumentException(
                $"{questions.Count} domande: il server ne accetta {MaxQuestionsPerRequest} per richiesta.",
                nameof(questions));

        var duplicate = questions.GroupBy(q => q.Id).FirstOrDefault(g => g.Count() > 1);
        if (duplicate != null)
            throw new ArgumentException($"Domanda duplicata nel blocco: \"{duplicate.Key}\".", nameof(questions));

        string body = BuildRequestJson(state, questions).ToJsonString();
        string chi = state["personaggio"]?["nome"]?.ToString() ?? "";
        GameLog.DetailRaw("rizzo.richiesta", chi, body);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            HttpResponseMessage resp;
            try
            {
                resp = await _http.PostAsync(_endpoint, content, ct).ConfigureAwait(false);
            }
            catch (HttpRequestException e)
            {
                throw new RizzoException(
                    $"Server Rizzo-Flow non raggiungibile su {_endpoint}. " +
                    "Avviarlo con: cd ~/AI/rizzo-flow && uv run rizzo serve --device vulkan", null, e);
            }
            catch (TaskCanceledException e) when (!ct.IsCancellationRequested)
            {
                throw new RizzoException($"Timeout dal server Rizzo-Flow su {_endpoint}.", null, e);
            }

            using (resp)
            {
                string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                GameLog.DetailRaw($"rizzo.risposta.{(int)resp.StatusCode}", chi, text);

                if (resp.StatusCode == HttpStatusCode.UnprocessableEntity)
                    throw new RizzoException(
                        // Il corpo per primo: dice sempre la causa vera. Le due cause
                        // tipiche sono un id di opzione fuori pattern e il contesto
                        // sfondato, e indovinare la seconda quando era la prima manda a
                        // cercare nel posto sbagliato.
                        $"422 dal server, richiesta rifiutata: {Truncate(text, 600)} "
                        + $"(stato: {state.ToJsonString().Length} byte, {questions.Count} domande; "
                        + $"se parla di token, è il contesto di {ContextBudgetTokens} che non tronca)",
                        resp.StatusCode);

                if (!resp.IsSuccessStatusCode)
                    throw new RizzoException(
                        $"HTTP {(int)resp.StatusCode} dal server Rizzo-Flow: {Truncate(text, 600)}", resp.StatusCode);

                var parsed = ParseResponse(text);
                RequestCount++;
                TotalInferenceSeconds += parsed.Timing.TotalSeconds ?? 0;
                return parsed;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Costruisce il corpo della richiesta. Pubblica perché <c>HeadlessCheck</c> ne verifica
    /// la forma senza bisogno del server attivo.
    /// </summary>
    public static JsonObject BuildRequestJson(JsonObject state, IReadOnlyList<RizzoQuestion> questions)
    {
        var qs = new JsonObject();
        foreach (var q in questions)
            qs[q.Id] = q.ToJson();

        return new JsonObject
        {
            ["state"] = state.DeepClone().AsObject(),
            ["questions"] = qs,
            // "shared": un solo prefill dello stato per tutte le domande. È il punto
            // dell'avere una richiesta sola.
            ["mode"] = "shared",
        };
    }

    /// <summary>
    /// Legge la risposta del server. Tollerante per scelta: un campo mancante diventa
    /// <c>null</c> e la domanda risulta astenuta, non un'eccezione che fa cadere il turno.
    /// Pubblica per poter essere verificata offline su risposte registrate.
    /// </summary>
    public static RizzoDecisions ParseResponse(string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException e)
        {
            throw new RizzoException($"Risposta non è JSON: {Truncate(json, 300)}", null, e);
        }

        using (doc)
        {
            var root = doc.RootElement;
            var answers = new Dictionary<string, RizzoAnswer>();

            if (root.TryGetProperty("answers", out var ans) && ans.ValueKind == JsonValueKind.Object)
                foreach (var prop in ans.EnumerateObject())
                    answers[prop.Name] = ParseAnswer(prop.Name, prop.Value);

            RizzoTiming timing = new(null, null, null);
            if (root.TryGetProperty("timing", out var t) && t.ValueKind == JsonValueKind.Object)
                timing = new RizzoTiming(
                    ReadDouble(t, "total_seconds"),
                    ReadDouble(t, "prefill_seconds"),
                    (int?)ReadDouble(t, "shared_prefix_tokens"));

            return new RizzoDecisions { Answers = answers, Timing = timing };
        }
    }

    private static RizzoAnswer ParseAnswer(string id, JsonElement e)
    {
        string raw = e.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.String
            ? s.GetString() ?? ""
            : "";

        var status = raw switch
        {
            "ok" => RizzoStatus.Ok,
            "insufficient_evidence" => RizzoStatus.InsufficientEvidence,
            "" => RizzoStatus.Unknown,
            _ => RizzoStatus.Unknown,
        };

        var probs = new Dictionary<string, double>();
        if (e.TryGetProperty("probabilities", out var p) && p.ValueKind == JsonValueKind.Object)
            foreach (var kv in p.EnumerateObject())
                if (kv.Value.ValueKind == JsonValueKind.Number)
                    probs[kv.Name] = kv.Value.GetDouble();

        bool? value = null;
        if (e.TryGetProperty("value", out var v))
            value = v.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => null,
            };

        return new RizzoAnswer
        {
            Id = id,
            Type = e.TryGetProperty("type", out var ty) && ty.ValueKind == JsonValueKind.String
                ? ty.GetString() ?? "" : "",
            Status = status,
            RawStatus = raw,
            InputTokens = (int?)ReadDouble(e, "input_tokens") ?? 0,
            Value = value,
            ProbabilityTrue = ReadDouble(e, "probability_true_given_available"),
            Score = ReadDouble(e, "score"),
            NormalizedScore = ReadDouble(e, "normalized_score"),
            Choice = e.TryGetProperty("choice", out var c) && c.ValueKind == JsonValueKind.String
                ? c.GetString() : null,
            Probabilities = probs,
        };
    }

    private static double? ReadDouble(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..max] + "…";

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
        _gate.Dispose();
    }
}
