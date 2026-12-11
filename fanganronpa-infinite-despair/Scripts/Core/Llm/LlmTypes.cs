using System;
using System.Collections.Generic;

namespace Fanganronpa.Core.Llm;

/// <summary>I provider supportati. L'id è anche la chiave di configurazione.</summary>
public enum LlmProviderId
{
    /// <summary>API Anthropic, formato Messages.</summary>
    Anthropic,
    /// <summary>API OpenAI, formato chat/completions.</summary>
    OpenAi,
    /// <summary>Google Gemini, formato generateContent.</summary>
    Gemini,
    /// <summary>OpenRouter: un solo account per i modelli di tutti.</summary>
    OpenRouter,
    /// <summary>Groq: inferenza molto rapida, formato OpenAI.</summary>
    Groq,
    /// <summary>DeepSeek, formato OpenAI.</summary>
    DeepSeek,
    /// <summary>Ollama in locale, dall'endpoint compatibile OpenAI.</summary>
    Ollama,
    /// <summary>Qualsiasi altro server che parli il formato OpenAI: vLLM, LM Studio, llama.cpp…</summary>
    OpenAiCompatible,
}

/// <summary>Una richiesta al modello. Il trasporto non sa cosa c'è dentro i prompt.</summary>
public sealed class LlmRequest
{
    /// <summary>Il modello da usare. Obbligatorio: nessun provider ne indovina uno.</summary>
    public required string Model { get; init; }

    /// <summary>Istruzioni di sistema. Vuoto per ometterle.</summary>
    public string System { get; init; } = "";

    /// <summary>Il messaggio dell'utente.</summary>
    public required string User { get; init; }

    public double Temperature { get; init; } = 1.0;

    /// <summary>Tetto dei token in uscita. Anthropic lo pretende, gli altri lo accettano.</summary>
    public int MaxTokens { get; init; } = 1024;

    /// <summary>
    /// Chiede al modello di rispondere in JSON. Non tutti lo supportano allo stesso modo,
    /// quindi è un suggerimento: il parsing deve reggere comunque una risposta in prosa.
    /// </summary>
    public bool Json { get; init; }

    /// <summary>Un'etichetta per i log. Non viene inviata a nessuno.</summary>
    public string Label { get; init; } = "";
}

/// <summary>L'esito di una richiesta. Un fallimento è un risultato, non un'eccezione.</summary>
public sealed class LlmResult
{
    public string Text { get; init; } = "";

    /// <summary>Descrizione del guasto, oppure <c>null</c>. <b>Non contiene mai la chiave API.</b></summary>
    public string? Error { get; init; }

    public bool Ok => Error == null;

    public string Model { get; init; } = "";
    public LlmProviderId Provider { get; init; }

    public int PromptTokens { get; init; }
    public int CompletionTokens { get; init; }

    /// <summary>Quanto è durata, compresi i ritentativi.</summary>
    public double Seconds { get; init; }

    /// <summary>Quanti tentativi sono serviti. 1 = è andata al primo colpo.</summary>
    public int Attempts { get; init; }

    public static LlmResult Fail(string error, LlmProviderId provider, string model, double seconds = 0, int attempts = 0)
        => new() { Error = error, Provider = provider, Model = model, Seconds = seconds, Attempts = attempts };
}

/// <summary>Un modello offerto da un provider, come lo riporta il provider stesso.</summary>
public sealed record LlmModelInfo(
    string Id,
    string Name = "",
    int ContextLength = 0,
    double PromptPricePerMillion = 0,
    double CompletionPricePerMillion = 0)
{
    /// <summary>Vero se il provider lo dichiara gratuito.</summary>
    public bool Free => PromptPricePerMillion == 0 && CompletionPricePerMillion == 0;
}

/// <summary>
/// Come raggiungere un provider: indirizzo, chiave, modello di partenza. Tenuta separata dal
/// provider perché è la parte che l'utente configura.
/// </summary>
/// <remarks>
/// È un <c>record</c> perché la copia con una modifica si fa con <c>with</c>: cambiare
/// l'indirizzo senza perdere il resto. Prima la copia era scritta a mano campo per campo in
/// <c>LlmProviders.Create</c>, e il primo campo aggiunto dopo — <see cref="ReasoningEffort"/>
/// — si perse per strada, proprio sull'unica strada che il gioco percorre davvero.
/// </remarks>
public sealed record LlmProviderConfig
{
    public required LlmProviderId Id { get; init; }

    /// <summary>Radice dell'API, senza barra finale.</summary>
    public required string BaseUrl { get; init; }

    /// <summary>Variabile d'ambiente da cui leggere la chiave.</summary>
    public string ApiKeyEnvVar { get; init; } = "";

    /// <summary>File alternativo, dentro <c>user://</c>, per chi non vuole usare l'ambiente.</summary>
    public string ApiKeyUserFile { get; init; } = "";

    /// <summary>
    /// Modello da cui partire. <b>È un punto di partenza, non una garanzia:</b> i cataloghi
    /// cambiano di continuo. Prima di fidarsi conviene chiamare <c>ListModelsAsync</c>, dove
    /// il provider la offre.
    /// </summary>
    public string DefaultModel { get; init; } = "";

    /// <summary>Vero se il provider funziona anche senza chiave (Ollama, server locali).</summary>
    public bool KeyOptional { get; init; }

    /// <summary>Nome leggibile, per l'interfaccia.</summary>
    public string DisplayName { get; init; } = "";

    /// <summary>
    /// Quanto deve ragionare il modello prima di rispondere, se il server lo sa fare.
    /// Vuoto = non se ne parla nella richiesta.
    ///
    /// <para><b>«none» sui server locali, e non è un dettaglio.</b> Quasi tutti i modelli
    /// piccoli usciti di recente ragionano prima di rispondere, e ragionando si mangiano
    /// l'intero budget di token: la risposta non arriva mai. Misurato sullo stesso prompt,
    /// con Ollama: qwen3.5:4b impiega 23–42 s e non risponde, con <c>reasoning_effort</c>
    /// a «none» risponde in 1,5–2 s. Vale anche per lfm3 e granite.</para>
    ///
    /// <para><b>Spento su tutti i provider, non solo in locale.</b> Il gioco non chiede mai
    /// una catena di ragionamento: chiede un JSON con un pensiero dentro, e il ragionamento
    /// si mangia il budget di <see cref="LlmRequest.MaxTokens"/> prima di arrivarci. Quando
    /// finisce il budget la risposta torna con <c>finish_reason: length</c> e il JSON non
    /// c'è: vedi il ripiego in <c>OpenAiCompatibleProvider.ParseResponse</c>.</para>
    ///
    /// <para>Il rischio noto, e il perché dell'interruttore: «none» non è un valore legale su
    /// tutti i server remoti, e qualcuno può rifiutare la richiesta invece di ignorare il
    /// campo. Se un provider risponde 400 sul campo si riaccende il ragionamento con
    /// <see cref="LlmProviders.Reasoning"/>, cioè <c>reasoning = true</c> in settings.cfg.</para>
    /// </summary>
    public string ReasoningEffort { get; init; } = "none";
}
