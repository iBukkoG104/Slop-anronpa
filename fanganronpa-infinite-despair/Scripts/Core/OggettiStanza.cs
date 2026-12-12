using System.Text.Json;
using Godot;

namespace Fanganronpa.Core;

/// <summary>
/// Gli oggetti scritti a mano in <c>Assets/Map/oggetti-stanze.json</c>, deposti nelle
/// stanze a ogni nuova partita. Il file elenca i piani, le stanze e gli id completi
/// (<c>base.kitchenKnife</c>) di ciò che deve trovarsi lì; le camere degli studenti non
/// ci sono perché nascono a runtime — il loro kit è scelto in <see cref="GameSession.StartSimulation"/>.
///
/// <para>Come <see cref="ItemCatalog"/>, non lancia mai eccezioni verso l'alto: piano,
/// stanza o oggetto sconosciuto è un avviso e una riga saltata, non una partita che non parte.</para>
/// </summary>
public static class OggettiStanza
{
    public const string FilePath = "res://Assets/Map/oggetti-stanze.json";

    /// <summary>Depone nelle stanze ciò che il file di authoring dichiara.</summary>
    public static void Spawn(GameSession session)
    {
        string raw;
        using (var f = FileAccess.Open(FilePath, FileAccess.ModeFlags.Read))
        {
            if (f == null)
            {
                GD.PushWarning($"[OggettiStanza] {FilePath} assente: le stanze nascono vuote.");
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
            GD.PushWarning($"[OggettiStanza] JSON non valido ({e.Message}): le stanze nascono vuote.");
            return;
        }

        if (!root.TryGetProperty("piani", out var piani) || piani.ValueKind != JsonValueKind.Array)
        {
            GD.PushWarning($"[OggettiStanza] {FilePath} non ha l'array \"piani\".");
            return;
        }

        foreach (var piano in piani.EnumerateArray())
        {
            string pianoId = Str(piano, "id", "");
            var floor = session.FindFloor(pianoId);
            if (floor == null)
            {
                GD.PushWarning($"[OggettiStanza] piano sconosciuto \"{pianoId}\"; saltato.");
                continue;
            }

            if (!piano.TryGetProperty("stanze", out var stanze)) continue;
            foreach (var stanza in stanze.EnumerateArray())
            {
                string roomId = Str(stanza, "id", "");
                if (floor.Find(roomId) == null)
                {
                    GD.PushWarning($"[OggettiStanza] stanza sconosciuta \"{pianoId}/{roomId}\"; saltata.");
                    continue;
                }

                if (!stanza.TryGetProperty("oggetti", out var oggetti)) continue;
                foreach (var o in oggetti.EnumerateArray())
                {
                    if (o.ValueKind != JsonValueKind.String)
                    {
                        GD.PushWarning($"[OggettiStanza] \"{roomId}\" ha un oggetto che non è un id; saltato.");
                        continue;
                    }

                    var item = ItemCatalog.Find(o.GetString() ?? "");
                    if (item == null)
                    {
                        GD.PushWarning($"[OggettiStanza] oggetto sconosciuto \"{o.GetString()}\" in {roomId}; saltato.");
                        continue;
                    }
                    session.ItemsIn(roomId).Add(item);
                }
            }
        }
    }

    private static string Str(JsonElement e, string key, string fallback) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? fallback
            : fallback;
}
