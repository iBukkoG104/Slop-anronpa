using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Fanganronpa.Core.Llm;

/// <summary>Cosa un personaggio pensa e cosa vorrebbe fare, in questo turno.</summary>
public sealed class CharacterThought
{
    /// <summary>A chi appartiene. Con una sola IA che muove tutti, va letto dalla risposta.</summary>
    public string CharacterId { get; init; } = "";

    /// <summary>Il monologo interiore. È ciò che poi domina i sensori di Rizzo-Flow.</summary>
    public string Pensiero { get; init; } = "";

    /// <summary>Cosa vorrebbe fare. <b>Un desiderio, non una decisione:</b> decide il madre.</summary>
    public string Intenzione { get; init; } = "";

    /// <summary>
    /// Quello che dice a voce alta a chi è con lui. Vuota è normale: la si chiede soltanto
    /// quando nella stanza c'è qualcun altro, e se nessuno sente non c'è niente da dire.
    /// </summary>
    public string Battuta { get; init; } = "";

    /// <summary>
    /// La sinossi della memoria a lungo termine, riscritta dal personaggio. Presente solo
    /// nei turni in cui si compatta, perché solo lì viene chiesta: vedi
    /// <c>PromptBuilder.SynopsisRequest</c>.
    ///
    /// <para>Vuota è un caso normale, non un errore: chi chiama ripiega sul compattamento
    /// della madre (<c>CharacterMemory.FoldWithModel</c> lo fa da sé).</para>
    /// </summary>
    public string Sinossi { get; init; } = "";

    /// <summary>Il testo come è arrivato, per i log e per capire cosa è andato storto.</summary>
    public string Raw { get; init; } = "";

    /// <summary>Cosa non tornava nella risposta. Vuoto se era pulita.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Legge i pensieri dalla risposta del modello.
///
/// <para>I modelli non rispettano il formato richiesto in modo affidabile: incorniciano il
/// JSON in un blocco di codice, lo circondano di spiegazioni, oppure rispondono in prosa.
/// Qui si prova a scendere la scala dei casi, e <b>l'ultimo gradino non fallisce mai</b>:
/// il testo intero diventa il pensiero. Un pensiero grezzo vale piu' di un turno perso.</para>
/// </summary>
public static class ThoughtParser
{
    /// <summary>Legge il pensiero di un singolo personaggio.</summary>
    public static CharacterThought ParseOne(string content, string characterId = "")
    {
        string text = content.Trim();
        var warnings = new List<string>();
        string candidate = StripCodeFence(text);

        int start = candidate.IndexOf('{');
        int end = candidate.LastIndexOf('}');

        if (start >= 0 && end > start)
        {
            try
            {
                using var doc = JsonDocument.Parse(candidate[start..(end + 1)]);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    var t = FromObject(doc.RootElement, content, characterId, warnings);
                    if (t != null)
                    {
                        if (start > 0 || end < candidate.Length - 1)
                            warnings.Add("il JSON era circondato da altro testo");
                        return t;
                    }
                    warnings.Add("JSON valido ma senza campo \"pensiero\"");
                }
            }
            catch (JsonException)
            {
                warnings.Add("il blocco fra graffe non è JSON valido");
            }
        }
        else
        {
            warnings.Add("nessun oggetto JSON nella risposta");
        }

        return new CharacterThought
        {
            CharacterId = characterId, Pensiero = text, Raw = content, Warnings = warnings,
        };
    }

    /// <summary>
    /// Legge i pensieri di <b>tutti</b> i personaggi da una sola risposta: è la forma che
    /// serve adesso che una sola IA muove l'intero cast. Accetta sia un oggetto con una
    /// chiave per personaggio, sia un elenco di oggetti con dentro l'id.
    /// </summary>
    public static IReadOnlyList<CharacterThought> ParseMany(string content)
    {
        var risultati = new List<CharacterThought>();
        string candidate = StripCodeFence(content.Trim());

        int start = candidate.IndexOfAny(new[] { '{', '[' });
        int end = Math.Max(candidate.LastIndexOf('}'), candidate.LastIndexOf(']'));
        if (start < 0 || end <= start) return risultati;

        try
        {
            using var doc = JsonDocument.Parse(candidate[start..(end + 1)]);
            var root = doc.RootElement;

            // Forma a elenco: [{ "id": "makoto", "pensiero": "..." }, …]
            if (root.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in root.EnumerateArray())
                {
                    if (el.ValueKind != JsonValueKind.Object) continue;
                    string id = First(el, "id", "character_id", "personaggio", "character");
                    var t = FromObject(el, content, id, new List<string>());
                    if (t != null) risultati.Add(t);
                }
                return risultati;
            }

            if (root.ValueKind != JsonValueKind.Object) return risultati;

            // Forma annidata sotto una chiave contenitore.
            foreach (string wrapper in new[] { "personaggi", "characters", "thoughts", "pensieri" })
                if (root.TryGetProperty(wrapper, out var inner))
                    return ParseMany(inner.GetRawText());

            // Forma a dizionario: { "makoto": { "pensiero": "..." }, … }
            foreach (var prop in root.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Object) continue;
                var t = FromObject(prop.Value, content, prop.Name, new List<string>());
                if (t != null) risultati.Add(t);
            }
        }
        catch (JsonException)
        {
            // Nessun pensiero leggibile: chi chiama decide se ritentare. Meglio una lista
            // vuota che pensieri inventati.
        }

        return risultati;
    }

    private static CharacterThought? FromObject(
        JsonElement o, string raw, string characterId, List<string> warnings)
    {
        string pensiero = First(o, "pensiero", "thought", "pensamento", "monologo");
        if (pensiero.Length == 0) return null;

        return new CharacterThought
        {
            CharacterId = characterId.Length > 0
                ? characterId
                : First(o, "id", "character_id", "personaggio", "character"),
            Pensiero = pensiero,
            Intenzione = First(o, "intenzione", "intention", "intent", "azione_desiderata", "azione"),
            Battuta = First(o, "battuta", "dialogo", "frase", "detto", "line", "speech"),
            Sinossi = First(o, "sinossi", "synopsis", "memoria", "riassunto", "summary"),
            Raw = raw,
            Warnings = warnings,
        };
    }

    private static string First(JsonElement o, params string[] names)
    {
        foreach (string n in names)
            if (o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String)
                return v.GetString() ?? "";
        return "";
    }

    /// <summary>Toglie il recinto ```json … ``` quando il modello ci incornicia la risposta.</summary>
    public static string StripCodeFence(string text)
    {
        string t = text.Trim();
        if (!t.StartsWith("```", StringComparison.Ordinal)) return t;

        int firstLineEnd = t.IndexOf('\n');
        if (firstLineEnd < 0) return t;

        string body = t[(firstLineEnd + 1)..];
        int closing = body.LastIndexOf("```", StringComparison.Ordinal);
        return (closing >= 0 ? body[..closing] : body).Trim();
    }
}
