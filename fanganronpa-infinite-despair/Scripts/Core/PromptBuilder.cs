using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Fanganronpa.Core.Llm;
using Fanganronpa.Data;

namespace Fanganronpa.Core;

/// <summary>
/// Una stanza raggiungibile: l'id serve alla madre e a Rizzo per costruire l'opzione, il
/// nome è l'unica cosa che vede il modello cloud.
/// </summary>
/// <param name="FloorId">Piano di destinazione: una scala porta a un altro piano.</param>
public sealed record RoomRef(string FloorId, string RoomId, string Name)
{
    /// <summary>
    /// Id dell'opzione per Rizzo. Comprende il piano, perché due stanze omonime esistono.
    ///
    /// <para>Passa per <see cref="SafeOptionId"/>: il server valida gli id delle opzioni
    /// contro <c>^[a-zA-Z0-9][a-zA-Z0-9_-]{0,63}$</c> e rifiuta la richiesta con un 422 se
    /// non combacia. Una barra fra piano e stanza bastava a far fallire ogni turno.</para>
    /// </summary>
    public string Id => SafeOptionId($"{FloorId}-{RoomId}");

    /// <summary>
    /// Riduce una stringa a un id che Rizzo-Flow accetta: lettere, cifre, trattino e
    /// trattino basso, al massimo 64 caratteri, e il primo deve essere alfanumerico.
    /// </summary>
    public static string SafeOptionId(string raw)
    {
        var sb = new System.Text.StringBuilder(raw.Length);

        foreach (char c in raw)
            sb.Append(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-');

        string s = sb.ToString();
        while (s.Length > 0 && !char.IsAsciiLetterOrDigit(s[0])) s = s[1..];
        if (s.Length > 64) s = s[^64..];
        while (s.Length > 0 && !char.IsAsciiLetterOrDigit(s[0])) s = s[1..];

        return s.Length > 0 ? s : "x";
    }
}

/// <summary>
/// Cosa un personaggio vede, sa e può fare in questo turno.
///
/// <para>Lo compone il <b>programma madre</b> dal game state. Il
/// <see cref="PromptBuilder"/> non interroga né la mappa né la sessione: riceve questo e
/// basta. È una scelta di sicurezza, non di stile — ciò che finisce nel prompt è
/// esattamente ciò che la madre ha deciso di far vedere a <i>questo</i> personaggio, e
/// l'asimmetria di informazione su cui si regge il mistero non può rompersi per
/// distrazione.</para>
/// </summary>
/// <remarks>
/// È un <c>record</c> per una ragione sola: dopo che il modello cloud ha pensato, il loop
/// deve rifare il contesto con l'<b>ultimo pensiero aggiornato</b> prima di interrogare
/// Rizzo — <c>ctx with { LastThought = … }</c>. Il pensiero nuovo è esattamente la leva che
/// muove i sensori: passarne uno vecchio significherebbe misurare il turno sbagliato.
/// </remarks>
public sealed record TurnContext
{
    /// <summary>Chi sta pensando. L'unico personaggio di cui il prompt sa tutto.</summary>
    public required CharacterDefinition Self { get; init; }

    public required Phase Phase { get; init; }
    public int Chapter { get; init; } = 1;
    public int Turn { get; init; } = 1;

    /// <summary>
    /// L'ora del giorno (0–23). Un turno è un'ora: senza dirlo, il modello legge «turno»
    /// come «giorno» e i personaggi si svegliano ogni volta.
    /// </summary>
    public int ClockHour { get; init; } = GameSession.StartHour;

    public string FloorName { get; init; } = "";
    public string RoomName { get; init; } = "";

    /// <summary>Cosa si vede entrando, dalla planimetria.</summary>
    public string RoomDescription { get; init; } = "";

    /// <summary>
    /// Cosa offre la stanza. Entra nel prompt tradotto in parole: il modello cloud deve
    /// sapere che in cucina ci sono coltelli, ma la precondizione dura dell'omicidio la
    /// verifica la madre sul game state, non il modello.
    /// </summary>
    public Affordance Affordances { get; init; } = Affordance.None;

    /// <summary>Gli oggetti che giacciono in vista nella stanza: ciò che «prendi» può raccogliere.</summary>
    public IReadOnlyList<Item> RoomItems { get; init; } = Array.Empty<Item>();

    /// <summary>Cosa porta già addosso il personaggio: entra nella cascata «oggetto» accanto
    /// a ciò che giace, perché esaminare ciò che si porta è altrettanto utile.</summary>
    public IReadOnlyList<Item> CarriedItems { get; init; } = Array.Empty<Item>();

    /// <summary>Le armi davvero presenti — in stanza, in tasca, o dentro un contenitore che
    /// sta lì. La precondizione dura dell'omicidio la verifica la madre su queste, non sul modello.</summary>
    public IReadOnlyList<Item> VisibleWeapons { get; init; } = Array.Empty<Item>();

    /// <summary>Tutto ciò che la stanza offre a «prendi»/«esamina»: ciò che giace di primo
    /// piano e ciò che sta dentro i contenitori, con la provenanza per l'etichetta dell'opzione.</summary>
    public IReadOnlyList<(Item Oggetto, string Dove)> Estrattibili { get; init; } = Array.Empty<(Item, string)>();

    /// <summary>Gli altri presenti nella stanza, vivi. Mai sé stesso.</summary>
    public IReadOnlyList<CharacterDefinition> Present { get; init; } = Array.Empty<CharacterDefinition>();

    /// <summary>
    /// Le stanze raggiungibili in un passo. Nel prompt cloud ne finisce <b>solo il nome</b>:
    /// serve a non far desiderare una stanza che non esiste o non si apre, mentre l'id è
    /// roba da codice e in un prompt sarebbe rumore.
    /// </summary>
    public IReadOnlyList<RoomRef> Reachable { get; init; } = Array.Empty<RoomRef>();

    /// <summary>
    /// Lo stato della stanza secondo la madre, una riga per voce: «il corpo di Sayaka è
    /// qui, coperto da un lenzuolo», «la porta della biblioteca è stata forzata».
    ///
    /// <para>È la cucitura verso le prove (punto 7): quando <c>Evidence</c> esisterà,
    /// riempirà queste righe senza che il prompt cambi forma.</para>
    /// </summary>
    public IReadOnlyList<string> RoomNotes { get; init; } = Array.Empty<string>();

    /// <summary>Cosa ha annunciato Monokuma, o cosa sanno tutti in questo turno.</summary>
    public IReadOnlyList<string> Announcements { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Il pensiero del turno precedente. Va riproposto perché è la leva che domina i
    /// sensori di Rizzo-Flow: un personaggio che riparte ogni turno da zero non ha un
    /// movente che duri, e senza movente che duri non c'è partita (vedi <c>docs/01</c>).
    /// </summary>
    public string LastThought { get; init; } = "";

    /// <summary>Turni che restano prima del Class Trial. Significativo in investigazione.</summary>
    public int TurnsToTrial { get; init; }

    /// <summary>
    /// Vero quando la memoria va compattata e la prosa la scrive il modello. In quel caso
    /// il JSON richiesto ha un campo in piu'.
    /// </summary>
    public bool NeedsSynopsis { get; init; }

    /// <summary>Il primo e l'ultimo turno che la sinossi deve coprire.</summary>
    public int FoldFromTurn { get; init; }
    public int FoldThroughTurn { get; init; }
}

/// <summary>
/// Costruisce il prompt verso il modello cloud: <b>un personaggio per richiesta</b>.
///
/// <para>Il modello cloud ha un compito solo, e non è decidere: <i>interpretare</i>. Produce
/// un monologo interiore e un desiderio. Che quel desiderio si realizzi lo stabiliscono
/// Rizzo-Flow (quanto è fatta la situazione) e la madre (la policy). Da qui tre regole che
/// il prompt ripete in modo esplicito: non inventare fatti, non decidere esiti, non parlare
/// per gli altri.</para>
///
/// <para><b>Il pensiero deve contenere un'intenzione concreta.</b> Non è una preferenza
/// stilistica, è una misura: con un pensiero vago l'azione <c>resta</c> vince con p = 0.799,
/// con un pensiero che esprime un'intenzione precisa (<i>«devo capire se quel taccuino parla
/// di me»</i>) <c>perquisisci</c> vince con p = 0.83 e <c>resta</c> esce dai primi tre. Un
/// prompt che lascia il modello nel vago produce un cast immobile.</para>
///
/// <para>Lo stesso vale per il movente: il sensore <c>forza_motivo</c> crolla da 0.735 a
/// 0.116 solo cambiando il pensiero, a parità di backstory. Se il prompt non chiede al
/// personaggio di dire <i>cosa lo spinge adesso</i>, nessuno ucciderà mai.</para>
/// </summary>
public static class PromptBuilder
{
    /// <summary>Token da concedere in uscita in piu', quando si chiede anche la sinossi.</summary>
    public const int SynopsisExtraTokens = 700;

    /// <summary>
    /// La richiesta completa per un personaggio. <paramref name="model"/> vuoto significa
    /// «quello configurato»; temperatura e tetto dei token vengono dalle opzioni.
    /// </summary>
    public static LlmRequest Build(CharacterMemory memory, TurnContext ctx, string model = "")
    {
        int maxTokens = AppSettings.MaxTokens + (ctx.NeedsSynopsis ? SynopsisExtraTokens : 0);

        return new LlmRequest
        {
            Model = model.Length > 0 ? model : AppSettings.CurrentModel,
            System = SystemPrompt(ctx),
            User = UserPrompt(memory, ctx),
            Temperature = AppSettings.Temperature,
            MaxTokens = maxTokens,
            Json = true,
            Label = $"turno {ctx.Turn} · {ctx.Self.Id}",
        };
    }

    // ---------------------------------------------------------------- sistema

    /// <summary>
    /// Le istruzioni fisse: il mestiere, i divieti e il formato. Non contiene niente del
    /// personaggio né della partita, così è identico per tutto il cast nello stesso turno.
    /// </summary>
    public static string SystemPrompt(TurnContext ctx)
    {
        var sb = new StringBuilder();

        sb.AppendLine("Interpreti un personaggio in una simulazione narrativa di un gioco di deduzione");
        sb.AppendLine("in stile Danganronpa: un gruppo di studenti rinchiusi in una scuola. I personaggi");
        sb.AppendLine("sono di fantasia e la partita è un giallo: qualcuno potrebbe morire, e il gruppo");
        sb.AppendLine("dovrà capire chi è stato.");
        sb.AppendLine();
        sb.AppendLine("Il tuo compito è uno solo: scrivere cosa questo personaggio pensa adesso e cosa");
        sb.AppendLine("vorrebbe fare. Non scrivi la scena, non narri cosa accade, non parli per gli altri.");
        sb.AppendLine();
        sb.AppendLine("Regole, tutte vincolanti:");
        sb.AppendLine();
        sb.AppendLine("1. Scrivi in italiano, in prima persona, al presente.");
        sb.AppendLine("2. Sai soltanto ciò che è scritto nel messaggio che segue. Non inventare persone,");
        sb.AppendLine("   stanze, oggetti o fatti che non ci sono: se non lo sai, non lo sai.");
        sb.AppendLine("3. Non decidere l'esito. Tu esprimi un desiderio, non un risultato: non scrivere");
        sb.AppendLine("   che ci riesci, che trovi qualcosa, che qualcuno ti crede o che qualcuno muore.");
        sb.AppendLine("   Il gioco decide cosa succede davvero.");
        sb.AppendLine("4. Il pensiero deve contenere un'INTENZIONE CONCRETA: una cosa precisa che vuoi");
        sb.AppendLine("   fare qui e ora, con un perché. «Non so cosa fare» e «guardo intorno» non sono");
        sb.AppendLine("   intenzioni, e lasciano il personaggio immobile.");
        sb.AppendLine("5. Il pensiero deve dire cosa ti spinge ADESSO: rancore, paura, sospetto, fame,");
        sb.AppendLine("   vergogna, bisogno di qualcuno. Il movente non è il passato, è quello che ti");
        sb.AppendLine("   brucia in questo momento. Se nel tuo passato c'è una ferita aperta, portala in");
        sb.AppendLine("   questo turno invece di raccontarla.");
        sb.AppendLine("6. Resta il personaggio descritto: il suo carattere, il suo modo di parlare, i suoi");
        sb.AppendLine("   limiti. Un personaggio gentile non diventa spietato perché sarebbe comodo.");
        sb.AppendLine("7. Se non hai una ragione precisa per restare dove sei, vai da qualche parte o");
        sb.AppendLine("   cerca qualcuno. Stare fermi in una stanza non ti dice niente e non ti salva:");
        sb.AppendLine("   quello che devi sapere è altrove, e ce l'ha qualcun altro.");

        if (ctx.Present.Count > 0)
        {
            sb.AppendLine("8. Nel campo \"battuta\" scrivi una o due frasi che diresti a VOCE ALTA a chi è");
            sb.AppendLine("   qui con te, adesso. La sentono: non ci metti dentro quello che vuoi tenere");
            sb.AppendLine("   per te, e non ci metti dentro cose che l'altro non può sapere. Scrivi solo");
            sb.AppendLine("   le parole, senza virgolette e senza dire chi parla.");
        }

        sb.AppendLine();
        sb.AppendLine("Il pensiero sta fra le 2 e le 6 frasi. L'intenzione è una riga sola.");
        sb.AppendLine();
        sb.AppendLine(VocabularyBlock(ctx.Phase));
        sb.AppendLine();
        sb.AppendLine("Rispondi SOLO con un oggetto JSON, senza testo attorno e senza blocco di codice:");
        sb.AppendLine();

        // I campi si compongono invece di scriverli a mano: sono due le condizioni che li
        // cambiano (c'è qualcuno nella stanza, va compattata la memoria) e quattro varianti
        // scritte a mano si scordano di restare d'accordo fra loro.
        var campi = new List<string>
        {
            "\"pensiero\": \"il monologo interiore\"",
            "\"intenzione\": \"cosa vorresti fare, in una riga\"",
        };

        if (ctx.Present.Count > 0)
            campi.Add("\"battuta\": \"cosa dici a voce alta a chi è qui con te\"");

        if (ctx.NeedsSynopsis)
            campi.Add("\"sinossi\": \"cosa ti resta del tempo passato\"");

        sb.AppendLine("{");
        for (int i = 0; i < campi.Count; i++)
            sb.AppendLine($"  {campi[i]}{(i < campi.Count - 1 ? "," : "")}");
        sb.AppendLine("}");

        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// Il vocabolario delle azioni della fase, da <c>docs/01-azioni-e-sensori.md</c>.
    ///
    /// <para><c>uccidi</c> non compare, e non è una dimenticanza: chiederlo a un modello dà
    /// p = 0.0006 e non serve a niente. L'omicidio lo decide la policy della madre
    /// combinando i sensori. Qui il personaggio esprime un desiderio ostile a parole, e la
    /// formula fa il resto.</para>
    /// </summary>
    public static string VocabularyBlock(Phase phase)
    {
        var sb = new StringBuilder();
        sb.AppendLine("L'intenzione verrà interpretata dal gioco come una di queste azioni, quindi");
        sb.AppendLine("conviene che le somigli:");
        sb.AppendLine();

        foreach (var (id, desc) in Vocabulary(phase))
            sb.AppendLine($"  {id,-16} {desc}");

        return sb.ToString().TrimEnd();
    }

    /// <summary>Le azioni legali della fase: id e descrizione per il modello.</summary>
    public static IReadOnlyList<(string Id, string Description)> Vocabulary(Phase phase) =>
        phase switch
        {
            Phase.Exploration => new[]
            {
                ("muovi", "vai in un'altra stanza raggiungibile"),
                ("parla", "attacchi discorso con qualcuno che è qui"),
                ("perquisisci", "cerchi sistematicamente qualcosa in questa stanza"),
                ("esamina", "guardi da vicino un oggetto che hai già visto"),
                ("prendi", "ti porti via un oggetto che è qui, anche dentro un contenitore"),
                ("riponi", "metti dentro un contenitore qualcosa che porti con te"),
                ("segui", "vai dietro a qualcuno che sta uscendo"),
                ("appostati", "resti qui cercando di non farti notare, per vedere chi passa"),
                ("resta", "rimani qui senza fare niente: è il ripiego di chi non ha idee"),
            },

            Phase.Investigation => new[]
            {
                ("perquisisci", "cerchi prove in questa stanza"),
                ("esamina_corpo", "esamini il cadavere da vicino"),
                ("esamina", "esamini un oggetto o una traccia che hai già individuato"),
                ("interroga", "chiedi a qualcuno dov'era e cosa ha visto"),
                ("condividi", "riveli a qualcuno una prova che hai"),
                ("depista", "racconti il falso, o indirizzi i sospetti altrove"),
                ("muovi", "vai in un'altra stanza"),
            },

            Phase.Convergence => new[]
            {
                ("muovi", "vai verso l'atrio dell'ascensore"),
                ("parla", "dici qualcosa a chi è qui, mentre si va"),
                ("resta", "non ti muovi"),
            },

            Phase.Trial => new[]
            {
                ("accusa", "accusi qualcuno di essere l'assassino"),
                ("presenta_prova", "metti sul tavolo una prova che hai"),
                ("confuta", "contesti quello che ha detto un altro"),
                ("difenditi", "respingi un'accusa rivolta a te"),
                ("interroga", "chiedi chiarimenti a qualcuno su quello che ha detto"),
                ("concorda", "sostieni pubblicamente la tesi di un altro"),
                ("tace", "non intervieni in questo giro di parola"),
            },

            _ => Array.Empty<(string, string)>(),
        };

    // ---------------------------------------------------------------- utente

    /// <summary>
    /// Il blocco «chi sei» di un personaggio, per i prompt che non sono un turno: la
    /// chat privata lo riusa così la persona è identica ovunque. Il travestito sa di
    /// esserlo — è il suo segreto, e nasconderglielo lo renderebbe un'altra persona.
    /// </summary>
    public static string ChiSei(CharacterDefinition self)
    {
        var sb = new StringBuilder();

        if (self.IsDisguised)
        {
            sb.AppendLine($"Ti chiami {self.TrueName}, ma qui ti presenti come «{self.DisplayName}»");
            sb.AppendLine("e nessuno sa chi sei davvero. Mantenere il travestimento è una tua priorità.");
        }
        else
        {
            sb.AppendLine($"Ti chiami {self.DisplayName}.");
        }

        if (self.DisplayUltimate.Length > 0)
            sb.AppendLine($"Titolo con cui ti presenti: {self.DisplayUltimate}.");

        if (self.SecretUltimate.Length > 0)
            sb.AppendLine($"Quello che non dici a nessuno: {self.SecretUltimate}.");

        if (self.Description.Length > 0) { sb.AppendLine(); sb.AppendLine(self.Description.Trim()); }
        if (self.Backstory.Length > 0) { sb.AppendLine(); sb.AppendLine(self.Backstory.Trim()); }
        if (self.Behaviour.Length > 0) { sb.AppendLine(); sb.AppendLine(self.Behaviour.Trim()); }

        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// Il messaggio variabile: chi sei, cosa ricordi, dove sei, chi c'è. In questo ordine,
    /// perché è l'ordine in cui serve leggerlo: l'identità inquadra la memoria, la memoria
    /// inquadra la situazione.
    /// </summary>
    public static string UserPrompt(CharacterMemory memory, TurnContext ctx)
    {
        var sb = new StringBuilder();
        var self = ctx.Self;

        // --- chi sei ---
        sb.AppendLine("== CHI SEI ==");
        sb.AppendLine();
        sb.AppendLine(ChiSei(self));

        // --- cosa ricordi ---
        // In investigazione e al processo i fatti protetti vengono prima dei recenti: un
        // incontro di dieci turni fa vale piu' di un corridoio attraversato adesso.
        bool protettiPrima = ctx.Phase is Phase.Investigation or Phase.Trial;
        string ricordi = memory.Render(TokenBudget.CloudMemoryBudget, protettiPrima);

        sb.AppendLine();
        sb.AppendLine("== COSA RICORDI ==");
        sb.AppendLine();
        sb.AppendLine(ricordi.Length > 0
            ? ricordi
            : "Niente: la partita è appena cominciata e non è ancora successo nulla.");

        // --- dove sei ---
        sb.AppendLine();
        sb.AppendLine("== DOVE SEI ==");
        sb.AppendLine();
        sb.AppendLine($"Capitolo {ctx.Chapter}, turno {ctx.Turn}. Sono le {ctx.ClockHour:00}:00.");
        sb.AppendLine("Un turno è un'ora di gioco: la giornata continua, non ricomincia da capo.");
        sb.AppendLine(PhaseLine(ctx));
        sb.AppendLine();
        sb.AppendLine($"Sei in: {ctx.RoomName} ({ctx.FloorName}).");

        if (ctx.RoomDescription.Length > 0)
            sb.AppendLine(ctx.RoomDescription.Trim());

        string cose = AffordanceWords(ctx.Affordances);
        if (cose.Length > 0)
            sb.AppendLine($"Qui puoi mettere le mani su: {cose}.");

        // Gli oggetti veri, col nome d'istanza che li distingue, e per i contenitori anche
        // ciò che contiene: è il «CONTAINS» che l'autrice voleva, visibile senza spendere un
        // turno a esaminare. Un pensiero su «Martello #02» è un'intenzione concreta — la
        // leva che muove l'azione che Rizzo campiona.
        if (ctx.RoomItems.Count > 0)
            sb.AppendLine($"In questa stanza si vedono: {Inventory.Descrivi(ctx.RoomItems)}.");
        if (ctx.CarriedItems.Count > 0)
            sb.AppendLine($"Porti con te: {Inventory.Descrivi(ctx.CarriedItems)}.");

        foreach (string nota in ctx.RoomNotes)
            sb.AppendLine($"- {nota}");

        sb.AppendLine();
        sb.AppendLine(ctx.Present.Count > 0
            ? $"Con te in questa stanza: {string.Join(", ", ctx.Present.Select(p => p.DisplayName))}."
            : "Sei solo in questa stanza.");

        if (ctx.Reachable.Count > 0)
            sb.AppendLine($"Da qui puoi andare: {string.Join(", ", ctx.Reachable.Select(r => r.Name))}.");

        if (ctx.Announcements.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Lo sanno tutti:");
            foreach (string a in ctx.Announcements) sb.AppendLine($"- {a}");
        }

        if (ctx.LastThought.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine("== COSA PENSAVI UN MOMENTO FA ==");
            sb.AppendLine();
            sb.AppendLine(ctx.LastThought.Trim());
        }

        if (ctx.NeedsSynopsis)
        {
            sb.AppendLine();
            sb.AppendLine(SynopsisRequest(ctx));
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// La richiesta della sinossi, che compare solo nei turni in cui si compatta.
    ///
    /// <para>Si chiede al personaggio <b>cosa gli è rimasto</b>, non un verbale: in prima
    /// persona, parziale, di parte. Il ricordo sbagliato è il punto, non un difetto —
    /// riguarda i rapporti e le impressioni, mentre gli orari e i luoghi degli omicidi
    /// restano fatti letterali che nessuna sinossi può riscrivere.</para>
    /// </summary>
    public static string SynopsisRequest(TurnContext ctx)
    {
        var sb = new StringBuilder();
        sb.AppendLine("== COSA TI RESTA DEL TEMPO PASSATO ==");
        sb.AppendLine();
        sb.AppendLine("Nel campo \"sinossi\" riscrivi, in prima persona e in 4-8 righe, cosa ti è");
        sb.AppendLine($"rimasto dei turni fra il {ctx.FoldFromTurn} e il {ctx.FoldThroughTurn}, quelli");
        sb.AppendLine("che hai appena letto sopra. Non è un verbale: è la tua memoria. Tieni quello che ti ha");
        sb.AppendLine("segnato — di chi ti fidi, con chi hai un conto aperto, cosa non ti torna — e");
        sb.AppendLine("lascia andare i dettagli che per te non contano. Se di qualcosa ti resta solo");
        sb.AppendLine("un'impressione confusa, scrivi l'impressione confusa.");
        return sb.ToString().TrimEnd();
    }

    /// <summary>Una riga che dice in che fase si è e cosa comporta.</summary>
    private static string PhaseLine(TurnContext ctx) => ctx.Phase switch
    {
        Phase.Exploration =>
            "Vita quotidiana: si può girare liberamente per la scuola.",

        Phase.Investigation => ctx.TurnsToTrial > 0
            ? $"Indagine in corso. Prima del processo restano {ctx.TurnsToTrial} turni."
            : "Indagine in corso, e il tempo è quasi scaduto.",

        Phase.Convergence =>
            "Monokuma ha convocato tutti: bisogna raggiungere l'atrio e prendere l'ascensore.",

        Phase.Trial =>
            "Class Trial. Si discute e poi si vota: se il gruppo indovina l'assassino muore solo lui, "
            + "se sbaglia muoiono tutti gli altri.",

        _ => "",
    };

    /// <summary>
    /// Le affordance in parole. Il modello non deve vedere nomi di bandiere, e nemmeno
    /// sapere che esistono: deve sapere che in questa stanza ci sono dei coltelli.
    ///
    /// <para><c>Weapon</c> da sola è generica, e viene detta solo quando non c'è niente di
    /// piu' preciso: «qualcosa che può ferire» accanto a «coltelli affilati» suonerebbe come
    /// due oggetti diversi.</para>
    /// </summary>
    public static string AffordanceWords(Affordance a)
    {
        var parti = new List<string>();

        void Se(Affordance flag, string testo)
        {
            if (a.HasFlag(flag)) parti.Add(testo);
        }

        Se(Affordance.Blade, "coltelli o lame affilate");
        Se(Affordance.Blunt, "oggetti pesanti con cui si può colpire");
        Se(Affordance.Chemicals, "sostanze chimiche pericolose");
        Se(Affordance.Medical, "materiale medico");
        Se(Affordance.Tools, "attrezzi da lavoro");
        Se(Affordance.Fire, "fuoco vivo");
        Se(Affordance.Water, "acqua abbastanza profonda da annegarci");
        Se(Affordance.Disposal, "un modo per far sparire qualcosa");
        Se(Affordance.Concealment, "posti dove nascondere qualcosa di grosso");
        Se(Affordance.Records, "documenti e fascicoli sugli altri");

        bool armaSpecifica = a.HasFlag(Affordance.Blade) || a.HasFlag(Affordance.Blunt)
                          || a.HasFlag(Affordance.Chemicals) || a.HasFlag(Affordance.Tools);
        if (a.HasFlag(Affordance.Weapon) && !armaSpecifica)
            parti.Add("qualcosa che si può usare per far male a qualcuno");

        // Queste due non sono cose da prendere, sono proprietà della stanza: vanno dette,
        // ma non nello stesso elenco.
        var ambiente = new List<string>();
        if (a.HasFlag(Affordance.Surveillance)) ambiente.Add("da qui si vede chi passa");
        if (a.HasFlag(Affordance.Soundproof)) ambiente.Add("le pareti non lasciano passare un suono");
        if (a.HasFlag(Affordance.Lockable)) ambiente.Add("la porta si chiude dall'interno");

        if (ambiente.Count > 0)
            parti.Add(string.Join("; ", ambiente));

        return string.Join(", ", parti);
    }
}
