using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Fanganronpa.Core.Llm;

/// <summary>
/// Il formato <c>chat/completions</c> di OpenAI, che ormai parlano quasi tutti: OpenAI,
/// OpenRouter, Groq, Ollama e qualunque server compatibile (vLLM, LM Studio, llama.cpp).
/// Cambiano l'indirizzo e la chiave, non la forma dei messaggi.
/// </summary>
public class OpenAiCompatibleProvider : LlmProvider
{
    public OpenAiCompatibleProvider(LlmProviderConfig config, string? apiKey = null, HttpClient? http = null)
        : base(config, apiKey, http) { }

    protected override string Endpoint(LlmRequest req) => $"{Config.BaseUrl}/chat/completions";

    protected override void Authenticate(HttpRequestMessage msg, string apiKey)
    {
        // I server locali accettano anche nessuna chiave: non si manda un header vuoto.
        if (apiKey.Length > 0)
            msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
    }

    protected override JsonObject BuildBody(LlmRequest req) =>
        BuildBodyFor(req, Config.ReasoningEffort);

    /// <summary>Esposto perché i test possano verificare la forma della richiesta senza rete.</summary>
    public static JsonObject BuildBodyFor(LlmRequest req, string reasoningEffort = "")
    {
        var messages = new JsonArray();

        if (req.System.Length > 0)
            messages.Add(new JsonObject { ["role"] = "system", ["content"] = req.System });

        messages.Add(new JsonObject { ["role"] = "user", ["content"] = req.User });

        var body = new JsonObject
        {
            ["model"] = req.Model,
            ["messages"] = messages,
            ["temperature"] = req.Temperature,
            ["max_tokens"] = req.MaxTokens,
        };

        if (req.Json)
            body["response_format"] = new JsonObject { ["type"] = "json_object" };

        // Vedi LlmProviderConfig.ReasoningEffort: sui server locali spegne il ragionamento,
        // che altrimenti si mangia tutto il budget senza arrivare alla risposta.
        if (reasoningEffort.Length > 0)
            body["reasoning_effort"] = reasoningEffort;

        return body;
    }

    /// <summary>
    /// Su Ollama, scarica il modello dalla VRAM: <c>keep_alive: 0</c> su <c>/api/generate</c>.
    /// Non è l'API compatibile OpenAI — quella non ha modo di dirlo — quindi vale solo per
    /// Ollama, e l'indirizzo si ricava togliendo il <c>/v1</c> finale.
    ///
    /// <para>Un guasto qui non è un guasto del turno: al peggio il modello resta caricato
    /// e il turno dopo è lento. Si tace e si va avanti.</para>
    /// </summary>
    public override async Task ReleaseAsync(string model, CancellationToken ct = default)
    {
        if (Config.Id != LlmProviderId.Ollama || model.Length == 0) return;

        string radice = Config.BaseUrl.EndsWith("/v1", StringComparison.Ordinal)
            ? Config.BaseUrl[..^3]
            : Config.BaseUrl;

        var corpo = new JsonObject { ["model"] = model, ["keep_alive"] = 0 };

        try
        {
            using var msg = new HttpRequestMessage(HttpMethod.Post, $"{radice}/api/generate")
            {
                Content = new StringContent(corpo.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            using var _ = await Http.SendAsync(msg, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException) { }
        catch (TaskCanceledException) { }
    }

    protected override (string, int, int, string?) ParseBody(string json) => ParseBodyFor(json);

    /// <summary>Esposto per i test: legge una risposta registrata senza toccare la rete.</summary>
    public static (string Text, int PromptTokens, int CompletionTokens, string? InlineError)
        ParseBodyFor(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        // Alcuni gateway rispondono 200 con l'errore nel corpo: va riconosciuto, altrimenti
        // sembra una risposta vuota e si perde la ragione del guasto.
        if (root.TryGetProperty("error", out var err))
        {
            string m = err.ValueKind == JsonValueKind.String
                ? err.GetString() ?? "errore senza messaggio"
                : FirstString(err, "message");
            return ("", 0, 0, m.Length > 0 ? m : "errore senza messaggio");
        }

        int pin = 0, pout = 0;
        if (root.TryGetProperty("usage", out var usage))
        {
            pin = ReadInt(usage, "prompt_tokens");
            pout = ReadInt(usage, "completion_tokens");
        }

        if (!root.TryGetProperty("choices", out var choices)
            || choices.ValueKind != JsonValueKind.Array
            || choices.GetArrayLength() == 0)
            return ("", pin, pout, null);

        var first = choices[0];
        if (!first.TryGetProperty("message", out var message))
            return ("", pin, pout, null);

        // Alcuni modelli di ragionamento mettono il testo in "content", altri lo lasciano
        // vuoto e riempiono "reasoning": si accetta quello che c'è.
        string text = FirstString(message, "content");

        if (text.Length == 0)
        {
            string reasoning = FirstString(message, "reasoning");

            // Il caso che conta davvero: il modello ha speso tutto il budget a ragionare e
            // non è mai arrivato alla risposta. Prendere il ragionamento per buono fa
            // peggio del guasto: il monologo del personaggio diventa il modello che discute
            // con sé stesso, in inglese, e sembra che vada tutto bene. Misurato: lfm3 con
            // 1024 token non risponde mai, con 3000 risponde in JSON pulito.
            if (reasoning.Length > 0 && FirstString(first, "finish_reason") == "length")
                return ("", pin, pout,
                    "il modello ha finito i token mentre ragionava, senza arrivare alla "
                    + "risposta: alza «token massimi» nelle Opzioni");

            text = reasoning;
        }

        return (text.Trim(), pin, pout, null);
    }

    public override async Task<IReadOnlyList<LlmModelInfo>> ListModelsAsync(CancellationToken ct = default)
    {
        using var msg = new HttpRequestMessage(HttpMethod.Get, $"{Config.BaseUrl}/models");
        Authenticate(msg, ResolveApiKey(Config) ?? "");

        using var res = await Http.SendAsync(msg, ct).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode) return Array.Empty<LlmModelInfo>();

        return ParseModels(await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
    }

    /// <summary>
    /// Legge l'elenco dei modelli. OpenRouter aggiunge contesto e prezzi; gli altri danno
    /// solo gli id, e i campi in più restano a zero.
    /// </summary>
    public static IReadOnlyList<LlmModelInfo> ParseModels(string json)
    {
        var list = new List<LlmModelInfo>();

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var m in data.EnumerateArray())
        {
            string id = FirstString(m, "id");
            if (id.Length == 0) continue;

            double pin = 0, pout = 0;
            if (m.TryGetProperty("pricing", out var pr))
            {
                // OpenRouter li dà come stringhe, in dollari per singolo token.
                pin = ReadPrice(pr, "prompt") * 1_000_000;
                pout = ReadPrice(pr, "completion") * 1_000_000;
            }

            list.Add(new LlmModelInfo(
                id,
                FirstString(m, "name"),
                ReadInt(m, "context_length"),
                pin, pout));
        }

        return list;
    }

    private static double ReadPrice(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v)) return 0;
        if (v.ValueKind == JsonValueKind.Number) return v.GetDouble();
        return v.ValueKind == JsonValueKind.String
            && double.TryParse(v.GetString(), System.Globalization.NumberStyles.Float,
                               System.Globalization.CultureInfo.InvariantCulture, out double d)
            ? d : 0;
    }
}
