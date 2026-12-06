using System;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fanganronpa.Core.Llm;

/// <summary>
/// L'API Messages di Anthropic. Si discosta dal formato OpenAI in tre punti: le istruzioni
/// di sistema stanno fuori dall'elenco dei messaggi, <c>max_tokens</c> è obbligatorio, e
/// l'autenticazione usa <c>x-api-key</c> con una versione dichiarata nell'intestazione.
/// </summary>
public sealed class AnthropicProvider : LlmProvider
{
    /// <summary>Versione dell'API. Anthropic la pretende su ogni richiesta.</summary>
    public const string ApiVersion = "2023-06-01";

    public AnthropicProvider(LlmProviderConfig config, string? apiKey = null, HttpClient? http = null)
        : base(config, apiKey, http) { }

    protected override string Endpoint(LlmRequest req) => $"{Config.BaseUrl}/messages";

    protected override void Authenticate(HttpRequestMessage msg, string apiKey)
    {
        msg.Headers.Add("x-api-key", apiKey);
        msg.Headers.Add("anthropic-version", ApiVersion);
    }

    protected override JsonObject BuildBody(LlmRequest req) => BuildBodyFor(req);

    /// <summary>Esposto per i test: la forma della richiesta, senza rete.</summary>
    public static JsonObject BuildBodyFor(LlmRequest req)
    {
        var body = new JsonObject
        {
            ["model"] = req.Model,
            // Qui non è un tetto facoltativo: senza, la richiesta viene rifiutata.
            ["max_tokens"] = req.MaxTokens,
            ["temperature"] = req.Temperature,
            ["messages"] = new JsonArray
            {
                new JsonObject
                {
                    ["role"] = "user",
                    ["content"] = new JsonArray
                    {
                        new JsonObject { ["type"] = "text", ["text"] = req.User },
                    },
                },
            },
        };

        // Il system prompt è un campo a sé, non un messaggio con ruolo "system".
        if (req.System.Length > 0) body["system"] = req.System;

        return body;
    }

    protected override (string, int, int, string?) ParseBody(string json) => ParseBodyFor(json);

    /// <summary>Esposto per i test: legge una risposta registrata.</summary>
    public static (string Text, int PromptTokens, int CompletionTokens, string? InlineError)
        ParseBodyFor(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (FirstString(root, "type") == "error" && root.TryGetProperty("error", out var err))
        {
            string m = FirstString(err, "message");
            return ("", 0, 0, m.Length > 0 ? m : "errore senza messaggio");
        }

        int pin = 0, pout = 0;
        if (root.TryGetProperty("usage", out var usage))
        {
            pin = ReadInt(usage, "input_tokens");
            pout = ReadInt(usage, "output_tokens");
        }

        if (!root.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            return ("", pin, pout, null);

        // La risposta è un elenco di blocchi: interessano quelli di testo, e vanno uniti.
        // I blocchi di ragionamento o di uso strumenti si saltano.
        var sb = new System.Text.StringBuilder();
        foreach (var block in content.EnumerateArray())
        {
            if (FirstString(block, "type") != "text") continue;
            string t = FirstString(block, "text");
            if (t.Length > 0) sb.Append(t);
        }

        return (sb.ToString().Trim(), pin, pout, null);
    }
}
