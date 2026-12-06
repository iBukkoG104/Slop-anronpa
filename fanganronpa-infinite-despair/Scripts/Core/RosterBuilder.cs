using System.Collections.Generic;
using System.Linq;
using Godot;
using Fanganronpa.Data;

namespace Fanganronpa.Core;

/// <summary>Come è andato il tentativo di aggiungere un personaggio a una selezione.</summary>
public enum SelectionStatus
{
    /// <summary>Entra così com'è.</summary>
    Ok,

    /// <summary>Entra, ma qualcosa cambia: un travestimento cade. Il perché è in <see cref="SelectionCheck.Note"/>.</summary>
    Adjusted,

    /// <summary>Non può entrare. Il perché è in <see cref="SelectionCheck.Note"/>, da mostrare all'utente.</summary>
    Blocked,
}

/// <summary>
/// L'esito di <see cref="RosterBuilder.CanAdd"/>, prima di toccare la selezione. Separare la
/// verifica dall'applicazione è ciò che permette alla schermata di selezione di spegnere un
/// segnalino <b>e dire perché</b>, invece di scoprirlo al momento dell'avvio.
/// </summary>
/// <param name="Status">Se e come il candidato entra.</param>
/// <param name="Note">Messaggio per l'utente. Null solo quando non c'è niente da dire.</param>
/// <param name="Entering">Chi entra davvero: può essere un'<b>altra versione</b> del candidato.</param>
/// <param name="Unmask">Chi, già selezionato, perde il travestimento perché il candidato entra.</param>
/// <param name="UnmaskTo">La versione scoperta con cui <paramref name="Unmask"/> viene sostituito.</param>
public sealed record SelectionCheck(
    SelectionStatus Status,
    string? Note,
    CharacterDefinition? Entering,
    CharacterDefinition? Unmask = null,
    CharacterDefinition? UnmaskTo = null)
{
    public bool Accepted => Status != SelectionStatus.Blocked;
}

/// <summary>
/// Sceglie i partecipanti di una partita, rispettando i vincoli di identità.
///
/// Regola fondamentale: <b>due personaggi selezionati non possono presentarsi con lo stesso
/// nome, né essere la stessa persona.</b>
///
/// Il caso concreto è Mukuro Ikusaba, che nel pacchetto dr-thh ha due voci:
/// <c>mukuro-disguise</c> (si presenta come "Junko Enoshima") e <c>mukuro-normal</c>.
/// Il vincolo generale copre da solo i tre casi richiesti:
/// <list type="bullet">
///   <item>Junko + Mukuro, in qualsiasi ordine → Mukuro forzata alla versione normale,
///         perché "Junko Enoshima" sarebbe un nome duplicato;</item>
///   <item>solo Mukuro → entrambe le versioni restano ammissibili;</item>
///   <item>le due versioni di Mukuro insieme → impossibile, stessa persona.</item>
/// </list>
/// Il controllo è sul <b>nome</b>, non sugli id, così regge anche per pacchetti futuri
/// che introducano altri travestimenti senza modificare questo codice. E vale <b>fra
/// pacchetti</b>, non dentro uno solo: due pacchetti diversi possono contenere lo stesso
/// personaggio, e sceglierlo due volte sarebbe la stessa persona due volte.
///
/// <para>Selezione a mano e riempimento casuale passano entrambi da
/// <see cref="CanAdd"/>: l'invariante sta in un posto solo, così i due modi non possono
/// divergere.</para>
/// </summary>
public static class RosterBuilder
{
    /// <summary>Quanti personaggi mettere in partita quando non è specificato altro.</summary>
    public const int DefaultRosterSize = 15;

    /// <summary>Sotto questo numero non c'è partita: troppi pochi sospettati.</summary>
    public const int MinRosterSize = 6;

    /// <summary>Oltre questo numero la pianta e il costo per turno non reggono.</summary>
    public const int MaxRosterSize = 32;

    /// <summary>Vero quando un roster di questa taglia è giocabile.</summary>
    public static bool IsValidSize(int size) => size >= MinRosterSize && size <= MaxRosterSize;

    /// <summary>
    /// Verifica se <paramref name="candidate"/> può aggiungersi a <paramref name="selected"/>,
    /// <b>senza modificare nulla</b>.
    /// </summary>
    /// <param name="pool">
    /// Tutti i personaggi disponibili, di tutti i pacchetti: serve a trovare la versione
    /// scoperta di un travestito.
    /// </param>
    public static SelectionCheck CanAdd(
        CharacterDefinition candidate,
        IReadOnlyList<CharacterDefinition> selected,
        IReadOnlyList<CharacterDefinition> pool)
    {
        // Stessa persona già presente, anche sotto un'altra veste.
        var samePerson = selected.FirstOrDefault(r => r.TrueName == candidate.TrueName);
        if (samePerson != null)
            return new SelectionCheck(
                SelectionStatus.Blocked,
                samePerson.DisplayName == candidate.DisplayName
                    ? $"{candidate.DisplayName} è già in partita."
                    : $"È {samePerson.DisplayName}: la stessa persona non può entrare due volte.",
                null);

        // Nessun conflitto di nome: entra così com'è.
        if (!selected.Any(r => r.DisplayName == candidate.DisplayName))
            return new SelectionCheck(SelectionStatus.Ok, null, candidate);

        // Conflitto di nome. Se il candidato è travestito, si prova la sua versione
        // scoperta: stessa persona, nome vero, nessun duplicato.
        if (candidate.IsDisguised)
        {
            var unmasked = FindByDisplayName(pool, candidate.TrueName);
            if (unmasked != null && !selected.Any(r => r.DisplayName == unmasked.DisplayName))
                return new SelectionCheck(
                    SelectionStatus.Adjusted,
                    $"{candidate.DisplayName} è già in partita: {candidate.TrueName} entra senza travestimento.",
                    unmasked);

            return new SelectionCheck(
                SelectionStatus.Blocked,
                $"{candidate.DisplayName} è già in partita, e non esiste una versione senza travestimento.",
                null);
        }

        // Il candidato non è travestito, ma qualcuno nella selezione ne usurpa il nome:
        // quello travestito viene scoperto e il candidato entra.
        var impostor = selected.FirstOrDefault(r => r.DisplayName == candidate.DisplayName && r.IsDisguised);
        if (impostor != null)
        {
            var unmasked = FindByDisplayName(pool, impostor.TrueName);
            if (unmasked != null && !selected.Any(r => r.TrueName == unmasked.TrueName && r != impostor))
                return new SelectionCheck(
                    SelectionStatus.Adjusted,
                    $"{candidate.DisplayName} entra in partita: {impostor.TrueName} perde il travestimento.",
                    candidate,
                    impostor,
                    unmasked);
        }

        return new SelectionCheck(
            SelectionStatus.Blocked,
            $"Un altro personaggio si presenta già come {candidate.DisplayName}.",
            null);
    }

    /// <summary>
    /// Applica un <see cref="SelectionCheck"/> accettato alla selezione. Non fa niente se
    /// l'esito era <see cref="SelectionStatus.Blocked"/>.
    /// </summary>
    /// <returns>Vero se la selezione è stata modificata.</returns>
    public static bool Add(List<CharacterDefinition> selected, SelectionCheck check, List<string>? log = null)
    {
        if (!check.Accepted || check.Entering == null)
            return false;

        if (check.Unmask != null && check.UnmaskTo != null)
        {
            int i = selected.IndexOf(check.Unmask);
            if (i >= 0) selected[i] = check.UnmaskTo;
        }

        selected.Add(check.Entering);

        if (check.Status == SelectionStatus.Adjusted && check.Note != null)
            log?.Add(check.Note);

        return true;
    }

    /// <summary>
    /// Estrae un roster casuale dal pool. Restituisce meno di <paramref name="size"/>
    /// personaggi solo se il pool non ne ha abbastanza di compatibili fra loro.
    /// </summary>
    public static List<CharacterDefinition> Build(
        IReadOnlyList<CharacterDefinition> pool, int size, RandomNumberGenerator rng, List<string>? log = null)
    {
        var shuffled = pool.ToList();
        Shuffle(shuffled, rng);

        var roster = new List<CharacterDefinition>();
        foreach (var candidate in shuffled)
        {
            if (roster.Count >= size) break;
            Add(roster, CanAdd(candidate, roster, pool), log);
        }

        return roster;
    }

    /// <summary>Estrae un roster casuale da un solo pacchetto.</summary>
    public static List<CharacterDefinition> Build(
        CharacterPackage pkg, int size, RandomNumberGenerator rng, List<string>? log = null)
        => Build(pkg.Characters, size, rng, log);

    /// <summary>
    /// Completa a caso una selezione già iniziata, fino a <paramref name="target"/>
    /// personaggi. Rispetta chi c'è già: è il "riempi a caso" della schermata di selezione.
    /// </summary>
    public static int FillRandom(
        List<CharacterDefinition> selected,
        IReadOnlyList<CharacterDefinition> pool,
        int target,
        RandomNumberGenerator rng,
        List<string>? log = null)
    {
        var shuffled = pool.ToList();
        Shuffle(shuffled, rng);

        int added = 0;
        foreach (var candidate in shuffled)
        {
            if (selected.Count >= target) break;
            if (Add(selected, CanAdd(candidate, selected, pool), log)) added++;
        }

        return added;
    }

    /// <summary>Cerca fra i disponibili la voce che si presenta con un dato nome.</summary>
    private static CharacterDefinition? FindByDisplayName(IReadOnlyList<CharacterDefinition> pool, string name) =>
        pool.FirstOrDefault(c => c.DisplayName == name);

    private static void Shuffle<T>(IList<T> list, RandomNumberGenerator rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = (int)(rng.Randi() % (uint)(i + 1));
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
