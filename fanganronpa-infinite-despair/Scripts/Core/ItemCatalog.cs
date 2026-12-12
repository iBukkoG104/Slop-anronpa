using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace Fanganronpa.Core;

/// <summary>
/// Gli oggetti che la madre conosce, letti dai file json dei pacchetti. Il formato è
/// quello di <c>Assets/Items/base_pack.json</c>: un <c>id_pack</c> e una lista di
/// categorie, ognuna una lista di oggetti. L'id completo è <c>&lt;id_pack&gt;.&lt;id&gt;</c>
/// (es. <c>base.carpenteryKit</c>) ed è la chiave con cui la madre verificherà
/// precondizioni e prove, e con cui <c>oggetti-stanze.json</c> cita gli oggetti nelle stanze.
///
/// <para>I pacchetti si leggono da <c>res://Assets/Items/</c> (quelli spediti col gioco) e
/// da <c>user://Items/</c> (quelli dell'autrice o dell'utente, che a parità di id vincono
/// sui primi): la prima lettura crea la cartella utente, così c'è dove trascinare i propri
/// json. Il caricamento non lancia mai eccezioni verso l'alto — come <c>PackageLoader</c>
/// coi pacchetti di personaggi: un file scritto male finisce in <see cref="Errors"/> e salta.</para>
///
/// <para>Per ora del file si leggono id, nome e categoria: danno, sanguinamento e contenuti
/// dei contenitori arriveranno quando ci sarà chi li consuma.</para>
/// </summary>
public static class ItemCatalog
{
    /// <summary>Le cartelle da scandire, in ordine: le ultime vincono a parità di id.</summary>
    public static readonly string[] Roots = { "res://Assets/Items", "user://Items" };

    /// <summary>Problemi dell'ultima lettura, per chi vuole mostrarli o verificarli.</summary>
    public static List<string> Errors { get; } = new();

    private static Item[]? _all;

    /// <summary>Il catalogo, caricato alla prima richiesta e tenuto per tutta la sessione.</summary>
    public static Item[] All => _all ??= Load();

    /// <summary>L'oggetto con quell'id completo (<c>base.hammer</c>), o <c>null</c> se non c'è.</summary>
    public static Item? Find(string fullId) => All.FirstOrDefault(i => i.Id == fullId);

    /// <summary>Azzera i seriali: una nuova partita è un mondo nuovo, e la numerazione
    /// riparte da #01. Lo chiama <c>GameSession.StartSimulation</c>.</summary>
    public static void ResetSeriali() => _seriali.Clear();

    private static readonly Dictionary<string, int> _seriali = new();
    private static readonly HashSet<string> _inCorso = new();

    /// <summary>
    /// Una copia viva dell'oggetto, col suo seriale — una numerazione <b>per tipo</b> che non
    /// si riutilizza mai, così «Martello #01» resta se stesso anche dopo che il primo martello
    /// è sparito dalla partita. Se è un contenitore, nasce pieno dal manifest del pacchetto,
    /// con contenuti a loro volta istanziati (annidamento: ok; un contenitore che contiene,
    /// direttamente o no, se stesso nasce vuoto e si registra in <see cref="Errors"/> — è un
    /// pacchetto scritto male, non un motivo per far cadere il gioco con uno stack overflow).
    /// </summary>
    public static Item NuovaIstanza(Item prototipo)
    {
        int n = _seriali.GetValueOrDefault(prototipo.Id) + 1;
        _seriali[prototipo.Id] = n;
        var istanza = prototipo with { Serial = n };

        if (prototipo.Contains.Count > 0 && _inCorso.Add(prototipo.Id))
        {
            try
            {
                istanza.Contents = new Inventory();
                foreach (string id in prototipo.Contains)
                {
                    var contenuto = Find(id);
                    if (contenuto == null)
                        Errors.Add($"{prototipo.Id}: il contenuto \"{id}\" non è in nessun pacchetto; mancante.");
                    else
                        istanza.Contents.Add(contenuto);
                }
            }
            finally { _inCorso.Remove(prototipo.Id); }
        }

        return istanza;
    }

    private static Item[] Load()
    {
        Errors.Clear();
        var perId = new Dictionary<string, Item>();

        foreach (string root in Roots)
        {
            // La cartella utente nasce qui: vuota ma esistente, perché c'è dove mettere i
            // pacchetti propri. Quella di res:// esiste per costruzione.
            if (!DirAccess.DirExistsAbsolute(root))
                DirAccess.MakeDirRecursiveAbsolute(root);

            using var dir = DirAccess.Open(root);
            if (dir == null)
            {
                Errors.Add($"Cartella oggetti illeggibile: {root}");
                continue;
            }

            // GetFiles non ordina: l'ordine decide chi vince a parità di id, quindi lo fissa.
            var files = dir.GetFiles().Where(f => f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)).ToArray();
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string file in files)
                ReadPack($"{root}/{file}", perId);
        }

        return perId.Values.OrderBy(i => i.Id, StringComparer.Ordinal).ToArray();
    }

    /// <summary>Legge un pacchetto e versa i suoi oggetti in <paramref name="perId"/>.</summary>
    private static void ReadPack(string path, Dictionary<string, Item> perId)
    {
        string raw;
        using (var f = FileAccess.Open(path, FileAccess.ModeFlags.Read))
        {
            if (f == null)
            {
                Errors.Add($"{path}: illeggibile; saltato.");
                return;
            }
            raw = f.GetAsText();
        }

        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            root = doc.RootElement.Clone();
        }
        catch (JsonException e)
        {
            Errors.Add($"{path}: JSON non valido ({e.Message}); saltato.");
            return;
        }

        string pack = Str(root, "id_pack", "");
        if (root.ValueKind != JsonValueKind.Object || pack.Length == 0)
        {
            // Non è un pacchetto di oggetti: si tira avanti senza rompere il gioco.
            Errors.Add($"{path}: manca \"id_pack\", non è un pacchetto oggetti; saltato.");
            return;
        }

        if (!root.TryGetProperty("categories", out var cats) || cats.ValueKind != JsonValueKind.Array)
        {
            Errors.Add($"{path}: manca l'array \"categories\"; saltato.");
            return;
        }

        foreach (var cat in cats.EnumerateArray())
        {
            // Ogni categoria è un oggetto con una chiave sola: la chiave è il nome
            // («Strumenti», «Armi»…), il valore è la lista degli oggetti.
            foreach (var prop in cat.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Array) continue;

                foreach (var entry in prop.Value.EnumerateArray())
                {
                    string id = Str(entry, "id", "");
                    string name = Str(entry, "name", "");
                    if (id.Length == 0 || name.Length == 0)
                    {
                        Errors.Add($"{path}: oggetto senza \"id\" o \"name\" in \"{prop.Name}\"; saltato.");
                        continue;
                    }

                    // Contenuti e armi: solo ciò che il loop dei turni consuma. Danno,
                    // sanguinamento e isTool restano nel file per chi li leggerà dopo.
                    bool arma = entry.TryGetProperty("isWeapon", out var w) && w.ValueKind == JsonValueKind.True;
                    var contiene = new List<string>();
                    if (entry.TryGetProperty("contains", out var c) && c.ValueKind == JsonValueKind.Array)
                        foreach (var v in c.EnumerateArray())
                            if (v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s)
                                contiene.Add(s);

                    string fullId = $"{pack}.{id}";
                    var item = new Item
                    {
                        Id = fullId,
                        Name = name,
                        Category = prop.Name,
                        Description = Str(entry, "description", ""),
                        IsWeapon = arma,
                        Contains = contiene,
                    };
                    if (!perId.TryAdd(fullId, item))
                    {
                        perId[fullId] = item;
                        Errors.Add($"{fullId}: id duplicato, vince quello di {path}.");
                    }
                }
            }
        }
    }

    private static string Str(JsonElement e, string key, string fallback) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? fallback
            : fallback;
}
