using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Fanganronpa.Core;
using Fanganronpa.UI;
using Fanganronpa.Data;

namespace Fanganronpa.Tests;

/// <summary>
/// Verifica da riga di comando, senza interfaccia:
///   godot-mono --headless res://Scenes/HeadlessCheck.tscn
/// Controlla il caricamento dei pacchetti e l'invariante del roster su molte estrazioni.
/// </summary>
public partial class HeadlessCheck : Node
{
    public override void _Ready()
    {
        int failures = 0;

        // Le verifiche avviano decine di partite: senza questo lascerebbero decine di
        // coppie di file in user://logs/. Chi vuole il registro di una verifica lo
        // riaccende dove serve, come fa CheckRegistro.
        GameLog.Enabled = false;

        var packages = PackageLoader.ScanPackages();
        GD.Print($"== Pacchetti trovati: {packages.Count}");
        foreach (string e in PackageLoader.LastErrors)
        {
            GD.Print($"   ERRORE: {e}");
            failures++;
        }

        foreach (var pkg in packages)
        {
            GD.Print($"-- {pkg.Id}: \"{pkg.Name}\" | {pkg.Characters.Count} voci | dichiarate {pkg.DeclaredCount} | giocabile={pkg.IsPlayable}");
            foreach (string w in pkg.Warnings)
                GD.Print($"   avviso: {w}");

            int noSex = pkg.Characters.Count(c => c.Sex == Sex.Unspecified);
            int noImg = pkg.Characters.Count(c => c.ImagePath.Length == 0);
            GD.Print($"   sesso: {pkg.Characters.Count(c => c.Sex == Sex.Male)}M "
                   + $"{pkg.Characters.Count(c => c.Sex == Sex.Female)}F "
                   + $"{pkg.Characters.Count(c => c.Sex == Sex.NonBinary)}NB"
                   + (noSex > 0 ? $"  ({noSex} non dichiarato)" : "")
                   + (noImg > 0 ? $"  |  {noImg} senza immagine" : ""));

            int disguised = pkg.Characters.Count(c => c.IsDisguised);
            if (disguised > 0)
                GD.Print($"   travestiti: {string.Join(", ", pkg.Characters.Where(c => c.IsDisguised).Select(c => $"{c.Id} -> {c.DisplayName}/{c.TrueName}"))}");
        }

        foreach (var p in packages.Where(p => p.IsPlayable && p.Characters.Count >= 10))
            failures += CheckRosterInvariant(p);

        var main = packages.FirstOrDefault(p => p.IsPlayable && p.Characters.Count >= 10);
        if (main == null)
        {
            GD.Print("!! Nessun pacchetto abbastanza grande per testare il roster.");
            GetTree().Quit(1);
            return;
        }

        // Invariante: nessun nome presentato duplicato, nessuna persona duplicata.
        var rng = new RandomNumberGenerator();
        rng.Seed = 12345;
        var seenCombos = new Dictionary<string, int>();
        const int runs = 500;

        for (int i = 0; i < runs; i++)
        {
            var roster = RosterBuilder.Build(main, RosterBuilder.DefaultRosterSize, rng);

            var names = roster.Select(r => r.DisplayName).ToList();
            var trues = roster.Select(r => r.TrueName).ToList();

            if (names.Count != names.Distinct().Count())
            {
                GD.Print($"!! FALLITO run {i}: nome presentato duplicato -> {string.Join(", ", names)}");
                failures++;
                break;
            }
            if (trues.Count != trues.Distinct().Count())
            {
                GD.Print($"!! FALLITO run {i}: stessa persona due volte -> {string.Join(", ", trues)}");
                failures++;
                break;
            }

            // traccia quali configurazioni di Mukuro escono e con chi
            bool junko = roster.Any(r => r.Id == "junko");
            bool disg  = roster.Any(r => r.Id == "mukuro-disguise");
            bool norm  = roster.Any(r => r.Id == "mukuro-normal");
            string key = $"junko={junko} disguise={disg} normal={norm}";
            seenCombos[key] = seenCombos.GetValueOrDefault(key) + 1;

            if (junko && disg)
            {
                GD.Print($"!! FALLITO run {i}: Junko e Mukuro travestita insieme.");
                failures++;
                break;
            }
            if (disg && norm)
            {
                GD.Print($"!! FALLITO run {i}: due versioni di Mukuro insieme.");
                failures++;
                break;
            }
        }

        GD.Print($"== Invariante del roster su {runs} estrazioni da \"{main.Id}\":");
        foreach (var kv in seenCombos.OrderByDescending(k => k.Value))
            GD.Print($"   {kv.Value,4}x  {kv.Key}");

        // La selezione del cast: invariante a mano e a caso, taglie da 6 a 32,
        // personaggi pescati da piu' pacchetti insieme.
        failures += SelectionChecks.Run();

        // La planimetria della Hope's Peak: integrita' delle stanze e grafo di adiacenze.
        failures += MapChecks.Run();

        // La memoria dei personaggi: budget di token e distribuzione dei fatti.
        failures += MemoryChecks.Run();

        // Il prompt verso il modello cloud: isolamento fra personaggi, travestimenti,
        // vocabolario della fase e budget.
        failures += PromptChecks.Run();

        // Il loop dei turni, con modello e Rizzo finti: nessuna rete, risultati ripetibili.
        failures += LoopChecks.Run();

        // La finestra dei pensieri: BBCode messo al sicuro e nomi colorati giusti.
        failures += ThoughtChecks.Run();

        // L'inventario dei personaggi: cosa entra, cosa esce, e che non si mescoli.
        failures += InventoryChecks.Run();

        // Gli oggetti nel loop dei turni: prendi, esamina, perquisisci e le armi
        // davvero presenti, anche dentro i contenitori.
        failures += OggettiChecks.Run();

        // La salute fisica: undici parti del corpo, il sangue per età, le soglie del
        // 30% e del 45% esatte, e il gruppo sanguigno pescato una volta per partita.
        failures += SaluteChecks.Run();

        // Il menu «genera oggetto»: catalogo senza id doppi, clamp dentro lo schermo.
        failures += MenuChecks.Run();

        // I due client di rete: forma delle richieste e lettura di risposte registrate,
        // senza bisogno di server attivi né di chiave API.
        failures += ClientChecks.RunOffline();

        // Le tre schermate vengono costruite davvero: _Ready gira e si vedono
        // eventuali null reference o usi sbagliati delle API di Godot.
        CallDeferred(nameof(CheckScenes), failures, main.Id);
    }

    private async void CheckScenes(int failures, string packageId)
    {
        var session = GameSession.Instance;
        var pkg = PackageLoader.ScanPackages().FirstOrDefault(p => p.Id == packageId);
        if (session != null && pkg != null)
        {
            session.StartSimulation(pkg);

            // Gli oggetti di avvio, su una partita vera: cucina e kit nelle camere.
            failures += SpawnChecks.Run(session);
        }

        foreach (string path in new[]
        {
            "res://Scenes/MainMenu.tscn",
            "res://Scenes/PackageSelect.tscn",
            "res://Scenes/Supervision.tscn",
            "res://Scenes/Options.tscn",
        })
        {
            var packed = GD.Load<PackedScene>(path);
            if (packed == null)
            {
                GD.Print($"!! {path}: scena non caricabile"); failures++; continue;
            }
            var inst = packed.Instantiate();
            AddChild(inst);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            int nodes = CountNodes(inst);
            GD.Print($"   {path.GetFile(),-22} costruita: {nodes} nodi");

            // I menu si verificano mentre la supervisione è in albero: dopo, le celle
            // sono già liberate e non ci sarebbe più nulla da guardare.
            if (path == "res://Scenes/Supervision.tscn")
            {
                failures += CheckRoomMenu(inst);
                failures += CheckStudentMenu(inst);
            }

            inst.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        // La pianta deve restare una pianta.
        if (session != null) failures += await CheckPlanOverlaps(session);

        // Il server Rizzo-Flow vero, se gira: unica verifica che il formato sul filo
        // sia ancora quello atteso. Saltata senza fallire quando il server non c'e'.
        failures += await ClientChecks.ProbeRizzoAsync();

        GD.Print(failures == 0 ? "== TUTTO OK" : $"== {failures} PROBLEMI");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    /// <summary>
    /// Monta ogni piano come lo monta la schermata di supervisione e misura i rettangoli
    /// che escono dal layout di Godot: <b>nessuna stanza deve finire addosso a un'altra</b>.
    ///
    /// <para>Serve perché il difetto si vede solo a layout fatto. Una cella il cui ingombro
    /// minimo supera il riquadro che le spetta viene disegnata lo stesso, più grande, e
    /// sborda sulla vicina: la geometria della mappa resta giusta e lo schermo no. Controllare
    /// le coordinate non basta, bisogna guardare i pixel.</para>
    /// </summary>
    private async Task<int> CheckPlanOverlaps(GameSession session)
    {
        const float larghezza = 1220f;
        int problemi = 0, segnalati = 0;

        var host = new Control { CustomMinimumSize = new Vector2(larghezza, 900) };
        AddChild(host);

        foreach (var floor in session.Floors)
        {
            var grid = new PlanGrid();
            host.AddChild(grid);
            grid.Begin(floor.GridWidth, floor.GridHeight);

            var messe = new List<(string Nome, Control Cella)>();

            foreach (var room in floor.Rooms)
            {
                var cella = RoomCell.Create(room, session.InRoom(floor.Id, room.Id).ToList(), false, false);
                grid.Place(cella, room);
                messe.Add((room.Name, cella));
            }

            grid.Size = new Vector2(larghezza, grid.GetCombinedMinimumSize().Y);

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            var celle = messe
                .Select(m => (m.Nome, Rect: new Rect2(m.Cella.Position, m.Cella.Size)))
                .ToList();

            for (int i = 0; i < celle.Count; i++)
            for (int j = i + 1; j < celle.Count; j++)
            {
                if (!celle[i].Rect.Intersects(celle[j].Rect)) continue;

                problemi++;
                if (segnalati++ < 6)
                    GD.Print($"!! FALLITO {floor.Id}: «{celle[i].Nome}» {celle[i].Rect} e "
                           + $"«{celle[j].Nome}» {celle[j].Rect} si sovrappongono a schermo");
            }

            grid.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        host.QueueFree();
        GD.Print(problemi == 0
            ? "   pianta: nessuna stanza si accavalla a schermo"
            : $"   pianta: {problemi} sovrapposizioni a schermo");
        return problemi;
    }

    /// <summary>
    /// Il menu contestuale di una stanza, sulla scena vera: costruito, montato, popolato
    /// dal catalogo. Non simulate il mouse — non serve, e il tasto destro lo gioca
    /// l'autrice — si apre da codice e si guarda cosa è uscito.
    /// </summary>
    private int CheckRoomMenu(Node supervisionNode)
    {
        var sup = supervisionNode as Supervision;
        if (sup == null)
        {
            GD.Print("!! FALLITO: la scena di supervisione non è Supervision");
            return 1;
        }

        // Una stanza qualsiasi: il menu non si cura di quale sia, per la scelta conta il
        // roomId che la schermata gli passa all'apertura.
        var room = GameSession.Instance?.Floors.FirstOrDefault()?.Rooms.FirstOrDefault();
        if (room == null)
        {
            GD.Print("!! FALLITO: nessuna stanza da cui aprire il menu");
            return 1;
        }

        sup.ShowRoomMenu(room, new Vector2(640, 360));
        var menu = supervisionNode.FindChild("RoomMenu", true, false) as RoomMenu;
        if (menu == null)
        {
            GD.Print("!! FALLITO: il menu di stanza non si è costruito");
            return 1;
        }
        if (!menu.Visible)
        {
            GD.Print("!! FALLITO: il menu di stanza non è visibile dopo l'apertura");
            return 1;
        }

        var catalog = menu.FindChild("Catalogo", true, false);
        if (catalog == null || catalog.GetChildCount() != ItemCatalog.All.Length)
        {
            GD.Print($"!! FALLITO: il catalogo nel menu ha "
                   + $"{catalog?.GetChildCount() ?? -1} voci invece di {ItemCatalog.All.Length}");
            menu.Hide();
            return 1;
        }

        GD.Print("   menu di stanza: costruito, montato e popolato");
        menu.Hide();
        return 0;
    }

    /// <summary>
    /// Il menu degli strumenti dell'alunno, sulla scena vera: costruito, montato, e la
    /// finestra d'inventario aperta premendo davvero la voce — i figli della griglia
    /// devono combaciare con ciò che l'alunno porta.
    /// </summary>
    private int CheckStudentMenu(Node supervisionNode)
    {
        var sup = supervisionNode as Supervision;
        var alunno = GameSession.Instance?.Participants.FirstOrDefault();
        if (sup == null || alunno == null)
        {
            GD.Print("!! FALLITO: supervisione o alunno mancanti per il menu studente");
            return 1;
        }

        // Il percorso popolato è quello che conta a schermo: due oggetti seminati qui,
        // due celle attese. Il vuoto lo copre la voce «Inventario vuoto» nella griglia.
        alunno.Inventory.Add(new Item { Id = "martello", Name = "Martello" });
        alunno.Inventory.Add(new Item { Id = "livella", Name = "Livella" });

        sup.ShowStudentMenu(alunno, new Vector2(640, 360));
        var menu = supervisionNode.FindChild("StudentMenu", true, false) as StudentMenu;
        if (menu == null || !menu.Visible)
        {
            GD.Print("!! FALLITO: il menu studente non si è aperto");
            return 1;
        }

        var ispeziona = menu.FindChild("Ispeziona", true, false) as Button;
        if (ispeziona == null)
        {
            GD.Print("!! FALLITO: la voce «Ispeziona inventario» non c'è");
            menu.Hide();
            return 1;
        }

        // Come «Genera oggetto»: la finestra si apre al passaggio del cursore.
        ispeziona.EmitSignal("mouse_entered");
        var finestra = menu.FindChild("Finestra", true, false);
        var griglia = menu.FindChild("Griglia", true, false);
        int celle = griglia?.GetChildCount() ?? -1;
        int attese = alunno.Inventory.Items.Count;
        if (finestra == null || finestra is not Control f || !f.Visible || celle != attese)
        {
            GD.Print($"!! FALLITO: la finestra d'inventario ha {celle} celle invece di {attese}");
            menu.Hide();
            return 1;
        }

        // La voce «Informazioni»: apre la finestra coi dati e la salute del character.
        // Qui l'alunno è sano: nome giusto e stato «OK».
        var info = menu.FindChild("Info", true, false) as Button;
        if (info == null)
        {
            GD.Print("!! FALLITO: la voce «Informazioni» non c'è");
            menu.Hide();
            return 1;
        }

        info.EmitSignal("pressed");
        var informazioni = menu.FindChild("Informazioni", true, false) as Window;
        var nomeInfo = informazioni?.FindChild("Nome", true, false) as Label;
        var statoInfo = informazioni?.FindChild("Stato", true, false) as Label;
        if (informazioni == null || !informazioni.Visible || nomeInfo == null
            || nomeInfo.Text != alunno.Character.DisplayName
            || statoInfo == null || statoInfo.Text != "OK")
        {
            GD.Print($"!! FALLITO: finestra={informazioni != null} visibile={informazioni?.Visible} "
                    + $"nome='{nomeInfo?.Text}' atteso='{alunno.Character.DisplayName}' "
                    + $"stato_null={statoInfo == null} stato='{statoInfo?.Text}'");
            informazioni?.Hide();
            menu.Hide();
            return 1;
        }

        // Il tasto ✕ del titolo chiude la finestra: un CloseRequested non gestito la
        // lascerebbe aperta per sempre.
        informazioni.EmitSignal("close_requested");
        if (informazioni.Visible)
        {
            GD.Print("!! FALLITO: il tasto di chiusura non chiude la finestra");
            informazioni.Hide();
            menu.Hide();
            return 1;
        }

        informazioni.Hide();

        var messaggio = menu.FindChild("Messaggio", true, false) as Button;
        if (messaggio == null || messaggio.Disabled != !alunno.Alive)
        {
            GD.Print("!! FALLITO: la voce «Invia messaggio privato...» manca o non rispetta la regola dei morti");
            menu.Hide();
            return 1;
        }

        // La chat: alla voce messaggio si apre una finestra che resta aperta, e ogni riga
        // inviata parte come messaggio privato a lui solo.
        messaggio.EmitSignal("pressed");
        var chat = supervisionNode.FindChild("ChatWindow", true, false) as Window;
        var input = chat?.FindChild("Input", true, false) as LineEdit;
        var invia = chat?.FindChild("Invia", true, false) as Button;
        var conversazione = chat?.FindChild("Conversazione", true, false) as RichTextLabel;
        if (chat == null || input == null || invia == null || conversazione == null || !chat.Visible)
        {
            GD.Print("!! FALLITO: la chat privata manca o non si è aperta (finestra, input, invia, conversazione)");
            chat?.Hide();
            menu.Hide();
            return 1;
        }
        if (!invia.Disabled)
        {
            GD.Print("!! FALLITO: «Manda in privato» è acceso a chat vuota");
            chat.Hide();
            menu.Hide();
            return 1;
        }

        input.Text = "Prova di chat.";
        input.EmitSignal("text_changed", input.Text);
        if (invia.Disabled)
        {
            GD.Print("!! FALLITO: «Manda in privato» resta spento con la riga scritta");
            chat.Hide();
            menu.Hide();
            return 1;
        }

        invia.EmitSignal("pressed");
        var registro = GameSession.Instance?.ThoughtLog;
        if (registro == null || registro[^1].Text != "Prova di chat."
            || registro[^1].To != alunno.Character || !registro[^1].Spoken)
        {
            GD.Print("!! FALLITO: la riga di chat non è partita come messaggio privato");
            chat.Hide();
            menu.Hide();
            return 1;
        }
        if (!conversazione.Text.Contains("Prova di chat."))
        {
            GD.Print("!! FALLITO: la riga inviata non è comparsa nella conversazione");
            chat.Hide();
            menu.Hide();
            return 1;
        }
        if (!chat.Visible)
        {
            GD.Print("!! FALLITO: la chat si è chiusa da sola dopo l'invio");
            menu.Hide();
            return 1;
        }

        chat.Hide();
        GD.Print($"   menu character: costruito, inventario con {celle} celle, chat funzionante");
        menu.Hide();
        return 0;
    }

    private static T? FindNodeOfType<T>(Node root) where T : class
    {
        if (root is T hit) return hit;
        foreach (Node c in root.GetChildren())
            if (FindNodeOfType<T>(c) is T found) return found;
        return null;
    }

    /// <summary>Verifica l'invariante di identita' su molte estrazioni da un pacchetto.</summary>
    private static int CheckRosterInvariant(CharacterPackage pkg)
    {
        var rng = new RandomNumberGenerator();
        rng.Seed = 999;
        const int runs = 300;
        for (int i = 0; i < runs; i++)
        {
            var roster = RosterBuilder.Build(pkg, RosterBuilder.DefaultRosterSize, rng);
            var names = roster.Select(r => r.DisplayName).ToList();
            var trues = roster.Select(r => r.TrueName).ToList();
            if (names.Count != names.Distinct().Count() || trues.Count != trues.Distinct().Count())
            {
                GD.Print($"!! [{pkg.Id}] invariante violata alla run {i}");
                return 1;
            }
        }
        GD.Print($"   invariante ok su {runs} estrazioni");
        return 0;
    }

    private static int CountNodes(Node n)
    {
        int c = 1;
        foreach (Node ch in n.GetChildren()) c += CountNodes(ch);
        return c;
    }
}
