using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;

namespace Fanganronpa.Core;

/// <summary>
/// I due registri su file di una partita, in <c>user://logs/</c>, aperti da
/// <see cref="GameSession.StartSimulation"/> e chiusi alla partita dopo.
///
/// <list type="bullet">
///   <item><b>…_dettaglio.jsonl</b> — una riga JSON per evento, con dentro i corpi delle
///   richieste e delle risposte <i>parola per parola</i>: i prompt al modello, il JSON
///   dello stato e delle domande a Rizzo-Flow, le probabilità che ha restituito, e
///   l'azione che la madre ha campionato da quelle probabilità. È il registro che serve a
///   rifare un sistema: dice cosa è stato chiesto, cosa è tornato, e cosa ne è stato
///   fatto.</item>
///   <item><b>…_cronaca.txt</b> — tutte le <b>voci</b> in ordine, leggibili: battute, annunci
///   del preside e pensieri. I pensieri sono marcati <c>(pensa)</c>: a gioco un pensiero non
///   lo sente nessuno, e la riga deve dirlo anche a chi legge il registro.</item>
/// </list>
///
/// <para>Una riga per riga, con <c>AutoFlush</c>: un registro che si perde quando il
/// programma cade è inutile proprio nel caso per cui lo si tiene. Costa una scrittura
/// ogni qualche secondo, e un turno dura decine di secondi.</para>
///
/// <para><b>Niente chiavi API.</b> Si registrano i corpi delle richieste, non le
/// intestazioni: la chiave vive solo lì (vedi <c>LlmProvider.Authenticate</c>) e qui non
/// arriva mai.</para>
/// </summary>
public static class GameLog
{
    /// <summary>
    /// A falso non si apre né si scrive niente. Lo spengono le verifiche headless, che
    /// avviano decine di partite e non devono lasciare decine di file in giro.
    /// </summary>
    public static bool Enabled { get; set; } = true;

    private static readonly object Gate = new();
    private static StreamWriter? _detail;
    private static StreamWriter? _story;

    /// <summary>
    /// Il turno a cui attribuire le righe. Lo posa il loop quando il turno comincia,
    /// perché chi scrive — il client di Rizzo, un provider — non lo sa e non deve saperlo.
    /// </summary>
    public static int Turn { get; set; }

    /// <summary>Percorsi assoluti dei due file aperti, vuoti se non c'è registro.</summary>
    public static string DetailPath { get; private set; } = "";
    public static string StoryPath { get; private set; } = "";

    /// <summary>Apre una coppia di file nuova per questa partita, e chiude la precedente.</summary>
    public static void Start(string title, IEnumerable<Participant> cast)
    {
        Stop();
        if (!Enabled) return;

        try
        {
            string dir = ProjectSettings.GlobalizePath("user://logs");
            Directory.CreateDirectory(dir);

            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            DetailPath = Path.Combine(dir, $"{stamp}_dettaglio.jsonl");
            StoryPath = Path.Combine(dir, $"{stamp}_cronaca.txt");

            _detail = new StreamWriter(DetailPath, append: true) { AutoFlush = true };
            _story = new StreamWriter(StoryPath, append: true) { AutoFlush = true };

            _story.WriteLine($"=== {title} — {DateTime.Now:dd/MM/yyyy HH:mm} ===");
            _story.WriteLine();

            GD.Print($"[GameLog] dettaglio: {DetailPath}");
            GD.Print($"[GameLog] cronaca:   {StoryPath}");
        }
        catch (Exception e)
        {
            // Un registro che non si apre non deve impedire di giocare.
            GD.PushWarning($"[GameLog] registro non aperto: {e.Message}");
            Stop();
            return;
        }

        Detail("partita.inizio", title, new JsonObject
        {
            ["cast"] = Array(cast.Select(p => (JsonNode)new JsonObject
            {
                ["id"] = p.Character.Id,
                ["nome"] = p.Character.DisplayName,
                ["vero_nome"] = p.Character.TrueName,
                ["piano"] = p.FloorId,
                ["stanza"] = p.RoomId,
            })),
        });
    }

    /// <summary>Chiude i file. Chiamarla due volte non fa niente.</summary>
    public static void Stop()
    {
        lock (Gate)
        {
            _detail?.Dispose();
            _story?.Dispose();
            _detail = null;
            _story = null;
            DetailPath = "";
            StoryPath = "";
        }
    }

    // ---------------------------------------------------------------- dettaglio

    /// <summary>Un evento con dentro un oggetto JSON già costruito.</summary>
    public static void Detail(string evento, string chi = "", JsonNode? dati = null) =>
        WriteDetail(evento, chi, dati);

    /// <summary>
    /// Un evento con dentro JSON <b>come stringa</b>: il corpo di una richiesta o di una
    /// risposta, esattamente come è passato sul filo. Se non è JSON — il corpo di un
    /// errore HTTP spesso non lo è — finisce come testo, invece di far perdere la riga.
    /// </summary>
    public static void DetailRaw(string evento, string chi, string raw)
    {
        JsonNode? node;
        try { node = JsonNode.Parse(raw); }
        catch (Exception) { node = JsonValue.Create(raw); }
        WriteDetail(evento, chi, node);
    }

    /// <summary>
    /// Com'è finito un turno: per ciascuno l'azione <b>campionata</b>, dove è andato, con
    /// chi ha parlato e i sensori letti. È la parte che non si ricostruisce dalle risposte
    /// di Rizzo: quelle danno le probabilità, questa dice cosa ne è uscito.
    /// </summary>
    public static void Outcome(TurnReport report)
    {
        if (_detail == null) return;

        Detail("turno.esito", "", new JsonObject
        {
            ["turno"] = report.Turn,
            ["secondi_cloud"] = Math.Round(report.CloudSeconds, 2),
            ["secondi_rizzo"] = Math.Round(report.RizzoSeconds, 2),
            ["problemi"] = Array(report.Problems.Select(p => (JsonNode)JsonValue.Create(p)!)),
            ["esiti"] = Array(report.Outcomes.Select(o =>
            {
                var riga = new JsonObject
                {
                    ["id"] = o.Who.Character.Id,
                    ["nome"] = o.Who.Character.DisplayName,
                    ["azione"] = o.Action,
                    ["piano"] = o.Who.FloorId,
                    ["stanza"] = o.Who.RoomId,
                    ["fermo_da"] = o.Who.StillTurns,
                };

                if (o.ToRoomId.Length > 0) riga["destinazione"] = o.ToRoomId;
                if (o.TargetId.Length > 0) riga["bersaglio"] = o.TargetId;
                if (o.Topic.Length > 0) riga["argomento"] = o.Topic;
                if (o.Intent.Length > 0) riga["intenzione"] = o.Intent;
                if (o.Problem.Length > 0) riga["problema"] = o.Problem;

                var sensori = new JsonObject();
                foreach (var kv in o.Sensors) sensori[kv.Key] = Math.Round(kv.Value, 4);
                riga["sensori"] = sensori;

                return (JsonNode)riga;
            })),
        });
    }

    // ---------------------------------------------------------------- le voci

    /// <summary>
    /// Una voce della cronaca. Va in tutti e due i file: nel dettaglio come evento JSON,
    /// nella cronaca come riga leggibile. Nella cronaca un pensiero è marcato <c>(pensa)</c>,
    /// altrimenti sembrerebbe detto a chi era presente.
    /// </summary>
    public static void Voice(SpokenThought v)
    {
        if (_detail == null && _story == null) return;

        string evento = v.IsAnnouncement ? "annuncio" : v.Spoken ? "battuta" : "pensiero";

        var dati = new JsonObject
        {
            ["turno"] = v.Turn,
            ["capitolo"] = v.Chapter,
            ["testo"] = v.Text,
        };
        if (v.To != null) dati["a"] = v.To.DisplayName;
        WriteDetail(evento, v.Speaker, dati);

        // Rientrato: gli annunci del preside sono discorsi di più righe, e senza rientro
        // la seconda riga sembra detta da qualcun altro.
        string testo = v.Text.Replace("\n", "\n        ");

        string chi = v.IsAnnouncement ? $"{v.Speaker}: "
                   : v.Spoken ? $"{v.Speaker} → {v.To?.DisplayName ?? "nessuno"}: "
                   : $"{v.Speaker} (pensa): ";

        Write(_story, $"[T{v.Turn:00}] {chi}{testo}");
    }

    // ---------------------------------------------------------------- scrittura

    private static void WriteDetail(string evento, string chi, JsonNode? dati)
    {
        if (_detail == null) return;

        var riga = new JsonObject
        {
            ["t"] = DateTime.Now.ToString("HH:mm:ss.fff"),
            ["turno"] = Turn,
            ["evento"] = evento,
        };
        if (chi.Length > 0) riga["chi"] = chi;
        if (dati != null) riga["dati"] = dati;

        Write(_detail, riga.ToJsonString());
    }

    /// <summary>
    /// I pensieri arrivano da quindici richieste in parallelo, quindi da quindici thread:
    /// senza il lucchetto due righe finirebbero intrecciate nello stesso file.
    /// </summary>
    private static void Write(StreamWriter? w, string line)
    {
        if (w == null) return;

        lock (Gate)
        {
            try { w.WriteLine(line); }
            catch (Exception e) { GD.PushWarning($"[GameLog] riga perduta: {e.Message}"); }
        }
    }

    private static JsonArray Array(IEnumerable<JsonNode> items)
    {
        var a = new JsonArray();
        foreach (var n in items) a.Add(n);
        return a;
    }
}
