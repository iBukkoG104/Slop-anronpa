using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Fanganronpa.Core.Llm;

/// <summary>
/// Il catalogo dei provider: indirizzi, variabili d'ambiente, come costruirli.
///
/// <para><b>I modelli non sono scritti qui.</b> Un elenco di nomi di modelli invecchia nel
/// giro di settimane, e sbagliarne uno dà un 404 che sembra un guasto di rete. L'unica
/// eccezione è Anthropic, dove la famiglia è nota e stabile. Per tutti gli altri si chiede
/// il catalogo al provider con <see cref="LlmProvider.ListModelsAsync"/>, che è la stessa
/// regola già scritta in <c>docs/02</c> per la scelta dei modelli.</para>
/// </summary>
public static class LlmProviders
{
    /// <summary>
    /// Il modello Anthropic di partenza. La famiglia Claude 5 è nota: Opus 5.5 è il piu'
    /// capace, Sonnet 5.5 (<c>claude-sonnet-5-5</c>) costa molto meno ed è la scelta sensata
    /// quando la simulazione gira a ogni turno per molti personaggi.
    /// </summary>
    public const string AnthropicDefaultModel = "claude-opus-5-5";

    private static readonly Dictionary<LlmProviderId, LlmProviderConfig> Catalog = new()
    {
        [LlmProviderId.Anthropic] = new LlmProviderConfig
        {
            Id = LlmProviderId.Anthropic,
            DisplayName = "Anthropic",
            BaseUrl = "https://api.anthropic.com/v1",
            ApiKeyEnvVar = "ANTHROPIC_API_KEY",
            ApiKeyUserFile = "user://anthropic.key",
            DefaultModel = AnthropicDefaultModel,
        },

        [LlmProviderId.OpenAi] = new LlmProviderConfig
        {
            Id = LlmProviderId.OpenAi,
            DisplayName = "OpenAI",
            BaseUrl = "https://api.openai.com/v1",
            ApiKeyEnvVar = "OPENAI_API_KEY",
            ApiKeyUserFile = "user://openai.key",
        },

        [LlmProviderId.Gemini] = new LlmProviderConfig
        {
            Id = LlmProviderId.Gemini,
            DisplayName = "Google Gemini",
            BaseUrl = "https://generativelanguage.googleapis.com/v1beta",
            ApiKeyEnvVar = "GEMINI_API_KEY",
            ApiKeyUserFile = "user://gemini.key",
        },

        [LlmProviderId.OpenRouter] = new LlmProviderConfig
        {
            Id = LlmProviderId.OpenRouter,
            DisplayName = "OpenRouter",
            BaseUrl = "https://openrouter.ai/api/v1",
            ApiKeyEnvVar = "OPENROUTER_API_KEY",
            ApiKeyUserFile = "user://openrouter.key",
        },

        [LlmProviderId.Groq] = new LlmProviderConfig
        {
            Id = LlmProviderId.Groq,
            DisplayName = "Groq",
            BaseUrl = "https://api.groq.com/openai/v1",
            ApiKeyEnvVar = "GROQ_API_KEY",
            ApiKeyUserFile = "user://groq.key",
        },

        [LlmProviderId.DeepSeek] = new LlmProviderConfig
        {
            Id = LlmProviderId.DeepSeek,
            DisplayName = "DeepSeek",
            BaseUrl = "https://api.deepseek.com/v1",
            ApiKeyEnvVar = "DEEPSEEK_API_KEY",
            ApiKeyUserFile = "user://deepseek.key",
        },

        [LlmProviderId.Ollama] = new LlmProviderConfig
        {
            Id = LlmProviderId.Ollama,
            DisplayName = "Ollama (locale)",
            BaseUrl = "http://127.0.0.1:11434/v1",
            KeyOptional = true,
        },

        [LlmProviderId.OpenAiCompatible] = new LlmProviderConfig
        {
            Id = LlmProviderId.OpenAiCompatible,
            DisplayName = "Server compatibile OpenAI",
            BaseUrl = "http://127.0.0.1:8000/v1",
            ApiKeyEnvVar = "LLM_API_KEY",
            ApiKeyUserFile = "user://llm.key",
            KeyOptional = true,
        },
    };

    /// <summary>Tutti i provider conosciuti, nell'ordine in cui conviene mostrarli.</summary>
    public static IReadOnlyList<LlmProviderConfig> All => Catalog.Values.ToList();

    public static LlmProviderConfig Get(LlmProviderId id) => Catalog[id];

    /// <summary>
    /// Costruisce il provider. <paramref name="baseUrl"/> serve per i server locali, dove
    /// l'indirizzo lo decide chi li ospita; <paramref name="apiKey"/> per passarla a mano
    /// invece di leggerla dall'ambiente.
    /// </summary>
    /// <summary>
    /// La configurazione di un provider, con l'indirizzo eventualmente sostituito.
    ///
    /// <para>Un <c>with</c>, non una copia a mano: la copia a mano dimentica i campi
    /// aggiunti dopo, in silenzio e solo a gioco acceso.</para>
    /// </summary>
    public static LlmProviderConfig ConfigFor(LlmProviderId id, string? baseUrl = null)
    {
        var config = baseUrl == null
            ? Catalog[id]
            : Catalog[id] with { BaseUrl = baseUrl.TrimEnd('/') };

        return Reasoning ? config with { ReasoningEffort = "" } : config;
    }

    /// <summary>
    /// Lascia ragionare i modelli prima di rispondere. <b>Spento</b>, su tutti i provider: il
    /// ragionamento si mangia il budget di token e la risposta non arriva mai (misure in
    /// <c>docs/03-modello-locale.md</c>), e al gioco serve un JSON, non una catena di pensieri.
    ///
    /// <para>Si accende con <c>reasoning = true</c> in <c>user://settings.cfg</c>, sezione
    /// <c>[llm]</c>. Serve in un caso solo, ma reale: un provider remoto che rifiuta la
    /// richiesta perché «none» non è un valore che conosce. Acceso, il campo non viaggia
    /// affatto e il modello fa come crede.</para>
    /// </summary>
    public static bool Reasoning { get; set; }

    public static LlmProvider Create(
        LlmProviderId id,
        string? baseUrl = null,
        string? apiKey = null,
        HttpClient? http = null)
    {
        var config = ConfigFor(id, baseUrl);

        return id switch
        {
            LlmProviderId.Anthropic => new AnthropicProvider(config, apiKey, http),
            LlmProviderId.Gemini => new GeminiProvider(config, apiKey, http),
            _ => new OpenAiCompatibleProvider(config, apiKey, http),
        };
    }

    /// <summary>
    /// I provider per cui esiste già una chiave, o che non ne hanno bisogno. Serve
    /// all'interfaccia per mostrare solo ciò che funziona davvero su questa macchina.
    /// </summary>
    public static IReadOnlyList<LlmProviderId> Configured() =>
        Catalog.Values
            .Where(c => c.KeyOptional || LlmProvider.ResolveApiKey(c) != null)
            .Select(c => c.Id)
            .ToList();

    /// <summary>
    /// Un modello da cui partire: quello dichiarato nel catalogo se c'è, altrimenti chiesto
    /// al provider. Restituisce stringa vuota se non si riesce a stabilirlo, così chi chiama
    /// può dirlo invece di tirare a indovinare.
    /// </summary>
    public static async Task<string> ResolveModelAsync(
        LlmProvider provider, CancellationToken ct = default)
    {
        if (provider.Config.DefaultModel.Length > 0) return provider.Config.DefaultModel;

        try
        {
            var models = await provider.ListModelsAsync(ct).ConfigureAwait(false);
            return models.Count > 0 ? models[0].Id : "";
        }
        catch (Exception)
        {
            // Non poter elencare i modelli non è un guasto fatale: è un "non lo so".
            return "";
        }
    }
}
