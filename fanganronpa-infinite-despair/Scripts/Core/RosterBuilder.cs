using System.Collections.Generic;
using System.Linq;
using Godot;
using Fanganronpa.Data;

namespace Fanganronpa.Core;

/// <summary>
/// Sceglie i partecipanti di una partita da un pacchetto, rispettando i vincoli di identità.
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
/// che introducano altri travestimenti senza modificare questo codice.
/// </summary>
public static class RosterBuilder
{
    /// <summary>Quanti personaggi mettere in partita quando il pacchetto lo consente.</summary>
    public const int DefaultRosterSize = 15;

    /// <summary>
    /// Estrae un roster casuale. Restituisce meno di <paramref name="size"/> personaggi
    /// solo se il pacchetto non ne ha abbastanza di compatibili fra loro.
    /// </summary>
    public static List<CharacterDefinition> Build(
        CharacterPackage pkg, int size, RandomNumberGenerator rng, List<string>? log = null)
    {
        var pool = pkg.Characters.ToList();
        Shuffle(pool, rng);

        var roster = new List<CharacterDefinition>();

        foreach (var candidate in pool)
        {
            if (roster.Count >= size)
                break;

            var resolved = Resolve(candidate, roster, pkg, log);
            if (resolved != null)
                roster.Add(resolved);
        }

        return roster;
    }

    /// <summary>
    /// Decide se <paramref name="candidate"/> può entrare nel roster così com'è,
    /// se va sostituito con un'altra sua versione, o se va scartato.
    /// </summary>
    private static CharacterDefinition? Resolve(
        CharacterDefinition candidate,
        List<CharacterDefinition> roster,
        CharacterPackage pkg,
        List<string>? log)
    {
        // Stessa persona già presente (incluse altre sue versioni): scartato.
        if (roster.Any(r => r.TrueName == candidate.TrueName))
            return null;

        // Nessun conflitto di nome: entra così com'è.
        if (!roster.Any(r => r.DisplayName == candidate.DisplayName))
            return candidate;

        // Conflitto di nome. Se il candidato è travestito, si prova la sua versione
        // scoperta: stessa persona, nome vero, nessun duplicato.
        if (candidate.IsDisguised)
        {
            var unmasked = FindByDisplayName(pkg, candidate.TrueName);
            if (unmasked != null && !roster.Any(r => r.DisplayName == unmasked.DisplayName))
            {
                log?.Add($"{candidate.DisplayName} è già in partita: {candidate.TrueName} entra senza travestimento.");
                return unmasked;
            }
            return null;
        }

        // Il candidato non è travestito, ma qualcuno nel roster ne usurpa il nome:
        // quello travestito viene scoperto e il candidato entra.
        var impostor = roster.FirstOrDefault(r => r.DisplayName == candidate.DisplayName && r.IsDisguised);
        if (impostor != null)
        {
            var unmasked = FindByDisplayName(pkg, impostor.TrueName);
            if (unmasked != null && !roster.Any(r => r.TrueName == unmasked.TrueName && r != impostor))
            {
                roster[roster.IndexOf(impostor)] = unmasked;
                log?.Add($"{candidate.DisplayName} entra in partita: {impostor.TrueName} perde il travestimento.");
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Cerca nel pacchetto la voce che si presenta con un dato nome.</summary>
    private static CharacterDefinition? FindByDisplayName(CharacterPackage pkg, string name) =>
        pkg.Characters.FirstOrDefault(c => c.DisplayName == name);

    private static void Shuffle<T>(IList<T> list, RandomNumberGenerator rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = (int)(rng.Randi() % (uint)(i + 1));
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
