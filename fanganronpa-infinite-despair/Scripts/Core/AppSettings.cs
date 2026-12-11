using System.Collections.Generic;
using Godot;
using Fanganronpa.Core.Llm;

namespace Fanganronpa.Core;

/// <summary>
/// Le impostazioni dell'applicazione, salvate in <c>user://settings.cfg</c>.
///
/// <para><b>Qui dentro non finiscono mai le chiavi API.</b> Quelle stanno nelle variabili
/// d'ambiente o nei file <c>user://*.key</c>, e questo file viene letto e scritto spesso:
/// mescolarci un segreto significherebbe copiarlo in giro senza accorgersene. Qui si salva
/// soltanto <i>quale</i> provider usare e con quale modello.</para>
/// </summary>
public static class AppSettings
{
    private const string Path = "user://settings.cfg";

    private const string SezioneLlm = "llm";
    private const string SezioneRizzo = "rizzo";

    /// <summary>Il provider con cui girano le simulazioni.</summary>
    public static LlmProviderId Provider { get; set; } = LlmProviderId.Anthropic;

    /// <summary>Il modello scelto, per ciascun provider: cambiando provider non si perde.</summary>
    public static Dictionary<LlmProviderId, string> Models { get; } = new();

    /// <summary>Indirizzo sostituito, per i server locali. Vuoto = quello di catalogo.</summary>
    public static Dictionary<LlmProviderId, string> BaseUrls { get; } = new();

    public static double Temperature { get; set; } = 1.0;
    public static int MaxTokens { get; set; } = 1024;

    /// <summary>Dove risponde Rizzo-Flow.</summary>
    public static string RizzoEndpoint { get; set; } = RizzoClient.DefaultEndpoint;

    /// <summary>Il modello corrente del provider corrente, o quello di catalogo.</summary>
    public static string CurrentModel =>
        Models.TryGetValue(Provider, out string? m) && m.Length > 0
            ? m
            : LlmProviders.Get(Provider).DefaultModel;

    /// <summary>L'indirizzo corrente del provider indicato, o quello di catalogo.</summary>
    public static string BaseUrlFor(LlmProviderId id) =>
        BaseUrls.TryGetValue(id, out string? u) && u.Length > 0 ? u : LlmProviders.Get(id).BaseUrl;

    /// <summary>Costruisce il provider attivo, con indirizzo e modello scelti.</summary>
    public static LlmProvider CreateProvider() =>
        LlmProviders.Create(Provider, BaseUrlFor(Provider));

    public static void Load()
    {
        var cfg = new ConfigFile();
        if (cfg.Load(Path) != Error.Ok) return;      // nessun file: restano i valori di partenza

        string nome = (string)cfg.GetValue(SezioneLlm, "provider", Provider.ToString());
        if (System.Enum.TryParse(nome, out LlmProviderId id)) Provider = id;

        Temperature = (double)cfg.GetValue(SezioneLlm, "temperature", Temperature);
        MaxTokens = (int)cfg.GetValue(SezioneLlm, "max_tokens", MaxTokens);
        LlmProviders.Reasoning =
            (bool)cfg.GetValue(SezioneLlm, "reasoning", LlmProviders.Reasoning);

        Models.Clear();
        BaseUrls.Clear();
        foreach (var p in LlmProviders.All)
        {
            string m = (string)cfg.GetValue(SezioneLlm, $"model_{p.Id}", "");
            if (m.Length > 0) Models[p.Id] = m;

            string u = (string)cfg.GetValue(SezioneLlm, $"baseurl_{p.Id}", "");
            if (u.Length > 0) BaseUrls[p.Id] = u;
        }

        RizzoEndpoint = (string)cfg.GetValue(SezioneRizzo, "endpoint", RizzoEndpoint);
    }

    public static void Save()
    {
        var cfg = new ConfigFile();

        cfg.SetValue(SezioneLlm, "provider", Provider.ToString());
        cfg.SetValue(SezioneLlm, "temperature", Temperature);
        cfg.SetValue(SezioneLlm, "max_tokens", MaxTokens);
        cfg.SetValue(SezioneLlm, "reasoning", LlmProviders.Reasoning);

        foreach (var kv in Models) cfg.SetValue(SezioneLlm, $"model_{kv.Key}", kv.Value);
        foreach (var kv in BaseUrls) cfg.SetValue(SezioneLlm, $"baseurl_{kv.Key}", kv.Value);

        cfg.SetValue(SezioneRizzo, "endpoint", RizzoEndpoint);

        cfg.Save(Path);
    }
}
