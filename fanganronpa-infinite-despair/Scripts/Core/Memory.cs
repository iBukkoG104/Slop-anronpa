using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Fanganronpa.Core;

/// <summary>Che genere di cosa un personaggio si ricorda.</summary>
public enum FactKind
{
    /// <summary>Ha visto qualcuno, da qualche parte, in un certo momento. La materia degli alibi.</summary>
    Incontro,
    /// <summary>Si sono parlati.</summary>
    Conversazione,
    /// <summary>Ha trovato qualcosa: un oggetto, una traccia, una stanza aperta.</summary>
    Scoperta,
    /// <summary>Qualcuno è morto.</summary>
    Morte,
    /// <summary>
    /// Le regole del gioco, dette da Monokuma. Non si dimenticano: senza di loro non
    /// esiste il movente, e un personaggio che ha scordato perché dovrebbe uccidere non
    /// ucciderà mai. Vedi <see cref="CharacterMemory.IsPinned"/>.
    /// </summary>
    Regola,
    /// <summary>Si è fatto un'idea su qualcuno, fondata o no.</summary>
    Sospetto,
    /// <summary>Si sono promessi qualcosa, o hanno stretto un patto.</summary>
    Patto,
    /// <summary>Hanno litigato.</summary>
    Attrito,
    /// <summary>
    /// Un annuncio di Monokuma, o un fatto che sanno tutti: sentito da tutti i vivi nello
    /// stesso momento. Non si dimentica — gli annunci sono pochi e sono quelli che fanno
    /// muovere la storia, e un movente scordato è un movente che non morde.
    /// </summary>
    Annuncio,
    /// <summary>Si è spostato. Di solito peso basso: serve alla ricostruzione, non al movente.</summary>
    Spostamento,
}

/// <summary>
/// Una cosa che un personaggio ricorda, in forma esatta.
///
/// <para>È il livello che <b>non si comprime</b>: turno, luogo e persone restano letterali,
/// perché è su questi che si costruiscono gli alibi. Una sinossi che dice «si sono visti in
/// biblioteca» non basta a smontare un alibi; «turno 12, biblioteca, Makoto e Kyoko» sì.</para>
/// </summary>
public sealed record MemoryFact
{
    public required int Turn { get; init; }
    public int Chapter { get; init; } = 1;
    public required FactKind Kind { get; init; }

    /// <summary>Chi altro c'entra, se c'entra qualcuno. Id del personaggio.</summary>
    public string AboutId { get; init; } = "";

    public string FloorId { get; init; } = "";
    public string RoomId { get; init; } = "";

    /// <summary>Il fatto, in una riga. Descrittivo, mai un'istruzione al modello.</summary>
    public required string Text { get; init; }

    /// <summary>
    /// Quanto conta, da 0 a 1. Decide cosa sopravvive quando il budget stringe: un cadavere
    /// trovato resta, l'essere passato per un corridoio no.
    /// </summary>
    public float Weight { get; init; } = 0.5f;

    /// <summary>Vero se lo sanno tutti: gli annunci, i cadaveri scoperti in pubblico.</summary>
    public bool Public { get; init; }

    /// <summary>
    /// Come finisce nel prompt.
    ///
    /// <para><see cref="RoomId"/> e <see cref="FloorId"/> <b>non</b> compaiono: sono id per
    /// il codice — che li usa per gli alibi e per la geometria — e un id in un prompt è
    /// rumore quando non è peggio, perché le stanze degli studenti si chiamano
    /// <c>stanza-dr-thh-makoto</c>. Il luogo sta dentro <see cref="Text"/>, scritto col suo
    /// nome da chi crea il fatto: «hai visto Kyoko in biblioteca».</para>
    /// </summary>
    public string Render() => $"[T{Turn}] {Text}";
}

/// <summary>
/// Stima dei token. Serve perché Rizzo-Flow ha <c>--ctx</c> 8192 e <b>non tronca nulla</b>:
/// oltre il limite risponde 422 e il turno si perde. Meglio sottostimare lo spazio
/// disponibile che scoprire il limite con un errore.
/// </summary>
public static class TokenBudget
{
    /// <summary>
    /// Caratteri per token, scelto prudente. La regola spannometrica è ~4; qui si usa 3.2
    /// perché l'italiano con nomi propri e punteggiatura si tokenizza peggio dell'inglese, e
    /// perché sbagliare per eccesso di prudenza costa qualche fatto in meno, mentre sbagliare
    /// nell'altro verso costa l'intera richiesta.
    /// </summary>
    public const double CharsPerToken = 3.2;

    /// <summary>Il contesto di Rizzo-Flow, da <c>docs/01</c>.</summary>
    public const int RizzoContext = 8192;

    /// <summary>
    /// Quanto lasciare libero nel contesto di Rizzo per domande, risposta e sorprese. Il
    /// resto è quanto può occupare lo stato del personaggio.
    /// </summary>
    public const int RizzoHeadroom = 2048;

    /// <summary>Lo spazio che la memoria può occupare in una richiesta a Rizzo.</summary>
    public const int RizzoMemoryBudget = RizzoContext - RizzoHeadroom;

    /// <summary>
    /// Lo spazio per la memoria nel prompt verso il modello cloud. Piu' largo di quello di
    /// Rizzo perché i contesti cloud sono enormi, ma non illimitato: oltre un certo punto il
    /// passato remoto affoga il presente e il personaggio smette di reagire a cosa gli
    /// succede adesso.
    /// </summary>
    public const int CloudMemoryBudget = 1500;

    /// <summary>
    /// Tetto duro sulla sinossi, applicato <b>quando viene immagazzinata</b>.
    ///
    /// <para>Serve perché da oggi la sinossi può arrivare dal modello, e un modello a cui si
    /// chiedono tre righe può rispondere con tre pagine. Senza un tetto allo stoccaggio la
    /// garanzia sul contesto si reggerebbe solo sul taglio in lettura, cioè su chi chiama.
    /// È quanto <c>Render</c> concede alla sinossi col budget di Rizzo, cioè il piu' largo
    /// dei due usi: col budget cloud, piu' stretto, viene accorciata ancora in lettura.</para>
    /// </summary>
    public const int SynopsisMaxTokens = RizzoMemoryBudget / 2;

    public static int Estimate(string text) =>
        text.Length == 0 ? 0 : (int)Math.Ceiling(text.Length / CharsPerToken);
}

/// <summary>
/// Un intervallo di turni che il programma madre dichiara critico: l'intorno di un
/// omicidio. Serve a sapere cosa non si puo' riscrivere.
/// </summary>
/// <param name="FromTurn">Primo turno compreso.</param>
/// <param name="ToTurn">Ultimo turno compreso.</param>
/// <param name="Reason">Perché, per i log: «omicidio di Sayaka».</param>
public sealed record CriticalWindow(int FromTurn, int ToTurn, string Reason = "");

/// <summary>
/// La memoria di un personaggio, su due livelli.
///
/// <list type="bullet">
/// <item><b>Fatti</b>: esatti, datati, non compressi. Reggono gli alibi.</item>
/// <item><b>Sinossi</b>: il passato remoto riscritto in prosa, a scorrimento. Regge il
/// movente, che deve restare vivo anche dopo venti turni.</item>
/// </list>
///
/// <para>I due livelli esistono perché nessuno dei due da solo basta: solo fatti e si sfonda
/// il contesto dopo pochi turni; solo sinossi e si perdono i dettagli su cui si incastra un
/// colpevole.</para>
/// </summary>
public sealed class CharacterMemory
{
    public string CharacterId { get; }

    private readonly List<MemoryFact> _facts = new();

    /// <summary>I fatti ricordati, dal piu' vecchio al piu' recente.</summary>
    public IReadOnlyList<MemoryFact> Facts => _facts;

    /// <summary>Il passato remoto in prosa. Vuoto finché non c'è abbastanza passato.</summary>
    public string Synopsis { get; private set; } = "";

    /// <summary>Fino a che turno arriva la sinossi. I fatti fino a qui sono già riassunti.</summary>
    public int SynopsisThroughTurn { get; private set; }

    private readonly List<CriticalWindow> _windows = new();

    /// <summary>
    /// Le finestre di turni dichiarate critiche dal programma madre: di solito l'intorno di
    /// un omicidio. I fatti che ci cadono dentro <b>non si piegano mai</b>.
    /// </summary>
    public IReadOnlyList<CriticalWindow> CriticalWindows => _windows;

    public CharacterMemory(string characterId) => CharacterId = characterId;

    /// <summary>
    /// Dichiara critica una finestra di turni: da qui in poi i fatti che ci cadono dentro
    /// restano letterali, qualunque compattamento passi.
    ///
    /// <para>È la meta' esatta della memoria ibrida. Il resto del passato lo puo' riscrivere
    /// il modello, con tutti i ricordi storti che ne vengono; questi no, perché sono la
    /// materia su cui si decide un processo. Un alibi del turno 12 letto al turno 30 deve
    /// esistere ancora come «turno 12, biblioteca, Makoto e Kyoko»: se a quel punto vive solo
    /// dentro una sinossi in prosa, il processo si gioca su un ricordo che nessuno puo'
    /// ispezionare.</para>
    /// </summary>
    public void Protect(int fromTurn, int toTurn, string reason = "")
    {
        if (toTurn < fromTurn) (fromTurn, toTurn) = (toTurn, fromTurn);

        // Due finestre identiche non si sommano: l'omicidio scoperto due volte è lo stesso.
        if (_windows.Any(w => w.FromTurn == fromTurn && w.ToTurn == toTurn)) return;

        _windows.Add(new CriticalWindow(fromTurn, toTurn, reason));
    }

    /// <summary>
    /// Vero se questo fatto non puo' essere piegato: una morte, oppure un fatto dentro una
    /// finestra critica.
    /// </summary>
    public bool IsPinned(MemoryFact fact) =>
        fact.Kind is FactKind.Morte or FactKind.Regola or FactKind.Annuncio
        || _windows.Any(w => fact.Turn >= w.FromTurn && fact.Turn <= w.ToTurn);

    /// <summary>Aggiunge un fatto. I duplicati esatti nello stesso turno vengono ignorati.</summary>
    public void Remember(MemoryFact fact)
    {
        bool giaNoto = _facts.Any(f =>
            f.Turn == fact.Turn && f.Kind == fact.Kind
            && f.AboutId == fact.AboutId && f.Text == fact.Text);

        if (!giaNoto) _facts.Add(fact);
    }

    /// <summary>I fatti dal turno indicato in poi.</summary>
    public IEnumerable<MemoryFact> Since(int turn) => _facts.Where(f => f.Turn >= turn);

    /// <summary>Tutto ciò che ricorda a proposito di qualcuno. È la base del sospetto.</summary>
    public IEnumerable<MemoryFact> About(string characterId) =>
        _facts.Where(f => f.AboutId == characterId);

    /// <summary>L'ultima volta che ha visto qualcuno, o <c>null</c> se non l'ha mai visto.</summary>
    public MemoryFact? LastSaw(string characterId) =>
        _facts.LastOrDefault(f => f.AboutId == characterId && f.Kind == FactKind.Incontro);

    // ---------------------------------------------------------------- resa

    /// <summary>
    /// La memoria come testo da infilare in un prompt, entro un tetto di token.
    ///
    /// <para>L'ordine di precedenza non è negoziabile: <b>prima la sinossi</b>, perché è il
    /// passato di venti turni compresso e perderla significa perdere tutto; poi i fatti, dal
    /// piu' recente al piu' vecchio, perché il presente pesa piu' del passato; a parità di
    /// turno vince il peso. Ciò che non entra viene lasciato fuori, non troncato a metà.</para>
    /// </summary>
    public string Render(int tokenBudget, bool pinnedFirst = false)
    {
        if (tokenBudget <= 0) return "";

        var sb = new StringBuilder();
        int rimasto = tokenBudget;

        if (Synopsis.Length > 0)
        {
            // Alla sinossi si concede al massimo metà del budget: oltre, soffocherebbe i
            // fatti recenti, che sono quelli che fanno agire adesso.
            string s = Fit(Synopsis, Math.Max(1, tokenBudget / 2));
            if (s.Length > 0)
            {
                sb.Append("Quello che ricordi dei giorni scorsi:\n").Append(s).Append("\n\n");
                rimasto -= TokenBudget.Estimate(sb.ToString());
            }
        }

        if (rimasto <= 0) return sb.ToString().TrimEnd();

        var scelti = new List<MemoryFact>();
        int usato = 0;
        const string intestazione = "Fatti recenti:\n";
        int costoIntestazione = TokenBudget.Estimate(intestazione);

        // Di norma vince il presente. Con pinnedFirst vincono prima i fatti protetti: serve
        // in investigazione e al processo, dove un incontro di dieci turni fa conta piu' di
        // un corridoio attraversato adesso.
        var ordinati = pinnedFirst
            ? _facts.OrderByDescending(IsPinned)
                    .ThenByDescending(f => f.Turn)
                    .ThenByDescending(f => f.Weight)
            : _facts.OrderByDescending(f => f.Turn)
                    .ThenByDescending(f => f.Weight);

        foreach (var f in ordinati)
        {
            string riga = f.Render() + "\n";
            int costo = TokenBudget.Estimate(riga);

            if (usato + costo + costoIntestazione > rimasto) continue;

            scelti.Add(f);
            usato += costo;
        }

        if (scelti.Count > 0)
        {
            sb.Append(intestazione);
            // Si rimettono in ordine cronologico: una cronologia al contrario confonde.
            foreach (var f in scelti.OrderBy(f => f.Turn))
                sb.Append(f.Render()).Append('\n');
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>Quanti token occuperebbe la memoria resa senza tetto.</summary>
    public int EstimateFull() => TokenBudget.Estimate(Render(int.MaxValue / 2));

    // ---------------------------------------------------------------- compattamento

    /// <summary>
    /// I fatti abbastanza vecchi da poter essere riassunti, lasciando intatti gli ultimi
    /// <paramref name="keepRecentTurns"/> turni. Chi chiama li dà da riassumere al modello e
    /// poi passa il risultato ad <see cref="ApplySynopsis"/>.
    /// </summary>
    public IReadOnlyList<MemoryFact> Foldable(int currentTurn, int keepRecentTurns = 5) =>
        _facts.Where(f => f.Turn < currentTurn - keepRecentTurns && !IsPinned(f)).ToList();

    /// <summary>
    /// Vero se conviene compattare: la memoria resa supera la soglia, oppure ci sono troppi
    /// fatti vecchi in giro.
    /// </summary>
    /// <para>La prima condizione è che ci sia davvero qualcosa da piegare. Senza di essa una
    /// memoria fatta quasi tutta di fatti protetti resterebbe sopra soglia per sempre, e chi
    /// chiama chiederebbe al modello una sinossi a ogni turno per poi non piegare nulla.</para>
    public bool NeedsFold(int currentTurn, int tokenBudget, int keepRecentTurns = 5)
    {
        var piegabili = Foldable(currentTurn, keepRecentTurns);
        return piegabili.Count > 0
               && (EstimateFull() > tokenBudget || piegabili.Count > 40);
    }

    /// <summary>
    /// Sostituisce i fatti riassunti con la nuova sinossi. I fatti piegati spariscono, tranne
    /// quelli protetti da <see cref="IsPinned"/>: le morti e tutto ciò che cade in una
    /// finestra critica.
    ///
    /// <para>Il testo viene <b>sempre</b> riportato entro
    /// <see cref="TokenBudget.SynopsisMaxTokens"/>, perché può arrivare dal modello e un
    /// modello non rispetta un tetto che gli si chiede a parole. Così la garanzia sul
    /// contesto non dipende da chi scrive la prosa.</para>
    /// </summary>
    /// <returns>
    /// Falso se la sinossi è inutilizzabile — vuota, o cosi' breve da non poter riassumere
    /// niente. In quel caso <b>non viene applicata</b> e la memoria resta intatta: chi chiama
    /// ripiega su <see cref="FoldWithoutModel"/> invece di perdere il passato.
    /// </returns>
    public bool ApplySynopsis(string synopsis, int throughTurn)
    {
        string testo = synopsis.Trim();

        // Due righe non sono un riassunto di venti turni: è un modello che ha risposto «ok»,
        // o un campo rimasto vuoto. Perdere il passato per una risposta cosi' sarebbe il
        // danno peggiore fra quelli possibili.
        if (TokenBudget.Estimate(testo) < 8) return false;

        Synopsis = Fit(testo, TokenBudget.SynopsisMaxTokens);
        SynopsisThroughTurn = throughTurn;

        _facts.RemoveAll(f => f.Turn <= throughTurn && !IsPinned(f));
        return true;
    }

    /// <summary>
    /// Piega il passato con la prosa del modello, e <b>ripiega sulla madre se quella prosa
    /// non è utilizzabile</b>. È la via ibrida: il modello riscrive il passato soggettivo,
    /// con i ricordi storti che ne vengono, ma un turno non si perde mai per una risposta
    /// mancante.
    /// </summary>
    /// <param name="synopsis">La prosa arrivata dal modello. Può essere vuota.</param>
    /// <returns>Vero se ha vinto la prosa del modello, falso se è intervenuto il ripiego.</returns>
    public bool FoldWithModel(
        string synopsis, int currentTurn, int keepRecentTurns = 5, int tokenBudget = 0)
    {
        var vecchi = Foldable(currentTurn, keepRecentTurns);
        if (vecchi.Count == 0) return false;

        if (ApplySynopsis(synopsis, vecchi.Max(f => f.Turn))) return true;

        FoldWithoutModel(currentTurn, keepRecentTurns, tokenBudget);
        return false;
    }

    /// <summary>
    /// Compattamento di ripiego, senza modello. Non sa riassumere in prosa, ma sa
    /// <b>comprimere</b>, e lo fa in tre mosse:
    ///
    /// <list type="number">
    /// <item>gli spostamenti spariscono: sono rumore;</item>
    /// <item>gli incontri diventano un conteggio per persona — «Kyoko ×6» al posto di sei
    /// righe — che è quanto serve per ricordare con chi si passava il tempo;</item>
    /// <item>il resto entra per peso decrescente finché c'è spazio, e ciò che avanza viene
    /// dichiarato dimenticato invece di sparire in silenzio.</item>
    /// </list>
    ///
    /// <para>Dimenticare è il comportamento giusto, non una rinuncia: un personaggio che
    /// dopo venti turni ricorda ogni corridoio attraversato non è credibile, e soprattutto
    /// non entra nel contesto.</para>
    /// </summary>
    public void FoldWithoutModel(int currentTurn, int keepRecentTurns = 5, int tokenBudget = 0)
    {
        var vecchi = Foldable(currentTurn, keepRecentTurns);
        if (vecchi.Count == 0) return;

        if (tokenBudget <= 0) tokenBudget = TokenBudget.RizzoMemoryBudget / 2;

        int daTurno = vecchi.Min(f => f.Turn);
        int aTurno = vecchi.Max(f => f.Turn);

        var sb = new StringBuilder();
        if (Synopsis.Length > 0) sb.Append(Synopsis.TrimEnd()).Append('\n');
        sb.Append($"Turni {daTurno}–{aTurno}:\n");

        // 1. Gli spostamenti non lasciano traccia.
        var utili = vecchi.Where(f => f.Kind != FactKind.Spostamento).ToList();

        // 2. Gli incontri con una persona identificabile diventano un conteggio.
        var incontri = utili
            .Where(f => f.Kind == FactKind.Incontro && f.AboutId.Length > 0)
            .GroupBy(f => f.AboutId)
            .OrderByDescending(g => g.Count())
            .ToList();

        if (incontri.Count > 0)
            sb.Append("- hai incrociato: ")
              .Append(string.Join(", ", incontri.Select(g => $"{g.Key} ×{g.Count()}")))
              .Append('\n');

        // 3. Il resto, per peso, finché entra.
        var resto = utili
            .Where(f => !(f.Kind == FactKind.Incontro && f.AboutId.Length > 0))
            .OrderByDescending(f => f.Weight)
            .ThenByDescending(f => f.Turn)
            .ToList();

        int usato = TokenBudget.Estimate(sb.ToString());
        int tenuti = 0;

        foreach (var f in resto)
        {
            string riga = $"- {f.Render()}\n";
            int costo = TokenBudget.Estimate(riga);
            // Si lascia un margine per la riga finale sui fatti dimenticati.
            if (usato + costo > tokenBudget - 24) break;

            sb.Append(riga);
            usato += costo;
            tenuti++;
        }

        int dimenticati = resto.Count - tenuti;
        if (dimenticati > 0)
            sb.Append($"- (altri {dimenticati} dettagli minori ormai sfumati)\n");

        // Se di quei turni non è rimasto nulla di dicibile — erano tutti spostamenti — va
        // detto comunque. Una sinossi troppo breve verrebbe rifiutata come inutilizzabile e
        // il ripiego non piegherebbe niente, lasciando la memoria sopra soglia per sempre.
        if (incontri.Count == 0 && tenuti == 0 && dimenticati == 0)
            sb.Append("- sei andato avanti e indietro, senza che accadesse niente di notevole\n");

        ApplySynopsis(sb.ToString(), aTurno);
    }

    /// <summary>
    /// Taglia un testo perché entri nel tetto, preferendo chiudere a fine frase. Tagliare a
    /// metà parola dà al modello un troncone che sembra un errore di trascrizione.
    /// </summary>
    private static string Fit(string text, int tokenBudget)
    {
        if (TokenBudget.Estimate(text) <= tokenBudget) return text;

        int maxChars = (int)(tokenBudget * TokenBudget.CharsPerToken);
        if (maxChars <= 0) return "";
        if (maxChars >= text.Length) return text;

        string tagliato = text[..maxChars];
        int fineFrase = tagliato.LastIndexOfAny(new[] { '.', '!', '?', '\n' });

        return fineFrase > maxChars / 2 ? tagliato[..(fineFrase + 1)] : tagliato.TrimEnd() + "…";
    }
}

/// <summary>
/// Le memorie di tutti. Esiste soprattutto per una ragione: <b>distribuire un fatto solo a
/// chi l'ha visto</b>.
///
/// <para>È ciò che tiene in piedi il mistero. Anche adesso che una sola IA muove l'intero
/// cast, ogni personaggio deve ragionare su ciò che <i>lui</i> sa: se tutti sapessero tutto,
/// l'assassino sarebbe noto al turno successivo e non ci sarebbe nessun processo.</para>
/// </summary>
public sealed class MemoryBook
{
    private readonly Dictionary<string, CharacterMemory> _memories = new();
    private readonly List<CriticalWindow> _windows = new();

    public CharacterMemory For(string characterId)
    {
        if (!_memories.TryGetValue(characterId, out var m))
        {
            _memories[characterId] = m = new CharacterMemory(characterId);

            // Le finestre critiche valgono anche per chi entra dopo che sono state
            // dichiarate: la memoria si crea pigramente al primo fatto, e un personaggio
            // che al momento dell'omicidio non ricordava ancora niente non deve per questo
            // ritrovarsi col passato riscrivibile.
            foreach (var w in _windows) m.Protect(w.FromTurn, w.ToTurn, w.Reason);
        }
        return m;
    }

    public IEnumerable<CharacterMemory> All => _memories.Values;

    /// <summary>Un fatto che ricorda una persona sola.</summary>
    public void Private(string characterId, MemoryFact fact) => For(characterId).Remember(fact);

    /// <summary>
    /// Un fatto visto da piu' persone: lo ricordano tutti i testimoni, e nessun altro.
    /// </summary>
    public void Witnessed(IEnumerable<string> witnessIds, MemoryFact fact)
    {
        foreach (string id in witnessIds) For(id).Remember(fact);
    }

    /// <summary>
    /// Un annuncio: lo sanno tutti, assenti compresi. Monokuma parla agli altoparlanti, e
    /// la scoperta di un cadavere viene annunciata a tutta la scuola.
    /// </summary>
    public void Announce(IEnumerable<string> everyoneIds, MemoryFact fact)
    {
        var pubblico = fact with { Public = true };
        foreach (string id in everyoneIds) For(id).Remember(pubblico);
    }

    /// <summary>
    /// Dichiara critica una finestra di turni <b>per tutti</b>: è la chiamata che il
    /// programma madre fa quando viene scoperto un cadavere. Da quel momento ciò che
    /// ciascuno ricorda di quei turni non viene piu' riscritto da nessuno.
    /// </summary>
    public void ProtectWindow(int fromTurn, int toTurn, string reason = "")
    {
        if (toTurn < fromTurn) (fromTurn, toTurn) = (toTurn, fromTurn);
        if (!_windows.Any(w => w.FromTurn == fromTurn && w.ToTurn == toTurn))
            _windows.Add(new CriticalWindow(fromTurn, toTurn, reason));

        foreach (var m in _memories.Values) m.Protect(fromTurn, toTurn, reason);
    }

    /// <summary>
    /// Registra un incontro fra chi si trova nella stessa stanza: ciascuno ricorda di aver
    /// visto gli altri. È la materia prima degli alibi, e si ricava dalla mappa.
    /// </summary>
    public void RecordEncounter(
        IReadOnlyList<(string Id, string Name)> presenti,
        int turn, int chapter, string floorId, string roomId, string roomName)
    {
        if (presenti.Count < 2) return;

        foreach (var (id, _) in presenti)
            foreach (var (altroId, altroNome) in presenti)
            {
                if (id == altroId) continue;

                For(id).Remember(new MemoryFact
                {
                    Turn = turn,
                    Chapter = chapter,
                    Kind = FactKind.Incontro,
                    AboutId = altroId,
                    FloorId = floorId,
                    RoomId = roomId,
                    Text = $"hai visto {altroNome} in {roomName}",
                    Weight = 0.35f,
                });
            }
    }
}
