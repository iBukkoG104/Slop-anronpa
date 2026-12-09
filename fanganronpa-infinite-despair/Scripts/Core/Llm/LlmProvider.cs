using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Godot;

// Godot espone un suo HttpClient, che non c'entra nulla con quello di .NET usato qui.
using HttpClient = System.Net.Http.HttpClient;

namespace Fanganronpa.Core.Llm;

/// <summary>
/// Base comune dei provider. Tiene ciò che è identico ovunque — ritentativi, attese,
/// risoluzione della chiave, misura dei tempi — e lascia alle sottoclassi le uniche due cose
/// che cambiano davvero: <b>come si costruisce la richiesta</b> e <b>come si legge la
/// risposta</b>.
///
/// <para><b>La chiave API non viene mai registrata, né messa in un messaggio d'errore, né
/// restituita da un metodo pubblico.</b> Esiste solo nell'intestazione della richiesta.</para>
///
/// <para>Questo livello non costruisce prompt e non interpreta contenuti: manda testo e
/// restituisce testo. Chi decide cosa chiedere è il programma madre.</para>
/// </summary>
public abstract class LlmProvider : IDisposable
{
    protected readonly HttpClient Http;
    private readonly bool _ownsHttp;
    private readonly string _apiKey;

    public LlmProviderConfig Config { get; }
    public LlmProviderId Id => Config.Id;

    /// <summary>Quanti tentativi in tutto, compreso il primo.</summary>
    public int MaxAttempts { get; init; } = 3;

    /// <summary>Attesa di base fra un tentativo e l'altro; raddoppia ogni volta.</summary>
    public TimeSpan BaseRetryDelay { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Tetto all'attesa, perché il backoff esponenziale non diventi eterno.</summary>
    public TimeSpan MaxRetryDelay { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Chiede al server di <b>lasciare la memoria</b> del modello. Di base non fa niente:
    /// a un servizio remoto non interessa, e nessuno deve dipendere dall'effetto.
    ///
    /// <para>Serve su una macchina sola, dove il modello narrativo e Rizzo-Flow si
    /// contendono la stessa scheda. Misurato qui: con 3,4 GiB presi da Ollama, i pesi di
    /// Rizzo vengono <b>sfrattati</b> dalla VRAM e finiscono nella RAM di sistema; una
    /// decisione passa da meno di un secondo a 7–20 s, e non torna indietro da sola —
    /// Rizzo va riavviato. Meglio restituire la memoria appena i pensieri sono scritti.</para>
    /// </summary>
    public virtual Task ReleaseAsync(string model, CancellationToken ct = default) =>
        Task.CompletedTask;

    protected LlmProvider(LlmProviderConfig config, string? apiKey = null, HttpClient? http = null)
    {
        Config = config;
        _apiKey = apiKey ?? ResolveApiKey(config) ?? "";
        _ownsHttp = http == null;
        Http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
    }

    /// <summary>
    /// Vero se una chiave è stata davvero trovata. Da non confondere con <see cref="Ready"/>:
    /// un server locale è pronto <i>senza</i> chiave, e dire "chiave trovata" in quel caso
    /// sarebbe una bugia all'utente che sta cercando di capire perché non funziona.
    /// </summary>
    public bool HasApiKey => _apiKey.Length > 0;

    /// <summary>Vero se il provider è utilizzabile: ha una chiave, o non gliene serve una.</summary>
    public bool Ready => Config.KeyOptional || _apiKey.Length > 0;

    /// <summary>Perché non è pronto, in una riga buona da mostrare. Senza mai la chiave.</summary>
    public string NotReadyReason => Ready
        ? ""
        : $"Nessuna chiave per {Config.DisplayName}. Incollala qui sopra, oppure imposta la "
        + $"variabile d'ambiente {Config.ApiKeyEnvVar}.";

    /// <summary>Da dove viene la chiave che si sta usando.</summary>
    public enum KeySource
    {
        /// <summary>Non ce n'è una.</summary>
        None,
        /// <summary>Scritta dalla schermata delle opzioni, in <c>user://</c>.</summary>
        Saved,
        /// <summary>Una variabile d'ambiente.</summary>
        Environment,
    }

    /// <summary>
    /// Cerca la chiave prima nel file dentro <c>user://</c>, poi nell'ambiente.
    ///
    /// <para><b>Il file viene prima, e non è indifferente:</b> il file esiste solo se
    /// qualcuno l'ha scritto da questa schermata, adesso, mentre la variabile d'ambiente è
    /// aria che il processo si porta dietro da chissà dove. Se vincesse l'ambiente, una
    /// chiave appena incollata verrebbe ignorata in silenzio — che è esattamente il guasto
    /// che fa perdere mezza giornata.</para>
    ///
    /// <para>Restituisce <c>null</c> invece di sollevare: la mancanza di una chiave è una
    /// condizione prevista, non un guasto.</para>
    /// </summary>
    public static string? ResolveApiKey(LlmProviderConfig config)
    {
        string salvata = ReadKeyFile(config);
        if (salvata.Length > 0) return salvata;

        if (config.ApiKeyEnvVar.Length > 0)
        {
            string fromEnv = OS.GetEnvironment(config.ApiKeyEnvVar);
            if (fromEnv.Length > 0) return fromEnv.Trim();
        }

        return null;
    }

    /// <summary>Da dove arriva la chiave di questo provider, per dirlo a chi guarda.</summary>
    public static KeySource SourceOf(LlmProviderConfig config)
    {
        if (ReadKeyFile(config).Length > 0) return KeySource.Saved;

        if (config.ApiKeyEnvVar.Length > 0 && OS.GetEnvironment(config.ApiKeyEnvVar).Length > 0)
            return KeySource.Environment;

        return KeySource.None;
    }

    /// <summary>
    /// Salva la chiave in <c>user://</c>, o la cancella se è vuota.
    ///
    /// <para>Nel file suo, <b>mai</b> in <c>settings.cfg</c>: quello viene letto e riscritto
    /// a ogni cambio di modello, e un segreto mescolato lì finisce copiato in giro senza che
    /// nessuno se ne accorga. Qui sta in un file che non viene mai riletto per altro.</para>
    /// </summary>
    public static void SaveApiKey(LlmProviderConfig config, string key)
    {
        if (config.ApiKeyUserFile.Length == 0) return;

        key = key.Trim();

        if (key.Length == 0)
        {
            if (FileAccess.FileExists(config.ApiKeyUserFile))
                DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(config.ApiKeyUserFile));
            return;
        }

        using var f = FileAccess.Open(config.ApiKeyUserFile, FileAccess.ModeFlags.Write);
        f?.StoreString(key);
    }

    private static string ReadKeyFile(LlmProviderConfig config)
    {
        if (config.ApiKeyUserFile.Length == 0 || !FileAccess.FileExists(config.ApiKeyUserFile))
            return "";

        using var f = FileAccess.Open(config.ApiKeyUserFile, FileAccess.ModeFlags.Read);
        return f?.GetAsText().Trim() ?? "";
    }

    // ---------------------------------------------------------------- da implementare

    /// <summary>L'URL completo a cui mandare la richiesta.</summary>
    protected abstract string Endpoint(LlmRequest req);

    /// <summary>Il corpo JSON, nel formato che questo provider si aspetta.</summary>
    protected abstract JsonObject BuildBody(LlmRequest req);

    /// <summary>Applica l'autenticazione. La chiave arriva qui e non esce più.</summary>
    protected abstract void Authenticate(HttpRequestMessage msg, string apiKey);

    /// <summary>
    /// Estrae testo e conteggi dalla risposta. <paramref name="inlineError"/> serve ai
    /// provider che rispondono 200 con un errore nel corpo.
    /// </summary>
    protected abstract (string Text, int PromptTokens, int CompletionTokens, string? InlineError)
        ParseBody(string json);

    // ---------------------------------------------------------------- richiesta

    /// <summary>
    /// Manda la richiesta e restituisce l'esito. Non solleva eccezioni per i guasti di rete
    /// o del servizio: li riporta in <see cref="LlmResult.Error"/>, così una partita in corso
    /// può decidere da sé se riprovare, cambiare modello o fermarsi.
    /// </summary>
    public async Task<LlmResult> AskAsync(LlmRequest req, CancellationToken ct = default)
    {
        if (!Ready) return LlmResult.Fail(NotReadyReason, Id, req.Model);
        if (req.Model.Length == 0)
            return LlmResult.Fail($"Nessun modello indicato per {Config.DisplayName}.", Id, req.Model);

        var clock = Stopwatch.StartNew();
        string ultimo = "errore sconosciuto";

        for (int attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                // Il corpo, non le intestazioni: la chiave API sta solo lì e nel
                // registro non deve finire mai.
                string corpo = BuildBody(req).ToJsonString();
                GameLog.DetailRaw("llm.richiesta", req.Label, corpo);

                using var msg = new HttpRequestMessage(HttpMethod.Post, Endpoint(req))
                {
                    Content = new StringContent(corpo, Encoding.UTF8, "application/json"),
                };
                Authenticate(msg, _apiKey);

                using var res = await Http.SendAsync(msg, ct).ConfigureAwait(false);
                string body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                GameLog.DetailRaw($"llm.risposta.{(int)res.StatusCode}", req.Label, body);

                if (!res.IsSuccessStatusCode)
                {
                    ultimo = DescribeHttpFailure(res.StatusCode, body);

                    if (Retriable(res.StatusCode) && attempt < MaxAttempts)
                    {
                        await DelayAsync(res.Headers.RetryAfter, attempt, ct).ConfigureAwait(false);
                        continue;
                    }

                    return LlmResult.Fail(ultimo, Id, req.Model, clock.Elapsed.TotalSeconds, attempt);
                }

                var (text, pin, pout, inline) = ParseBody(body);

                if (inline != null)
                {
                    ultimo = inline;
                    if (attempt < MaxAttempts)
                    {
                        await DelayAsync(null, attempt, ct).ConfigureAwait(false);
                        continue;
                    }
                    return LlmResult.Fail(ultimo, Id, req.Model, clock.Elapsed.TotalSeconds, attempt);
                }

                if (text.Length == 0)
                {
                    ultimo = "Il modello ha risposto senza contenuto.";
                    if (attempt < MaxAttempts)
                    {
                        await DelayAsync(null, attempt, ct).ConfigureAwait(false);
                        continue;
                    }
                    return LlmResult.Fail(ultimo, Id, req.Model, clock.Elapsed.TotalSeconds, attempt);
                }

                return new LlmResult
                {
                    Text = text,
                    Model = req.Model,
                    Provider = Id,
                    PromptTokens = pin,
                    CompletionTokens = pout,
                    Seconds = clock.Elapsed.TotalSeconds,
                    Attempts = attempt,
                };
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (TaskCanceledException)
            {
                ultimo = "Tempo scaduto nell'attesa della risposta.";
                if (attempt < MaxAttempts) { await DelayAsync(null, attempt, ct).ConfigureAwait(false); continue; }
            }
            catch (HttpRequestException e)
            {
                ultimo = $"Rete non raggiungibile: {e.Message}";
                if (attempt < MaxAttempts) { await DelayAsync(null, attempt, ct).ConfigureAwait(false); continue; }
            }
            catch (JsonException e)
            {
                ultimo = $"Risposta illeggibile: {e.Message}";
                return LlmResult.Fail(ultimo, Id, req.Model, clock.Elapsed.TotalSeconds, attempt);
            }
        }

        return LlmResult.Fail(ultimo, Id, req.Model, clock.Elapsed.TotalSeconds, MaxAttempts);
    }

    /// <summary>I modelli disponibili, dove il provider sa elencarli.</summary>
    public virtual Task<IReadOnlyList<LlmModelInfo>> ListModelsAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<LlmModelInfo>>(Array.Empty<LlmModelInfo>());

    // ---------------------------------------------------------------- utilità

    /// <summary>Troppe richieste o guasto temporaneo del servizio: vale la pena riprovare.</summary>
    protected static bool Retriable(HttpStatusCode code) =>
        code == HttpStatusCode.TooManyRequests || (int)code >= 500;

    /// <summary>
    /// Un messaggio leggibile per un fallimento HTTP. Il corpo viene troncato perché certi
    /// provider rispondono con pagine intere.
    /// </summary>
    protected virtual string DescribeHttpFailure(HttpStatusCode code, string body) => code switch
    {
        HttpStatusCode.Unauthorized =>
            $"Chiave rifiutata da {Config.DisplayName} (401). Controllare {Config.ApiKeyEnvVar}.",
        HttpStatusCode.Forbidden =>
            $"Accesso negato da {Config.DisplayName} (403): la chiave non copre questo modello.",
        HttpStatusCode.NotFound =>
            $"{Config.DisplayName} non conosce questo modello (404).",
        HttpStatusCode.TooManyRequests =>
            $"{Config.DisplayName} ha imposto un limite di frequenza (429).",
        HttpStatusCode.PaymentRequired =>
            $"Credito esaurito su {Config.DisplayName} (402).",
        _ => $"{Config.DisplayName} ha risposto {(int)code}: {Truncate(body, 300)}",
    };

    private async Task DelayAsync(RetryConditionHeaderValue? retryAfter, int attempt, CancellationToken ct)
    {
        // Se il servizio dice quanto aspettare, gli si dà retta; altrimenti backoff
        // esponenziale. Il jitter evita che piu' richieste ripartano tutte insieme.
        var wait = retryAfter?.Delta
                   ?? (retryAfter?.Date is { } d ? d - DateTimeOffset.UtcNow : (TimeSpan?)null)
                   ?? TimeSpan.FromMilliseconds(BaseRetryDelay.TotalMilliseconds * Math.Pow(2, attempt - 1));

        if (wait > MaxRetryDelay) wait = MaxRetryDelay;
        if (wait < TimeSpan.Zero) wait = TimeSpan.Zero;

        wait += TimeSpan.FromMilliseconds(Random.Shared.Next(0, 400));
        await Task.Delay(wait, ct).ConfigureAwait(false);
    }

    protected static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";

    /// <summary>Legge una stringa da uno dei nomi dati, il primo che esiste.</summary>
    protected static string FirstString(JsonElement o, params string[] names)
    {
        foreach (string n in names)
            if (o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String)
                return v.GetString() ?? "";
        return "";
    }

    protected static int ReadInt(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;

    public void Dispose()
    {
        if (_ownsHttp) Http.Dispose();
        GC.SuppressFinalize(this);
    }
}
