using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace Fanganronpa.Data;

/// <summary>
/// Scansiona <c>Assets/Characters/</c> e costruisce un <see cref="CharacterPackage"/>
/// per ogni sottocartella che contiene un <c>metadata.json</c> valido.
///
/// Il caricamento non lancia mai eccezioni verso l'alto: ogni problema finisce in
/// <see cref="CharacterPackage.Warnings"/> o in <see cref="LastErrors"/>, così un
/// pacchetto scritto male salta la singola voce invece di far cadere il gioco.
/// </summary>
public static class PackageLoader
{
    /// <summary>Cartella radice in cui cercare i pacchetti.</summary>
    public const string PackagesRoot = "res://Assets/Characters";

    /// <summary>Errori dell'ultima scansione che non appartengono a un pacchetto specifico.</summary>
    public static List<string> LastErrors { get; } = new();

    /// <summary>
    /// Elenca i pacchetti disponibili, in ordine alfabetico di id.
    /// Una cartella senza <c>metadata.json</c> viene ignorata in silenzio
    /// (è il caso di <c>custom/</c>, che ne ha solo un .example).
    /// </summary>
    public static List<CharacterPackage> ScanPackages()
    {
        LastErrors.Clear();
        var packages = new List<CharacterPackage>();

        using var dir = DirAccess.Open(PackagesRoot);
        if (dir == null)
        {
            LastErrors.Add($"Cartella pacchetti non trovata: {PackagesRoot}");
            return packages;
        }

        var ids = new List<string>(dir.GetDirectories());
        ids.Sort(StringComparer.OrdinalIgnoreCase);

        foreach (string id in ids)
        {
            string metaPath = $"{PackagesRoot}/{id}/metadata.json";
            if (!FileAccess.FileExists(metaPath))
                continue; // cartella senza metadata.json: non è un pacchetto

            var pkg = LoadPackage(id, metaPath);
            if (pkg != null)
                packages.Add(pkg);
        }

        return packages;
    }

    /// <summary>Carica un singolo pacchetto. Restituisce null solo se metadata.json è illeggibile.</summary>
    private static CharacterPackage? LoadPackage(string id, string metaPath)
    {
        string raw = ReadText(metaPath);
        if (raw.Length == 0)
        {
            LastErrors.Add($"[{id}] metadata.json vuoto o illeggibile.");
            return null;
        }

        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            root = doc.RootElement.Clone();
        }
        catch (JsonException e)
        {
            LastErrors.Add($"[{id}] metadata.json non è JSON valido: {e.Message}");
            return null;
        }

        string dirPath = $"{PackagesRoot}/{id}";
        var pkg = new CharacterPackage
        {
            Id = id,
            Name = Str(root, "name", id),
            Description = Str(root, "description", ""),
            DeclaredCount = Int(root, "characters", 0),
            DirectoryPath = dirPath,
        };

        if (!root.TryGetProperty("character-list", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            pkg.Warnings.Add("metadata.json non ha un array \"character-list\".");
            return pkg;
        }

        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in list.EnumerateArray())
        {
            string cid = Str(entry, "id", "");
            string codeFile = Str(entry, "code", "");
            string imageFile = Str(entry, "image", "");

            if (cid.Length == 0 || codeFile.Length == 0)
            {
                pkg.Warnings.Add("Voce senza \"id\" o \"code\": saltata.");
                continue;
            }
            if (!seenIds.Add(cid))
            {
                pkg.Warnings.Add($"Id duplicato \"{cid}\": seconda occorrenza saltata.");
                continue;
            }

            string codePath = $"{dirPath}/character-code/{codeFile}";
            string imagePath = $"{dirPath}/character-image/{imageFile}";

            if (!FileAccess.FileExists(codePath))
            {
                pkg.Warnings.Add($"[{cid}] file codice mancante: {codeFile}");
                continue;
            }

            var def = LoadCharacter(cid, codePath, imagePath, id, pkg.Warnings);
            if (def != null)
                pkg.Characters.Add(def);
        }

        if (pkg.CountMismatch)
            pkg.Warnings.Add($"\"characters\" dichiara {pkg.DeclaredCount} ma sono stati caricati {pkg.Characters.Count}.");

        return pkg;
    }

    /// <summary>Legge un file di personaggio e ne costruisce la definizione.</summary>
    private static CharacterDefinition? LoadCharacter(
        string cid, string codePath, string imagePath, string packageId, List<string> warnings)
    {
        string raw = ReadText(codePath);
        if (raw.Length == 0)
        {
            warnings.Add($"[{cid}] file codice vuoto o illeggibile.");
            return null;
        }

        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            root = doc.RootElement.Clone();
        }
        catch (JsonException e)
        {
            warnings.Add($"[{cid}] JSON non valido: {e.Message}");
            return null;
        }

        var (display, secret) = Pair(root, "name");
        var (ult, secretUlt) = Pair(root, "ultimate");

        if (display.Length == 0)
        {
            warnings.Add($"[{cid}] campo \"name\" vuoto: voce saltata.");
            return null;
        }

        bool hasImage = FileAccess.FileExists(imagePath);
        if (!hasImage)
            warnings.Add($"[{cid}] immagine mancante: {imagePath.GetFile()}");

        string rawSex = Str(root, "sex", "");
        var sex = ParseSex(rawSex);
        if (sex == Sex.Unspecified)
        {
            warnings.Add(rawSex.Length == 0
                ? $"[{cid}] chiave \"sex\" assente: trattato come neutro."
                : $"[{cid}] valore \"sex\" non riconosciuto ({rawSex}): atteso M, F o NB.");
        }

        return new CharacterDefinition
        {
            Id = cid,
            Tint = FallbackTint(cid),
            DisplayName = display,
            // slot segreto vuoto significa "nessun travestimento": il nome vero coincide
            TrueName = secret.Length > 0 ? secret : display,
            DisplayUltimate = ult,
            SecretUltimate = secretUlt,
            Sex = sex,
            Eta = Int(root, "age", 16),
            Description = Str(root, "description", ""),
            Backstory = Str(root, "backstory", ""),
            Behaviour = Str(root, "behaviour", ""),
            ImagePath = hasImage ? imagePath : "",
            PackageId = packageId,
        };
    }

    /// <summary>Converte la chiave "sex" del JSON. Qualsiasi altro valore è Unspecified.</summary>
    private static Sex ParseSex(string raw) => raw.Trim().ToUpperInvariant() switch
    {
        "M" => Sex.Male,
        "F" => Sex.Female,
        "NB" => Sex.NonBinary,
        _ => Sex.Unspecified,
    };

    /// <summary>
    /// Colore di ripiego per i personaggi senza segnalino: una tinta stabile ricavata
    /// dall'id. Serve ai pacchetti ancora senza artwork, dove altrimenti tutti i
    /// segnalini uscirebbero dello stesso grigio e nessuno sarebbe distinguibile.
    /// Viene sovrascritto da <see cref="SampleBackground"/> appena l'immagine esiste.
    /// </summary>
    private static Color FallbackTint(string id)
    {
        uint h = 2166136261u;
        foreach (char c in id)
            h = (h ^ c) * 16777619u;

        float hue = (h % 360u) / 360f;
        // saturazione e luminosità variano poco, così le tinte restano distinguibili
        // anche fra loro e il testo sopra mantiene contrasto
        float sat = 0.42f + ((h >> 9) % 18u) / 100f;
        float val = 0.68f + ((h >> 17) % 16u) / 100f;
        return Color.FromHsv(hue, sat, val);
    }

    // ---------------------------------------------------------------- immagini

    /// <summary>
    /// Carica il segnalino e ne ricava il colore di fondo. Idempotente: se la texture
    /// è già presente non fa nulla. Va chiamata prima di mostrare il personaggio.
    /// </summary>
    public static void EnsureMarker(CharacterDefinition def)
    {
        if (def.Marker != null || def.ImagePath.Length == 0)
            return; // senza immagine resta il colore di ripiego da FallbackTint

        Image? img = null;

        // In editor e in export, un PNG importato da Godot è una risorsa.
        if (ResourceLoader.Exists(def.ImagePath))
        {
            var tex = GD.Load<Texture2D>(def.ImagePath);
            if (tex != null)
            {
                def.Marker = tex;
                img = tex.GetImage();
            }
        }

        // Pacchetti aggiunti dall'utente dopo l'export non sono risorse importate:
        // si leggono direttamente dal disco.
        if (def.Marker == null)
        {
            img = Image.LoadFromFile(def.ImagePath);
            if (img != null)
                def.Marker = ImageTexture.CreateFromImage(img);
        }

        if (img != null)
            def.Tint = SampleBackground(img);
    }

    /// <summary>
    /// Ricava il colore di fondo del segnalino campionando un anello appena dentro
    /// il bordo bianco (che è il 6,8% del lato) e prendendo il colore più frequente.
    /// Il ritratto raramente tocca tutti i lati, quindi la moda è lo sfondo.
    /// </summary>
    private static Color SampleBackground(Image img)
    {
        int w = img.GetWidth(), h = img.GetHeight();
        if (w < 16 || h < 16)
            return new Color(0.5f, 0.5f, 0.55f);

        if (img.IsCompressed())
            img.Decompress();

        int inset = Mathf.Max(2, (int)(w * 0.10f)); // oltre il bordo bianco
        var counts = new Dictionary<int, (int n, Color c)>();

        void Take(int x, int y)
        {
            x = Mathf.Clamp(x, 0, w - 1);
            y = Mathf.Clamp(y, 0, h - 1);
            Color c = img.GetPixel(x, y);
            if (c.A < 0.5f) return;
            // il bordo bianco non è un colore identificativo
            if (c.R > 0.93f && c.G > 0.93f && c.B > 0.93f) return;
            int key = ((int)(c.R * 15) << 8) | ((int)(c.G * 15) << 4) | (int)(c.B * 15);
            counts[key] = counts.TryGetValue(key, out var e) ? (e.n + 1, e.c) : (1, c);
        }

        for (int i = 0; i < 9; i++)
        {
            int t = inset + (w - 2 * inset) * i / 8;
            Take(t, inset);          // lato alto
            Take(t, h - inset);      // lato basso
            Take(inset, t);          // lato sinistro
            Take(w - inset, t);      // lato destro
        }

        Color best = new(0.5f, 0.5f, 0.55f);
        int bestN = 0;
        foreach (var (n, c) in counts.Values)
            if (n > bestN) { bestN = n; best = c; }

        return best;
    }

    // ---------------------------------------------------------------- utilità

    private static string ReadText(string path)
    {
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        return f == null ? "" : f.GetAsText();
    }

    private static string Str(JsonElement e, string key, string fallback) =>
        e.ValueKind == JsonValueKind.Object
        && e.TryGetProperty(key, out var v)
        && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? fallback
            : fallback;

    /// <summary>
    /// Legge un numero intero, tollerando che arrivi come stringa: i file di personaggio
    /// li scrive una persona, e «"age": "17"» è normale. Un valore che non si capisce
    /// torna al fallback. TryGetInt32 lancia su un elemento che non è un numero, quindi
    /// il tipo va guardato prima di chiedergli il valore.
    /// </summary>
    private static int Int(JsonElement e, string key, int fallback)
    {
        if (!e.TryGetProperty(key, out var v)) return fallback;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n)) return n;
        if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out int s)) return s;
        return fallback;
    }

    /// <summary>Legge un array [usato, segreto]; tollera stringa singola o campo assente.</summary>
    private static (string, string) Pair(JsonElement e, string key)
    {
        if (!e.TryGetProperty(key, out var v))
            return ("", "");

        if (v.ValueKind == JsonValueKind.String)
            return (v.GetString() ?? "", "");

        if (v.ValueKind != JsonValueKind.Array)
            return ("", "");

        string a = "", b = "";
        int i = 0;
        foreach (var item in v.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                if (i == 0) a = item.GetString() ?? "";
                else if (i == 1) b = item.GetString() ?? "";
            }
            if (++i >= 2) break;
        }
        return (a, b);
    }
}
