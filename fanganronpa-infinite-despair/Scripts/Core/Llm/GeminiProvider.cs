using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Fanganronpa.Core.Llm;

/// <summary>
/// L'API <c>generateContent</c> di Google Gemini. È la più diversa dalle altre: il modello
/// sta nell'URL e non nel corpo, i messaggi si chiamano <c>contents</c> fatti di
/// <c>parts</c>, e i parametri di generazione stanno raccolti in <c>generationConfig</c>.
/// </summary>
public sealed class GeminiProvider : LlmProvider
{
    public GeminiProvider(LlmProviderConfig config, string? apiKey = null, HttpClient? http = null)
        : base(config, apiKey, http) { }

    // Il modello fa parte dell'indirizzo: ogni modello è una risorsa diversa.
    protected override string Endpoint(LlmRequest req) =>
        $"{Config.BaseUrl}/models/{Uri.EscapeDataString(req.Model)}:generateContent";

    protected override void Authenticate(HttpRequestMessage msg, string apiKey) =>
        msg.Headers.Add("x-goog-api-key", apiKey);

    protected override JsonObject BuildBody(LlmRequest req) => BuildBodyFor(req);

    /// <summary>Esposto per i test: la forma della richiesta, senza rete.</summary>
    public static JsonObject BuildBodyFor(LlmRequest req)
    {
        var body = new JsonObject
        {
            ["contents"] = new JsonArray
            {
                new JsonObject
                {
                    ["role"] = "user",
                    ["parts"] = new JsonArray { new JsonObject { ["text"] = req.User } },
                },
            },
            ["generationConfig"] = new JsonObject
            {
                ["temperature"] = req.Temperature,
                ["maxOutputTokens"] = req.MaxTokens,
            },
        };

        if (req.System.Length > 0)
            body["systemInstruction"] = new JsonObject
            {
                ["parts"] = new JsonArray { new JsonObject { ["text"] = req.System } },
            };

        if (req.Json)
            body["generationConfig"]!["responseMimeType"] = "application/json";

        return body;
    }

    protected override (string, int, int, string?) ParseBody(string json) => ParseBodyFor(json);

    /// <summary>Esposto per i test: legge una risposta registrata.</summary>
    public static (string Text, int PromptTokens, int CompletionTokens, string? InlineError)
        ParseBodyFor(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (root.TryGetProperty("error", out var err))
        {
            string m = FirstString(err, "message");
            return ("", 0, 0, m.Length > 0 ? m : "errore senza messaggio");
        }

        int pin = 0, pout = 0;
        if (root.TryGetProperty("usageMetadata", out var usage))
        {
            pin = ReadInt(usage, "promptTokenCount");
            pout = ReadInt(usage, "candidatesTokenCount");
        }

        if (!root.TryGetProperty("candidates", out var cands)
            || cands.ValueKind != JsonValueKind.Array
            || cands.GetArrayLength() == 0)
        {
            // Nessun candidato di solito vuol dire che il prompt è stato bloccato: la
            // ragione sta altrove, ed è piu' utile di una risposta vuota.
            if (root.TryGetProperty("promptFeedback", out var fb))
            {
                string reason = FirstString(fb, "blockReason");
                if (reason.Length > 0) return ("", pin, pout, $"Prompt bloccato da Gemini: {reason}");
            }
            return ("", pin, pout, null);
        }

        var first = cands[0];

        if (!first.TryGetProperty("content", out var content)
            || !content.TryGetProperty("parts", out var parts)
            || parts.ValueKind != JsonValueKind.Array)
        {
            string finish = FirstString(first, "finishReason");
            // MAX_TOKENS senza parti vuol dire che si è esaurito il budget prima di
            // produrre testo: dirlo è piu' utile che restituire il vuoto.
            if (finish.Length > 0 && finish != "STOP")
                return ("", pin, pout, $"Gemini ha interrotto la generazione: {finish}");
            return ("", pin, pout, null);
        }

        var sb = new StringBuilder();
        foreach (var part in parts.EnumerateArray())
        {
            string t = FirstString(part, "text");
            if (t.Length > 0) sb.Append(t);
        }

        return (sb.ToString().Trim(), pin, pout, null);
    }

    public override async Task<IReadOnlyList<LlmModelInfo>> ListModelsAsync(CancellationToken ct = default)
    {
        using var msg = new HttpRequestMessage(HttpMethod.Get, $"{Config.BaseUrl}/models");
        Authenticate(msg, ResolveApiKey(Config) ?? "");

        using var res = await Http.SendAsync(msg, ct).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode) return Array.Empty<LlmModelInfo>();

        return ParseModels(await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
    }

    /// <summary>Gemini elenca i modelli sotto <c>models</c>, con l'id nella forma <c>models/x</c>.</summary>
    public static IReadOnlyList<LlmModelInfo> ParseModels(string json)
    {
        var list = new List<LlmModelInfo>();

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var m in models.EnumerateArray())
        {
            string id = FirstString(m, "name");
            if (id.Length == 0) continue;

            // "models/gemini-x" -> "gemini-x": è la forma che vuole generateContent.
            if (id.StartsWith("models/", StringComparison.Ordinal)) id = id["models/".Length..];

            list.Add(new LlmModelInfo(id, FirstString(m, "displayName"), ReadInt(m, "inputTokenLimit")));
        }

        return list;
    }
}
