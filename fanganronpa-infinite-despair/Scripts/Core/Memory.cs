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
    /// <summary>Si è fatto un'idea su qualcuno, fondata o no.</summary>
    Sospetto,
    /// <summary>Si sono promessi qualcosa, o hanno stretto un patto.</summary>
    Patto,
    /// <summary>Hanno litigato.</summary>
    Attrito,
    /// <summary>Un annuncio di Monokuma, o un fatto che sanno tutti.</summary>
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

    /// <summary>Come finisce nel prompt.</summary>
    public string Render() =>
        RoomId.Length > 0 ? $"[T{Turn}] {Text} ({RoomId})" : $"[T{Turn}] {Text}";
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

    public static int Estimate(string text) =>
        text.Length == 0 ? 0 : (int)Math.Ceiling(text.Length / CharsPerToken);
}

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

    public CharacterMemory(string characterId) => CharacterId = characterId;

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
    public string Render(int tokenBudget)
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

        foreach (var f in _facts
                     .OrderByDescending(f => f.Turn)
                     .ThenByDescending(f => f.Weight))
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
        _facts.Where(f => f.Turn < currentTurn - keepRecentTurns).ToList();

    /// <summary>
    /// Vero se conviene compattare: la memoria resa supera la soglia, oppure ci sono troppi
    /// fatti vecchi in giro.
    /// </summary>
    public bool NeedsFold(int currentTurn, int tokenBudget, int keepRecentTurns = 5) =>
        EstimateFull() > tokenBudget || Foldable(currentTurn, keepRecentTurns).Count > 40;

    /// <summary>
    /// Sostituisce i fatti riassunti con la nuova sinossi. I fatti piegati spariscono, ma
    /// <b>le morti restano sempre</b>: un cadavere è un fatto a cui si torna per tutta la
    /// partita, e perderne il turno esatto rovinerebbe ogni processo successivo.
    /// </summary>
    public void ApplySynopsis(string synopsis, int throughTurn)
    {
        Synopsis = synopsis.Trim();
        SynopsisThroughTurn = throughTurn;

        _facts.RemoveAll(f => f.Turn <= throughTurn && f.Kind != FactKind.Morte);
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

    public CharacterMemory For(string characterId)
    {
        if (!_memories.TryGetValue(characterId, out var m))
            _memories[characterId] = m = new CharacterMemory(characterId);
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
