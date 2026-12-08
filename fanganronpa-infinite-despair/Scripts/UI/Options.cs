using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Fanganronpa.Core;
using Fanganronpa.Core.Llm;

namespace Fanganronpa.UI;

/// <summary>
/// Schermata delle opzioni. Per ora copre le due cose da cui dipende la simulazione: il
/// <b>provider LLM</b> che muove i personaggi e il server <b>Rizzo-Flow</b> che quantifica.
///
/// <para>La chiave API <b>si incolla qui</b>, ma non si vede e non finisce mai in
/// <c>settings.cfg</c>: va nel file <c>user://*.key</c> del provider, che è lo stesso posto
/// da cui il gioco la leggeva già. La casella non mostra mai la chiave salvata — dice solo
/// che c'è e da dove viene — perché mostrarla la metterebbe in ogni screenshot.</para>
/// </summary>
public partial class Options : Control
{
    public const string MainMenuScene = "res://Scenes/MainMenu.tscn";

    private VBoxContainer _providerRows = null!;
    private Label _providerDetail = null!, _providerState = null!, _modelHint = null!;
    private Label _rizzoStatus = null!, _statusLine = null!;
    private LineEdit _modelField = null!, _baseUrlField = null!, _rizzoField = null!;
    private LineEdit _keyField = null!;
    private Label _keyHint = null!;
    private Button _keySave = null!;
    private Button _listModelsButton = null!, _testLlmButton = null!, _testRizzoButton = null!;
    private OptionButton _modelPicker = null!;

    private CancellationTokenSource? _work;

    public override void _Ready()
    {
        AppSettings.Load();

        const string col = "Margin/Page/Body";
        _providerRows = GetNode<VBoxContainer>($"{col}/ProviderPanel/Column/Rows");
        _providerDetail = GetNode<Label>($"{col}/DetailPanel/Column/ProviderDetail");
        _providerState = GetNode<Label>($"{col}/DetailPanel/Column/ProviderState");
        _keyField = GetNode<LineEdit>($"{col}/DetailPanel/Column/KeyRow/KeyField");
        _keySave = GetNode<Button>($"{col}/DetailPanel/Column/KeyRow/KeySave");
        _keyHint = GetNode<Label>($"{col}/DetailPanel/Column/KeyHint");
        _modelField = GetNode<LineEdit>($"{col}/DetailPanel/Column/ModelRow/ModelField");
        _modelPicker = GetNode<OptionButton>($"{col}/DetailPanel/Column/ModelRow/ModelPicker");
        _listModelsButton = GetNode<Button>($"{col}/DetailPanel/Column/ModelRow/ListButton");
        _modelHint = GetNode<Label>($"{col}/DetailPanel/Column/ModelHint");
        _baseUrlField = GetNode<LineEdit>($"{col}/DetailPanel/Column/UrlRow/UrlField");
        _testLlmButton = GetNode<Button>($"{col}/DetailPanel/Column/TestRow/TestButton");

        _rizzoField = GetNode<LineEdit>($"{col}/DetailPanel/Column/RizzoRow/RizzoField");
        _testRizzoButton = GetNode<Button>($"{col}/DetailPanel/Column/RizzoRow/RizzoTest");
        _rizzoStatus = GetNode<Label>($"{col}/DetailPanel/Column/RizzoStatus");

        _statusLine = GetNode<Label>("Margin/Page/BottomBar/StatusLine");

        GetNode<Button>("Margin/Page/BottomBar/BackButton").Pressed += GoBack;

        _modelField.TextChanged += t =>
        {
            AppSettings.Models[AppSettings.Provider] = t.Trim();
            Say(t.Trim().Length > 0 ? "" : "Senza modello il provider non può rispondere.");
        };

        _baseUrlField.TextChanged += t => AppSettings.BaseUrls[AppSettings.Provider] = t.Trim();
        _rizzoField.TextChanged += t => AppSettings.RizzoEndpoint = t.Trim();

        _modelPicker.ItemSelected += i =>
        {
            string scelto = _modelPicker.GetItemText((int)i);
            _modelField.Text = scelto;
            AppSettings.Models[AppSettings.Provider] = scelto;
        };

        _keySave.Pressed += SaveKey;
        _keyField.TextSubmitted += _ => SaveKey();

        _listModelsButton.Pressed += () => _ = ListModelsAsync();
        _testLlmButton.Pressed += () => _ = TestLlmAsync();
        _testRizzoButton.Pressed += () => _ = TestRizzoAsync();

        BuildProviderList();
        ShowProvider(AppSettings.Provider);
        _rizzoField.Text = AppSettings.RizzoEndpoint;
    }

    public override void _ExitTree()
    {
        _work?.Cancel();
        _work?.Dispose();
        AppSettings.Save();
    }

    private void GoBack()
    {
        AppSettings.Save();
        GetTree().ChangeSceneToFile(MainMenuScene);
    }

    // ---------------------------------------------------------------- elenco provider

    private void BuildProviderList()
    {
        foreach (Node c in _providerRows.GetChildren())
        {
            _providerRows.RemoveChild(c);
            c.QueueFree();
        }

        foreach (var cfg in LlmProviders.All)
        {
            using var sonda = LlmProviders.Create(cfg.Id, AppSettings.BaseUrlFor(cfg.Id));
            _providerRows.AddChild(ProviderRow.Create(
                cfg, sonda.HasApiKey, cfg.Id == AppSettings.Provider,
                AppSettings.Models.TryGetValue(cfg.Id, out string? m) ? m : cfg.DefaultModel,
                () => Select(cfg.Id)));
        }
    }

    private void Select(LlmProviderId id)
    {
        AppSettings.Provider = id;
        AppSettings.Save();
        BuildProviderList();
        ShowProvider(id);
    }

    private void ShowProvider(LlmProviderId id)
    {
        var cfg = LlmProviders.Get(id);
        using var provider = LlmProviders.Create(id, AppSettings.BaseUrlFor(id));

        _providerDetail.Text = cfg.DisplayName;

        _providerState.Text = provider.Ready
            ? (provider.HasApiKey ? "Chiave trovata." : "Server locale: non richiede una chiave.")
            : provider.NotReadyReason;
        _providerState.ThemeTypeVariation = provider.Ready ? "LabelDim" : "LabelPink";

        ShowKey(cfg);

        _modelField.Text = AppSettings.CurrentModel;
        _baseUrlField.Text = AppSettings.BaseUrlFor(id);

        _modelPicker.Clear();
        _modelPicker.Disabled = true;
        _modelPicker.Text = "—";

        // Il catalogo di Anthropic è noto; per tutti gli altri non c'è una lista scritta nel
        // codice apposta, perché invecchierebbe. Va chiesta al provider.
        _modelHint.Text = cfg.DefaultModel.Length > 0
            ? "Modello di partenza noto. «Elenca modelli» mostra cos'altro offre l'account."
            : "Nessun modello predefinito: premi «Elenca modelli» e scegline uno. "
            + "I cataloghi cambiano, quindi non sono scritti nel codice.";

        _testLlmButton.Disabled = !provider.Ready;
        Say("");
    }

    // ---------------------------------------------------------------- chiave

    /// <summary>
    /// Dice se c'è una chiave e da dove viene, senza mostrarla mai. La casella resta
    /// vuota anche quando una chiave c'è: non è un dimenticanza, è che riempirla di
    /// pallini farebbe credere di poterla rileggere.
    /// </summary>
    private void ShowKey(LlmProviderConfig cfg)
    {
        _keyField.Text = "";

        if (cfg.ApiKeyUserFile.Length == 0)
        {
            _keyField.Editable = false;
            _keySave.Disabled = true;
            _keyHint.Text = $"{cfg.DisplayName} non usa una chiave.";
            return;
        }

        _keyField.Editable = true;
        _keySave.Disabled = false;

        _keyHint.Text = LlmProvider.SourceOf(cfg) switch
        {
            LlmProvider.KeySource.Saved =>
                $"Chiave salvata in {cfg.ApiKeyUserFile}. Incollane un'altra per sostituirla, "
                + "oppure premi «Salva» con la casella vuota per toglierla.",

            LlmProvider.KeySource.Environment =>
                $"Chiave presa dalla variabile d'ambiente {cfg.ApiKeyEnvVar}. "
                + "Una chiave salvata qui avrebbe la precedenza.",

            _ => cfg.KeyOptional
                ? "Nessuna chiave: per questo provider spesso non serve."
                : $"Nessuna chiave. Incollala qui: finisce in {cfg.ApiKeyUserFile}, "
                + "mai nelle impostazioni, e non viene mai mostrata.",
        };
    }

    /// <summary>Salva la chiave incollata, o la toglie se la casella è vuota.</summary>
    private void SaveKey()
    {
        var cfg = LlmProviders.Get(AppSettings.Provider);
        string chiave = _keyField.Text.Trim();
        bool toglie = chiave.Length == 0;

        LlmProvider.SaveApiKey(cfg, chiave);

        // La casella si svuota subito: la chiave non deve restare a schermo un secondo
        // piu' del necessario.
        _keyField.Text = "";

        // L'elenco a sinistra mostra chi ha una chiave: va rifatto, o resta una bugia.
        BuildProviderList();
        ShowProvider(AppSettings.Provider);

        // Dopo ShowProvider, che chiude con un Say vuoto: prima, il messaggio sparirebbe.
        Say(toglie
            ? $"Chiave di {cfg.DisplayName} tolta."
            : $"Chiave di {cfg.DisplayName} salvata.");
    }

    // ---------------------------------------------------------------- azioni

    private void Say(string text, bool problema = false)
    {
        _statusLine.Text = text;
        _statusLine.ThemeTypeVariation = problema ? "LabelPink" : "LabelDim";
    }

    /// <summary>Un solo lavoro di rete per volta: il precedente viene annullato.</summary>
    private CancellationToken Restart()
    {
        _work?.Cancel();
        _work?.Dispose();
        _work = new CancellationTokenSource();
        return _work.Token;
    }

    private async Task ListModelsAsync()
    {
        var ct = Restart();
        var id = AppSettings.Provider;

        _listModelsButton.Disabled = true;
        Say($"Chiedo il catalogo a {LlmProviders.Get(id).DisplayName}…");

        try
        {
            using var provider = LlmProviders.Create(id, AppSettings.BaseUrlFor(id));
            var modelli = await provider.ListModelsAsync(ct);

            if (ct.IsCancellationRequested) return;

            if (modelli.Count == 0)
            {
                Say("Nessun modello restituito: il provider non espone il catalogo, "
                  + "oppure la chiave non è valida. Si può scrivere il nome a mano.", true);
                return;
            }

            _modelPicker.Clear();
            foreach (var m in modelli.OrderBy(m => m.Id)) _modelPicker.AddItem(m.Id);
            _modelPicker.Disabled = false;

            int gratis = modelli.Count(m => m.Free);
            Say($"{modelli.Count} modelli disponibili"
              + (gratis > 0 ? $", di cui {gratis} gratuiti." : "."));
        }
        catch (OperationCanceledException) { /* sostituito da un'altra richiesta */ }
        catch (Exception e)
        {
            Say($"Catalogo non raggiungibile: {e.Message}", true);
        }
        finally
        {
            if (IsInstanceValid(_listModelsButton)) _listModelsButton.Disabled = false;
        }
    }

    private async Task TestLlmAsync()
    {
        var ct = Restart();
        var id = AppSettings.Provider;
        string modello = AppSettings.CurrentModel;

        if (modello.Length == 0)
        {
            Say("Prima serve un modello: scrivilo o prendilo dal catalogo.", true);
            return;
        }

        _testLlmButton.Disabled = true;
        Say($"Provo {modello}…");

        try
        {
            using var provider = LlmProviders.Create(id, AppSettings.BaseUrlFor(id));

            // Richiesta minima: verifica indirizzo, chiave e nome del modello spendendo
            // una manciata di token.
            var esito = await provider.AskAsync(new LlmRequest
            {
                Model = modello,
                User = "Rispondi con una sola parola: pronto.",
                MaxTokens = 16,
                Temperature = 0,
                Label = "prova dalle opzioni",
            }, ct);

            if (ct.IsCancellationRequested) return;

            Say(esito.Ok
                ? $"Funziona. Risposta in {esito.Seconds:0.0}s, "
                + $"{esito.PromptTokens}+{esito.CompletionTokens} token"
                + (esito.Attempts > 1 ? $", {esito.Attempts} tentativi." : ".")
                : esito.Error!, !esito.Ok);
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Say($"Prova fallita: {e.Message}", true);
        }
        finally
        {
            if (IsInstanceValid(_testLlmButton)) _testLlmButton.Disabled = false;
        }
    }

    private async Task TestRizzoAsync()
    {
        var ct = Restart();
        _testRizzoButton.Disabled = true;
        _rizzoStatus.Text = "Contatto il server…";
        _rizzoStatus.ThemeTypeVariation = "LabelDim";

        try
        {
            using var rizzo = new RizzoClient(AppSettings.RizzoEndpoint);

            var stato = new System.Text.Json.Nodes.JsonObject
            {
                ["situazione"] = "Prova di connessione dalla schermata delle opzioni.",
            };

            var risposta = await rizzo.AskAsync(stato, new System.Collections.Generic.List<RizzoQuestion>
            {
                new BooleanQuestion
                {
                    Id = "prova",
                    Instructions = "Questa è una prova di connessione?",
                    TrueDescription = "sì, è una prova",
                    FalseDescription = "no, non è una prova",
                },
            }, ct);

            if (ct.IsCancellationRequested) return;

            _rizzoStatus.Text =
                $"Rizzo-Flow risponde. {risposta.Timing.TotalSeconds:0.00}s, "
              + $"{risposta.MaxInputTokens} token di input sul budget di "
              + $"{RizzoClient.ContextBudgetTokens}.";
            _rizzoStatus.ThemeTypeVariation = "LabelDim";
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            _rizzoStatus.Text = e.Message;
            _rizzoStatus.ThemeTypeVariation = "LabelPink";
        }
        finally
        {
            if (IsInstanceValid(_testRizzoButton)) _testRizzoButton.Disabled = false;
        }
    }
}
