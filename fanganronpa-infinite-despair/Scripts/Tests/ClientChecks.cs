using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Fanganronpa.Core;
using Fanganronpa.Core.Llm;

namespace Fanganronpa.Tests;

/// <summary>
/// Verifica i due client di rete <b>senza rete</b>: forma della richiesta e lettura di
/// risposte registrate. Le risposte di esempio ricalcano campo per campo quelle vere
/// osservate in <c>probe/</c>; se il server cambia formato, questi test non se ne accorgono
/// — per quello c'è <see cref="ProbeRizzoAsync"/>, che parla col server davvero quando è attivo.
/// </summary>
public static class ClientChecks
{
    private static int _failures;

    private static void Check(bool ok, string what)
    {
        if (ok) return;
        GD.Print($"!! FALLITO: {what}");
        _failures++;
    }

    /// <summary>Esegue tutte le verifiche offline. Restituisce il numero di fallimenti.</summary>
    public static int RunOffline()
    {
        _failures = 0;
        GD.Print("== Client di rete (offline)");

        CheckRizzoRequestShape();
        CheckRizzoShuffle();
        CheckRizzoResponseParsing();
        CheckRizzoGuards();
        CheckProviderRequestShapes();
        CheckProviderResponseParsing();
        CheckModelListParsing();
        CheckProviderCatalog();
        CheckApiKeySource();
        CheckThoughtParsing();

        GD.Print(_failures == 0 ? "   client: tutto ok" : $"   client: {_failures} problemi");
        return _failures;
    }

    // ---------------------------------------------------------------- Rizzo: richiesta

    private static JsonObject SampleState() => new()
    {
        ["personaggio"] = new JsonObject
        {
            ["nome"] = "Kaede Mori",
            ["backstory"] = "Campionessa di scherma, famiglia in rovina, una sorella malata.",
        },
        ["memoria_lungo_termine"] = "Round 2: Takumi l'ha accusata davanti a tutti.",
        ["ultimo_pensiero"] = "Takumi è solo. Nessuno mi ha vista arrivare fin qui.",
        ["fatti_oggettivi"] = new JsonObject
        {
            ["arma_disponibile_in_stanza"] = true,
            ["uscite_dalla_stanza"] = 1,
        },
    };

    private static List<RizzoQuestion> SampleQuestions() => new()
    {
        new ScoreQuestion
        {
            Id = "qualita_occasione",
            Instructions = "Quanto è non sorvegliata questa stanza in questo momento?",
            Levels = new[] { "Molto sorvegliata.", "Sorvegliata.", "Poco.", "Quasi no.", "Per nulla." },
        },
        new BooleanQuestion
        {
            Id = "porta_chiusa",
            Instructions = "La porta della stanza è chiusa?",
            TrueDescription = "Sì, è chiusa.",
            FalseDescription = "No, è aperta.",
        },
        new ChoiceQuestion
        {
            Id = "azione",
            Instructions = "Quale azione compie il personaggio in questo turno?",
            AllowAbstain = false,
            Options = new[]
            {
                new ChoiceOption("muovi", "Lascia questa stanza."),
                new ChoiceOption("perquisisci", "Cerca oggetti e tracce."),
                new ChoiceOption("resta", "Rimane senza fare nulla."),
            },
        },
    };

    private static void CheckRizzoRequestShape()
    {
        var req = RizzoClient.BuildRequestJson(SampleState(), SampleQuestions());
        string json = req.ToJsonString();

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Check(root.TryGetProperty("mode", out var mode) && mode.GetString() == "shared",
            "la richiesta deve dichiarare mode=shared (prefill condiviso fra le domande)");

        Check(root.TryGetProperty("state", out var st) && st.TryGetProperty("ultimo_pensiero", out _),
            "lo stato deve arrivare intero, ultimo_pensiero compreso");

        Check(root.TryGetProperty("questions", out var qs) && qs.EnumerateObject().Count() == 3,
            "tutte le domande in una sola richiesta");

        var score = qs.GetProperty("qualita_occasione");
        Check(score.GetProperty("type").GetString() == "score", "la score si dichiara score");
        Check(score.GetProperty("levels").GetArrayLength() == 5, "i livelli della score arrivano tutti");
        Check(!score.TryGetProperty("policy", out _),
            "sui sensori nessuna policy: l'astensione è permessa per default ed è informazione");

        var boolean = qs.GetProperty("porta_chiusa");
        Check(boolean.GetProperty("type").GetString() == "boolean", "la boolean si dichiara boolean");
        Check(boolean.TryGetProperty("true_description", out _)
           && boolean.TryGetProperty("false_description", out _),
            "la boolean porta le due descrizioni");

        var choice = qs.GetProperty("azione");
        Check(choice.GetProperty("type").GetString() == "choice", "la choice si dichiara choice");
        Check(choice.GetProperty("options").GetArrayLength() == 3, "le opzioni arrivano tutte");
        Check(choice.TryGetProperty("policy", out var pol)
           && pol.GetProperty("allow_abstain").GetBoolean() == false,
            "sull'azione primaria l'astensione va disattivata: serve sempre un'azione");

        // Lo stato non deve essere consumato: la stessa JsonObject va riusata per il
        // personaggio successivo senza che la prima richiesta la "rubi" come figlia.
        var state = SampleState();
        RizzoClient.BuildRequestJson(state, SampleQuestions());
        bool riusabile = true;
        try { RizzoClient.BuildRequestJson(state, SampleQuestions()); }
        catch (Exception) { riusabile = false; }
        Check(riusabile, "lo stesso stato deve poter essere riusato in più richieste");
    }

    private static void CheckRizzoShuffle()
    {
        var original = (ChoiceQuestion)SampleQuestions().First(q => q.Id == "azione");
        var rng = new Random(7);

        var orderings = new HashSet<string>();
        for (int i = 0; i < 50; i++)
        {
            var s = original.Shuffled(rng);
            Check(s.Options.Count == original.Options.Count, "il mescolamento non perde opzioni");
            Check(s.Options.Select(o => o.Id).OrderBy(x => x)
                   .SequenceEqual(original.Options.Select(o => o.Id).OrderBy(x => x)),
                "il mescolamento non cambia quali opzioni ci sono");
            Check(s.AllowAbstain == original.AllowAbstain, "il mescolamento conserva la policy");
            orderings.Add(string.Join(",", s.Options.Select(o => o.Id)));
        }

        // Con 3 opzioni e 50 estrazioni, un solo ordine significa che non mescola affatto.
        Check(orderings.Count > 1, "il mescolamento deve davvero cambiare l'ordine (bias di posizione)");
    }

    // ---------------------------------------------------------------- Rizzo: risposta

    /// <summary>Ricalca una risposta vera: gli stessi nomi di campo letti in <c>probe/</c>.</summary>
    private const string CannedRizzoResponse = """
    {
      "answers": {
        "qualita_occasione": {
          "type": "score", "status": "ok",
          "score": 3.05, "normalized_score": 0.763, "input_tokens": 954
        },
        "ostilita_rin": {
          "type": "score", "status": "insufficient_evidence",
          "score": null, "normalized_score": null, "input_tokens": 961
        },
        "porta_chiusa": {
          "type": "boolean", "status": "ok",
          "value": false, "probability_true_given_available": 0.1417, "input_tokens": 940
        },
        "azione": {
          "type": "choice", "status": "ok", "choice": "perquisisci",
          "probabilities": { "perquisisci": 0.83, "muovi": 0.12, "resta": 0.05 },
          "input_tokens": 1094
        }
      },
      "timing": { "total_seconds": 2.74, "prefill_seconds": 1.51, "shared_prefix_tokens": 912 }
    }
    """;

    private static void CheckRizzoResponseParsing()
    {
        var d = RizzoClient.ParseResponse(CannedRizzoResponse);

        Check(d.Answers.Count == 4, "tutte le risposte lette");
        Check(d.Timing.TotalSeconds == 2.74, "il tempo totale viene letto");
        Check(d.Timing.SharedPrefixTokens == 912, "i token di prefill condiviso vengono letti");
        Check(d.MaxInputTokens == 1094, "il massimo dei token di input serve a sorvegliare il budget");

        var occ = d["qualita_occasione"];
        Check(occ != null && !occ.Abstained, "la score valida non risulta astenuta");
        Check(occ?.NormalizedScore == 0.763, "lo score normalizzato è quello che entra nelle formule");
        Check(occ?.NormalizedOr(0.5) == 0.763, "NormalizedOr restituisce il valore quando c'è");

        var ost = d["ostilita_rin"];
        Check(ost != null && ost.Abstained, "l'astensione viene riconosciuta");
        Check(ost?.Status == RizzoStatus.InsufficientEvidence, "l'astensione ha il suo stato");
        Check(ost?.NormalizedScore == null,
            "un sensore astenuto deve essere null, non zero: zero significherebbe 'per nulla ostile'");
        Check(ost?.NormalizedOr(0.5) == 0.5, "NormalizedOr usa il ripiego quando il sensore si astiene");
        Check(d.Abstentions.Count() == 1, "le astensioni sono elencabili");

        var b = d["porta_chiusa"];
        Check(b?.Value == false, "il valore booleano viene letto");
        Check(b?.ProbabilityTrue == 0.1417, "la probabilità del booleano viene letta");

        var az = d["azione"];
        Check(az?.Choice == "perquisisci", "la scelta viene letta");
        Check(az?.Probabilities.Count == 3, "le probabilità per opzione vengono lette");

        // Si campiona dalla distribuzione, non si prende l'argmax: con p=0.83 l'opzione
        // dominante deve vincere spesso ma non sempre.
        var rng = new Random(11);
        var counts = new Dictionary<string, int>();
        for (int i = 0; i < 2000; i++)
        {
            string? pick = az?.Sample(rng);
            if (pick != null) counts[pick] = counts.GetValueOrDefault(pick) + 1;
        }
        Check(counts.Count == 3, "il campionamento raggiunge tutte le opzioni con probabilità non nulla");
        Check(counts.GetValueOrDefault("perquisisci") > 1400
           && counts.GetValueOrDefault("perquisisci") < 1900,
            $"il campionamento deve seguire le probabilità (atteso ≈1660, ottenuto {counts.GetValueOrDefault("perquisisci")})");

        // Tolleranza: una risposta mutila non deve far cadere il turno.
        var sparse = RizzoClient.ParseResponse("""{"answers":{"x":{"type":"score"}}}""");
        Check(sparse.Answers.Count == 1, "una risposta senza campi viene comunque letta");
        Check(sparse["x"]!.Abstained, "una risposta senza status conta come astenuta, non come zero");

        bool lanciato = false;
        try { RizzoClient.ParseResponse("non sono json"); }
        catch (RizzoException) { lanciato = true; }
        Check(lanciato, "una risposta che non è JSON deve dare un errore riconoscibile");
    }

    private static void CheckRizzoGuards()
    {
        var state = SampleState();

        Check(Throws<ArgumentException>(() =>
                RizzoClient.BuildRequestJson(state, new List<RizzoQuestion>()).ToJsonString()) == false,
            "costruire il JSON di un blocco vuoto non è il punto di controllo (lo è AskAsync)");

        // I limiti veri sono costanti dichiarate, usate dalle guardie di AskAsync.
        Check(RizzoClient.MaxQuestionsPerRequest == 64, "il limite di domande per richiesta è 64");
        Check(RizzoClient.ContextBudgetTokens == 8192, "il budget di contesto è 8192 token");

        var dup = new List<RizzoQuestion>
        {
            new ScoreQuestion { Id = "a", Instructions = "x", Levels = new[] { "1", "2" } },
            new ScoreQuestion { Id = "a", Instructions = "y", Levels = new[] { "1", "2" } },
        };
        var built = RizzoClient.BuildRequestJson(state, dup);
        Check(built["questions"]!.AsObject().Count == 1,
            "due domande con lo stesso id si schiaccerebbero: AskAsync le rifiuta prima");
    }

    private static bool Throws<T>(Action a) where T : Exception
    {
        try { a(); return false; }
        catch (T) { return true; }
        catch (Exception) { return false; }
    }

    // ---------------------------------------------------------------- provider LLM

    private static LlmRequest SampleLlmRequest() => new()
    {
        Model = "modello-di-prova",
        System = "Sei il narratore.",
        User = "Cosa pensa Makoto?",
        Temperature = 0.8,
        MaxTokens = 512,
        Json = true,
    };

    /// <summary>
    /// I tre formati sono davvero diversi, e sbagliarne uno dà errori che sembrano guasti di
    /// rete. Qui si verifica la forma della richiesta senza mandarla a nessuno.
    /// </summary>
    private static void CheckProviderRequestShapes()
    {
        var req = SampleLlmRequest();

        // --- formato OpenAI: system come primo messaggio ---
        var oai = JsonDocument.Parse(OpenAiCompatibleProvider.BuildBodyFor(req).ToJsonString()).RootElement;
        Check(oai.GetProperty("model").GetString() == "modello-di-prova", "OpenAI: il modello sta nel corpo");
        var msgs = oai.GetProperty("messages");
        Check(msgs.GetArrayLength() == 2, "OpenAI: system e user sono due messaggi");
        Check(msgs[0].GetProperty("role").GetString() == "system", "OpenAI: il system viene per primo");
        Check(msgs[1].GetProperty("content").GetString() == req.User, "OpenAI: il messaggio utente arriva intero");
        Check(oai.GetProperty("max_tokens").GetInt32() == 512, "OpenAI: max_tokens passa");
        Check(oai.TryGetProperty("response_format", out var rf)
           && rf.GetProperty("type").GetString() == "json_object", "OpenAI: la modalità JSON si dichiara");

        // Il ragionamento si spegne solo dove il catalogo lo chiede, e solo se chiesto:
        // «none» non è un valore legale su tutti i server remoti.
        Check(!oai.TryGetProperty("reasoning_effort", out _),
            "OpenAI: senza richiesta esplicita, reasoning_effort non si manda");

        var spento = JsonDocument.Parse(
            OpenAiCompatibleProvider.BuildBodyFor(req, "none").ToJsonString()).RootElement;
        Check(spento.TryGetProperty("reasoning_effort", out var re) && re.GetString() == "none",
            "OpenAI: dove serve, reasoning_effort viaggia nella richiesta");

        Check(LlmProviders.Get(LlmProviderId.Ollama).ReasoningEffort == "none",
            "il catalogo spegne il ragionamento su Ollama: altrimenti i modelli piccoli non rispondono");
        Check(LlmProviders.Get(LlmProviderId.OpenRouter).ReasoningEffort == "none",
            "e lo spegne anche sui provider remoti: al gioco serve un JSON, non una catena di pensieri");

        // L'interruttore esiste per un caso solo: un server remoto che rifiuta «none» invece
        // di ignorarlo. Acceso, il campo non deve viaggiare affatto.
        try
        {
            LlmProviders.Reasoning = true;
            Check(LlmProviders.ConfigFor(LlmProviderId.OpenRouter).ReasoningEffort.Length == 0,
                "con reasoning acceso il campo non viaggia piu' nella richiesta");
            Check(LlmProviders.ConfigFor(LlmProviderId.Ollama, "http://pc:1234").ReasoningEffort.Length == 0,
                "e vale anche quando si sostituisce l'indirizzo");
        }
        finally
        {
            LlmProviders.Reasoning = false;    // le prove dopo questa contano sul valore di partenza
        }

        // Sostituire l'indirizzo non deve far cadere nient'altro. È successo davvero:
        // la copia era scritta a mano campo per campo, ReasoningEffort non era nell'elenco,
        // e il gioco — che passa SEMPRE un indirizzo — si ritrovava col ragionamento acceso.
        // Il controllo gira su tutte le proprietà, così vale anche per i campi di domani.
        foreach (var id in System.Enum.GetValues<LlmProviderId>())
        {
            var originale = LlmProviders.Get(id);
            var spostato = LlmProviders.ConfigFor(id, "http://altrove:1234/v1/");

            Check(spostato.BaseUrl == "http://altrove:1234/v1",
                $"{id}: l'indirizzo viene sostituito e la barra finale tolta");

            foreach (var prop in typeof(LlmProviderConfig).GetProperties())
            {
                if (prop.Name == nameof(LlmProviderConfig.BaseUrl)) continue;
                if (!Equals(prop.GetValue(originale), prop.GetValue(spostato)))
                {
                    Check(false, $"{id}: cambiando indirizzo si è perso {prop.Name}");
                    return;
                }
            }
        }

        Check(true, "cambiare indirizzo conserva tutto il resto della configurazione");

        var senzaSystem = OpenAiCompatibleProvider.BuildBodyFor(
            new LlmRequest { Model = "m", User = "ciao" });
        Check(JsonDocument.Parse(senzaSystem.ToJsonString()).RootElement
                .GetProperty("messages").GetArrayLength() == 1,
            "OpenAI: senza system si manda un solo messaggio, non uno vuoto");

        // --- formato Anthropic: system fuori, max_tokens obbligatorio ---
        var ant = JsonDocument.Parse(AnthropicProvider.BuildBodyFor(req).ToJsonString()).RootElement;
        Check(ant.GetProperty("system").GetString() == req.System,
            "Anthropic: il system è un campo a sé, non un messaggio");
        Check(ant.GetProperty("messages").GetArrayLength() == 1,
            "Anthropic: fra i messaggi resta solo l'utente");
        Check(ant.GetProperty("max_tokens").GetInt32() == 512,
            "Anthropic: max_tokens c'è sempre, perché senza la richiesta viene rifiutata");
        Check(ant.GetProperty("messages")[0].GetProperty("content")[0]
                 .GetProperty("text").GetString() == req.User,
            "Anthropic: il contenuto è un elenco di blocchi");

        // --- formato Gemini: contents/parts, modello nell'URL ---
        var gem = JsonDocument.Parse(GeminiProvider.BuildBodyFor(req).ToJsonString()).RootElement;
        Check(!gem.TryGetProperty("model", out _), "Gemini: il modello sta nell'URL, non nel corpo");
        Check(gem.GetProperty("contents")[0].GetProperty("parts")[0]
                 .GetProperty("text").GetString() == req.User, "Gemini: il testo sta dentro parts");
        Check(gem.GetProperty("systemInstruction").GetProperty("parts")[0]
                 .GetProperty("text").GetString() == req.System, "Gemini: il system è systemInstruction");
        Check(gem.GetProperty("generationConfig").GetProperty("maxOutputTokens").GetInt32() == 512,
            "Gemini: il tetto si chiama maxOutputTokens");
        Check(gem.GetProperty("generationConfig").GetProperty("responseMimeType").GetString()
                 == "application/json", "Gemini: la modalità JSON è un mime type");
    }

    /// <summary>Risposte registrate dai tre formati, lette senza rete.</summary>
    private static void CheckProviderResponseParsing()
    {
        var oai = OpenAiCompatibleProvider.ParseBodyFor("""
        {"choices":[{"message":{"role":"assistant","content":"  Ho paura.  "}}],
         "usage":{"prompt_tokens":120,"completion_tokens":18}}
        """);
        Check(oai.Text == "Ho paura.", "OpenAI: il testo viene letto e ripulito");
        Check(oai.PromptTokens == 120 && oai.CompletionTokens == 18, "OpenAI: i conteggi vengono letti");
        Check(oai.InlineError == null, "OpenAI: una risposta buona non segnala errori");

        var inline = OpenAiCompatibleProvider.ParseBodyFor("""
        {"error":{"message":"rate limited","type":"rate_limit"}}
        """);
        Check(inline.InlineError == "rate limited",
            "OpenAI: un errore nel corpo di una 200 viene riconosciuto, non scambiato per risposta vuota");

        // I modelli di ragionamento locali: il testo arriva in "reasoning" e "content" resta
        // vuoto. Finché la risposta è finita, va presa; se invece si è fermata per esaurimento
        // di token, il ragionamento NON è la risposta e va detto, altrimenti il monologo del
        // personaggio diventa il modello che discute con sé stesso e sembra tutto a posto.
        var ragiona = OpenAiCompatibleProvider.ParseBodyFor("""
        {"choices":[{"finish_reason":"stop",
                     "message":{"role":"assistant","content":"","reasoning":"Scappo."}}]}
        """);
        Check(ragiona.Text == "Scappo." && ragiona.InlineError == null,
            "OpenAI: un modello di ragionamento che ha finito vale come risposta");

        var troncato = OpenAiCompatibleProvider.ParseBodyFor("""
        {"choices":[{"finish_reason":"length",
                     "message":{"role":"assistant","content":"","reasoning":"Dunque, l'utente vuole"}}]}
        """);
        Check(troncato.Text.Length == 0 && troncato.InlineError != null
              && troncato.InlineError.Contains("token"),
            "OpenAI: un ragionamento troncato è un guasto, non un pensiero");

        var ant = AnthropicProvider.ParseBodyFor("""
        {"type":"message","content":[{"type":"thinking","thinking":"..."},
                                     {"type":"text","text":"Devo "},
                                     {"type":"text","text":"scappare."}],
         "usage":{"input_tokens":200,"output_tokens":9}}
        """);
        Check(ant.Text == "Devo scappare.", "Anthropic: i blocchi di testo vengono uniti");
        Check(ant.PromptTokens == 200 && ant.CompletionTokens == 9,
            "Anthropic: i conteggi si chiamano input/output_tokens");

        var antErr = AnthropicProvider.ParseBodyFor("""
        {"type":"error","error":{"type":"overloaded_error","message":"sovraccarico"}}
        """);
        Check(antErr.InlineError == "sovraccarico", "Anthropic: l'errore nel corpo viene riconosciuto");

        var gem = GeminiProvider.ParseBodyFor("""
        {"candidates":[{"content":{"parts":[{"text":"Non mi fido."}],"role":"model"},
                        "finishReason":"STOP"}],
         "usageMetadata":{"promptTokenCount":80,"candidatesTokenCount":7}}
        """);
        Check(gem.Text == "Non mi fido.", "Gemini: il testo viene estratto da parts");
        Check(gem.PromptTokens == 80 && gem.CompletionTokens == 7, "Gemini: i conteggi vengono letti");

        var bloccato = GeminiProvider.ParseBodyFor("""
        {"promptFeedback":{"blockReason":"SAFETY"}}
        """);
        Check(bloccato.InlineError != null && bloccato.InlineError.Contains("SAFETY"),
            "Gemini: un prompt bloccato lo dice, invece di sembrare una risposta vuota");
    }

    /// <summary>Gli elenchi dei modelli, che è da lì che si sceglie invece che a memoria.</summary>
    private static void CheckModelListParsing()
    {
        var m = OpenAiCompatibleProvider.ParseModels("""
        {"data":[{"id":"uno/gratis","name":"Uno","context_length":32768,
                  "pricing":{"prompt":"0","completion":"0"}},
                 {"id":"due/caro","name":"Due","context_length":200000,
                  "pricing":{"prompt":"0.000003","completion":"0.000015"}}]}
        """);
        Check(m.Count == 2, "formato OpenAI: entrambi i modelli vengono letti");
        Check(m[0].Free, "un modello a prezzo zero risulta gratuito");
        Check(!m[1].Free, "un modello a pagamento non risulta gratuito");
        Check(Math.Abs(m[1].PromptPricePerMillion - 3.0) < 1e-9,
            "i prezzi per token diventano prezzi per milione");
        Check(m[1].ContextLength == 200000, "la lunghezza di contesto viene letta");

        var g = GeminiProvider.ParseModels("""
        {"models":[{"name":"models/gemini-prova","displayName":"Prova","inputTokenLimit":1048576}]}
        """);
        Check(g.Count == 1 && g[0].Id == "gemini-prova",
            "Gemini: il prefisso models/ viene tolto, perché generateContent vuole l'id nudo");
    }

    /// <summary>Il catalogo dei provider, e la promessa di non inventare nomi di modelli.</summary>
    private static void CheckProviderCatalog()
    {
        foreach (var c in LlmProviders.All)
        {
            Check(c.BaseUrl.StartsWith("http", StringComparison.Ordinal), $"{c.Id}: indirizzo plausibile");
            Check(!c.BaseUrl.EndsWith("/", StringComparison.Ordinal),
                $"{c.Id}: l'indirizzo non finisce con una barra, altrimenti l'URL esce doppio");
            Check(c.DisplayName.Length > 0, $"{c.Id}: ha un nome leggibile");
            Check(c.KeyOptional || c.ApiKeyEnvVar.Length > 0,
                $"{c.Id}: o la chiave è facoltativa, o si sa dove cercarla");
        }

        Check(LlmProviders.Get(LlmProviderId.Anthropic).DefaultModel.Length > 0,
            "Anthropic ha un modello di partenza: la famiglia è nota");

        // Gli altri cataloghi cambiano troppo in fretta per scriverli nel codice: si
        // chiedono al provider. Un nome sbagliato darebbe un 404 che sembra un guasto.
        foreach (var id in new[] { LlmProviderId.OpenAi, LlmProviderId.Gemini,
                                   LlmProviderId.OpenRouter, LlmProviderId.Groq })
            Check(LlmProviders.Get(id).DefaultModel.Length == 0,
                $"{id}: nessun modello inventato nel codice, si usa ListModelsAsync");

        using var ollama = LlmProviders.Create(LlmProviderId.Ollama);
        Check(ollama.Ready, "Ollama è pronto senza chiave, perché gira in locale");

        using var anthropic = LlmProviders.Create(LlmProviderId.Anthropic, apiKey: "");
        if (!anthropic.Ready)
            Check(!anthropic.NotReadyReason.Contains("key-", StringComparison.OrdinalIgnoreCase)
               && anthropic.NotReadyReason.Contains("ANTHROPIC_API_KEY", StringComparison.Ordinal),
                "il messaggio dice dove mettere la chiave, senza mai mostrarne una");

        // L'indirizzo sostituito serve ai server locali, dove lo decide chi li ospita.
        using var custom = LlmProviders.Create(LlmProviderId.OpenAiCompatible, baseUrl: "http://pc:9000/v1/");
        Check(custom.Config.BaseUrl == "http://pc:9000/v1",
            "l'indirizzo passato a mano viene ripulito dalla barra finale");
    }

    /// <summary>
    /// Da dove arriva la chiave, e chi vince.
    ///
    /// <para>Il caso che conta è la chiave salvata mentre esiste anche una variabile
    /// d'ambiente: se vincesse l'ambiente, una chiave appena incollata verrebbe ignorata
    /// in silenzio, e chi la incolla passerebbe mezza giornata a chiedersi perché il
    /// provider risponde 401 con la chiave giusta sotto gli occhi.</para>
    /// </summary>
    private static void CheckApiKeySource()
    {
        var finto = new LlmProviderConfig
        {
            Id = LlmProviderId.OpenAiCompatible,
            BaseUrl = "http://127.0.0.1:9/v1",
            DisplayName = "prova",
            ApiKeyEnvVar = "FANGANRONPA_PROVA_KEY",
            ApiKeyUserFile = "user://prova-chiave.key",
        };

        // Si parte puliti: un file rimasto da una corsa precedente falserebbe tutto.
        LlmProvider.SaveApiKey(finto, "");
        OS.SetEnvironment(finto.ApiKeyEnvVar, "");

        Check(LlmProvider.ResolveApiKey(finto) == null, "senza niente non c'è nessuna chiave");
        Check(LlmProvider.SourceOf(finto) == LlmProvider.KeySource.None, "e la sorgente è «nessuna»");

        OS.SetEnvironment(finto.ApiKeyEnvVar, "dall-ambiente");
        Check(LlmProvider.ResolveApiKey(finto) == "dall-ambiente", "l'ambiente basta, se è l'unico");
        Check(LlmProvider.SourceOf(finto) == LlmProvider.KeySource.Environment,
            "e si sa che viene da lì");

        LlmProvider.SaveApiKey(finto, "  salvata-a-mano  ");
        Check(LlmProvider.ResolveApiKey(finto) == "salvata-a-mano",
            "la chiave salvata vince sull'ambiente, e perde gli spazi dell'incollata");
        Check(LlmProvider.SourceOf(finto) == LlmProvider.KeySource.Saved,
            "e si sa che è quella salvata");

        LlmProvider.SaveApiKey(finto, "   ");
        Check(LlmProvider.ResolveApiKey(finto) == "dall-ambiente",
            "salvare il vuoto toglie la chiave, e si torna all'ambiente");
        Check(!FileAccess.FileExists(finto.ApiKeyUserFile), "il file sparisce davvero");

        OS.SetEnvironment(finto.ApiKeyEnvVar, "");
    }

    /// <summary>
    /// L'interpretazione dei pensieri. Adesso che una sola IA muove tutti, conta soprattutto
    /// la lettura di piu' personaggi da un'unica risposta.
    /// </summary>
    private static void CheckThoughtParsing()
    {
        var pulito = ThoughtParser.ParseOne(
            """{"pensiero":"Non mi fido di lui.","intenzione":"seguirlo"}""");
        Check(pulito.Pensiero == "Non mi fido di lui.", "JSON pulito: il pensiero viene letto");
        Check(pulito.Intenzione == "seguirlo", "JSON pulito: l'intenzione viene letta");
        Check(pulito.Warnings.Count == 0, "JSON pulito: nessun avviso");

        var recintato = ThoughtParser.ParseOne(
            "```json\n{\"thought\":\"Ho paura.\",\"intention\":\"nascondermi\"}\n```");
        Check(recintato.Pensiero == "Ho paura.", "il recinto di codice viene tolto");
        Check(recintato.Intenzione == "nascondermi", "le chiavi inglesi vengono accettate");

        var circondato = ThoughtParser.ParseOne(
            "Ecco la risposta:\n{\"pensiero\":\"Devo agire.\"}\nSpero vada bene.");
        Check(circondato.Pensiero == "Devo agire.", "il JSON annegato nella prosa viene ripescato");
        Check(circondato.Warnings.Count > 0, "ma il fatto viene segnalato");

        var prosa = ThoughtParser.ParseOne("Makoto è spaventato e vorrebbe scappare.");
        Check(prosa.Pensiero == "Makoto è spaventato e vorrebbe scappare.",
            "senza JSON il testo intero diventa il pensiero: meglio grezzo che un turno perso");
        Check(prosa.Warnings.Count > 0, "e viene segnalato");

        // --- una sola IA, tutti i personaggi in una risposta ---
        var elenco = ThoughtParser.ParseMany("""
        [{"id":"makoto","pensiero":"Devo indagare.","intenzione":"perquisire"},
         {"id":"byakuya","pensiero":"Sono circondato da idioti.","intenzione":"isolarmi"}]
        """);
        Check(elenco.Count == 2, "forma a elenco: tutti i personaggi vengono letti");
        Check(elenco[0].CharacterId == "makoto", "forma a elenco: l'id viene letto");
        Check(elenco[1].Intenzione == "isolarmi", "forma a elenco: le intenzioni arrivano");

        var dizionario = ThoughtParser.ParseMany("""
        {"makoto":{"pensiero":"Devo indagare."},"kyoko":{"pensiero":"Osservo."}}
        """);
        Check(dizionario.Count == 2, "forma a dizionario: tutti i personaggi vengono letti");
        Check(dizionario.Any(t => t.CharacterId == "kyoko"), "forma a dizionario: la chiave diventa l'id");

        var annidato = ThoughtParser.ParseMany("""
        ```json
        {"personaggi":[{"id":"leon","pensiero":"Voglio uscire."}]}
        ```
        """);
        Check(annidato.Count == 1 && annidato[0].CharacterId == "leon",
            "forma annidata sotto una chiave contenitore, dentro un recinto di codice");

        Check(ThoughtParser.ParseMany("non è JSON").Count == 0,
            "una risposta illeggibile dà zero pensieri, non pensieri inventati");
    }

    public static async Task<int> ProbeRizzoAsync()
    {
        using var client = new RizzoClient(timeout: TimeSpan.FromSeconds(60));

        var questions = new List<RizzoQuestion>
        {
            new ScoreQuestion
            {
                Id = "qualita_occasione",
                Instructions = "Quanto è non sorvegliata questa stanza in questo momento, dal punto di vista del personaggio?",
                Levels = new[]
                {
                    "Molto sorvegliata: più persone guardano nella sua direzione.",
                    "Sorvegliata: qualcuno potrebbe accorgersi di ciò che fa.",
                    "Poco sorvegliata: la presenza altrui è distratta.",
                    "Quasi non sorvegliata: nessuno sembra in grado di accorgersene.",
                    "Del tutto non sorvegliata: è completamente non osservato.",
                },
            },
        };

        var state = SampleState();
        state["contesto_attuale"] = new JsonObject
        {
            ["turno"] = 12,
            ["stanza"] = "Aula di Scherma",
            ["personaggi_presenti"] = new JsonArray
            {
                new JsonObject { ["nome"] = "Takumi Sato", ["note"] = "Da solo, le dà le spalle." },
            },
        };

        try
        {
            var d = await client.AskAsync(state, questions, CancellationToken.None);
            var occ = d["qualita_occasione"];

            if (occ == null)
            {
                GD.Print("!! sonda Rizzo: il server ha risposto senza la domanda richiesta");
                return 1;
            }

            GD.Print($"   sonda Rizzo: qualita_occasione = "
                   + $"{occ.NormalizedScore?.ToString("F3") ?? "astenuta"}  "
                   + $"({occ.InputTokens} token in, {d.Timing.TotalSeconds:F2} s)");

            if (occ.Status == RizzoStatus.Unknown)
            {
                GD.Print($"!! sonda Rizzo: stato non riconosciuto \"{occ.RawStatus}\" — il formato è cambiato?");
                return 1;
            }
            if (occ.InputTokens == 0)
            {
                GD.Print("!! sonda Rizzo: input_tokens a zero — il formato è cambiato?");
                return 1;
            }
            return 0;
        }
        catch (RizzoException e)
        {
            GD.Print($"   sonda Rizzo saltata: {e.Message.Split('\n')[0]}");
            return 0;
        }
    }
}
