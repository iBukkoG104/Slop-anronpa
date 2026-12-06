using System.Collections.Generic;
using System.Linq;
using Godot;
using Fanganronpa.Core;
using Fanganronpa.Data;

namespace Fanganronpa.Tests;

/// <summary>
/// Verifica la selezione del cast: l'invariante di identità applicata <b>a mano</b> e
/// <b>a caso</b>, e il fatto che i due modi non possano divergere (passano entrambi da
/// <see cref="RosterBuilder.CanAdd"/>).
///
/// I casi precisi usano personaggi sintetici, così il test non dipende dal contenuto dei
/// pacchetti; il fuzz finale usa i pacchetti veri.
/// </summary>
public static class SelectionChecks
{
    private static int _failures;

    private static void Check(bool ok, string what)
    {
        if (ok) return;
        GD.Print($"!! FALLITO: {what}");
        _failures++;
    }

    /// <summary>Personaggio di prova. <paramref name="presentedAs"/> non vuoto = travestito.</summary>
    private static CharacterDefinition Def(string id, string trueName, string? presentedAs = null, string pkg = "test")
        => new()
        {
            Id = id,
            TrueName = trueName,
            DisplayName = presentedAs ?? trueName,
            DisplayUltimate = "Ultimate Cavia",
            PackageId = pkg,
        };

    public static int Run()
    {
        _failures = 0;
        GD.Print("== Selezione del cast");

        CheckSizes();
        CheckPlainAdd();
        CheckSamePersonBlocked();
        CheckDisguiseForcedOpen();
        CheckImpostorUnmasked();
        CheckCrossPackDuplicate();
        CheckFillRespectsManual();
        CheckFuzzRealPackages();

        GD.Print(_failures == 0 ? "   selezione: tutto ok" : $"   selezione: {_failures} problemi");
        return _failures;
    }

    private static void CheckSizes()
    {
        Check(RosterBuilder.MinRosterSize == 6, "il minimo è 6 studenti");
        Check(RosterBuilder.MaxRosterSize == 32, "il massimo è 32 studenti");
        Check(!RosterBuilder.IsValidSize(5), "5 studenti non bastano");
        Check(RosterBuilder.IsValidSize(6), "6 studenti bastano");
        Check(RosterBuilder.IsValidSize(32), "32 studenti sono ammessi");
        Check(!RosterBuilder.IsValidSize(33), "33 studenti sono troppi");
    }

    private static void CheckPlainAdd()
    {
        var a = Def("a", "Alice");
        var b = Def("b", "Bruno");
        var pool = new List<CharacterDefinition> { a, b };
        var cast = new List<CharacterDefinition>();

        var c1 = RosterBuilder.CanAdd(a, cast, pool);
        Check(c1.Status == SelectionStatus.Ok, "il primo personaggio entra senza storie");
        Check(c1.Entering == a, "entra proprio lui");
        Check(RosterBuilder.Add(cast, c1), "l'aggiunta riporta di aver modificato il cast");
        Check(cast.Count == 1, "il cast cresce di uno");

        Check(RosterBuilder.Add(cast, RosterBuilder.CanAdd(b, cast, pool)), "anche il secondo entra");
        Check(cast.Count == 2, "il cast ha due persone");

        // Riaggiungere lo stesso: bloccato, ed è lo stesso nome.
        var again = RosterBuilder.CanAdd(a, cast, pool);
        Check(!again.Accepted, "lo stesso personaggio non entra due volte");
        Check(again.Note != null && again.Note.Contains("Alice"),
            "il motivo del blocco nomina il personaggio, perché va mostrato all'utente");
        Check(!RosterBuilder.Add(cast, again), "un esito bloccato non modifica il cast");
        Check(cast.Count == 2, "il cast non è cambiato");
    }

    private static void CheckSamePersonBlocked()
    {
        // Le due versioni di Mukuro: stessa persona, nomi presentati diversi.
        var disguise = Def("mukuro-disguise", "Mukuro Ikusaba", "Junko Enoshima");
        var normal = Def("mukuro-normal", "Mukuro Ikusaba");
        var pool = new List<CharacterDefinition> { disguise, normal };

        var cast = new List<CharacterDefinition> { normal };
        var check = RosterBuilder.CanAdd(disguise, cast, pool);
        Check(!check.Accepted, "le due versioni della stessa persona non possono convivere");
        Check(check.Note != null && check.Note.Contains("stessa persona"),
            $"il motivo spiega che è la stessa persona (ottenuto: \"{check.Note}\")");

        // E nell'ordine opposto.
        var cast2 = new List<CharacterDefinition> { disguise };
        Check(!RosterBuilder.CanAdd(normal, cast2, pool).Accepted,
            "nemmeno nell'ordine opposto");
    }

    private static void CheckDisguiseForcedOpen()
    {
        // Junko è già in partita; Mukuro travestita da Junko deve entrare scoperta.
        var junko = Def("junko", "Junko Enoshima");
        var disguise = Def("mukuro-disguise", "Mukuro Ikusaba", "Junko Enoshima");
        var normal = Def("mukuro-normal", "Mukuro Ikusaba");
        var pool = new List<CharacterDefinition> { junko, disguise, normal };

        var cast = new List<CharacterDefinition> { junko };
        var check = RosterBuilder.CanAdd(disguise, cast, pool);

        Check(check.Status == SelectionStatus.Adjusted, "il travestimento cade, ma il personaggio entra");
        Check(check.Entering == normal, "entra la versione scoperta, non quella travestita");
        Check(check.Note != null && check.Note.Contains("senza travestimento"),
            "la nota dice che entra senza travestimento");

        RosterBuilder.Add(cast, check);
        Check(cast.Count == 2 && cast.Contains(normal) && !cast.Contains(disguise),
            "nel cast finisce Mukuro scoperta");
        Check(cast.Select(c => c.DisplayName).Distinct().Count() == 2,
            "nessun nome presentato duplicato");
    }

    private static void CheckImpostorUnmasked()
    {
        // Mukuro travestita è già in partita; arriva la vera Junko. L'impostora si scopre.
        var junko = Def("junko", "Junko Enoshima");
        var disguise = Def("mukuro-disguise", "Mukuro Ikusaba", "Junko Enoshima");
        var normal = Def("mukuro-normal", "Mukuro Ikusaba");
        var pool = new List<CharacterDefinition> { junko, disguise, normal };

        var cast = new List<CharacterDefinition> { disguise };
        var check = RosterBuilder.CanAdd(junko, cast, pool);

        Check(check.Status == SelectionStatus.Adjusted, "la vera Junko entra, smascherando l'altra");
        Check(check.Entering == junko, "entra Junko");
        Check(check.Unmask == disguise && check.UnmaskTo == normal,
            "l'esito dice chi viene smascherato e in cosa si trasforma, prima di applicarlo");
        Check(check.Note != null && check.Note.Contains("travestimento"),
            "la nota spiega lo smascheramento");

        RosterBuilder.Add(cast, check);
        Check(cast.Count == 2, "il cast ha due persone");
        Check(cast.Contains(junko) && cast.Contains(normal) && !cast.Contains(disguise),
            "il travestimento è stato sostituito dalla versione scoperta");
        Check(cast.Select(c => c.DisplayName).Distinct().Count() == 2, "nessun nome duplicato");
        Check(cast.Select(c => c.TrueName).Distinct().Count() == 2, "nessuna persona duplicata");
    }

    private static void CheckCrossPackDuplicate()
    {
        // Lo stesso personaggio in due pacchetti diversi: id diverso, persona identica.
        // È il caso nuovo introdotto dal cast misto.
        var fromThh = Def("byakuya", "Byakuya Togami", null, "dr-thh");
        var fromDr2 = Def("byakuya-sdr2", "Byakuya Togami", null, "dr-sdr2");
        var pool = new List<CharacterDefinition> { fromThh, fromDr2 };

        var cast = new List<CharacterDefinition> { fromThh };
        var check = RosterBuilder.CanAdd(fromDr2, cast, pool);

        Check(!check.Accepted,
            "lo stesso personaggio preso da due pacchetti diversi resta una persona sola");
        Check(check.Note != null && check.Note.Contains("Byakuya"), "il motivo nomina il personaggio");
    }

    private static void CheckFillRespectsManual()
    {
        var pool = new List<CharacterDefinition>();
        for (int i = 0; i < 40; i++) pool.Add(Def($"p{i}", $"Persona {i}"));

        var scelti = new List<CharacterDefinition> { pool[0], pool[1], pool[2] };
        var rng = new RandomNumberGenerator { Seed = 4242 };

        int added = RosterBuilder.FillRandom(scelti, pool, 15, rng);

        Check(scelti.Count == 15, $"il riempimento arriva al bersaglio (ottenuto {scelti.Count})");
        Check(added == 12, $"ha aggiunto solo i mancanti (ottenuto {added})");
        Check(scelti[0] == pool[0] && scelti[1] == pool[1] && scelti[2] == pool[2],
            "chi era già scelto a mano resta, e resta in testa");
        Check(scelti.Select(c => c.TrueName).Distinct().Count() == 15, "nessun duplicato");

        // Un bersaglio già raggiunto non aggiunge nulla.
        Check(RosterBuilder.FillRandom(scelti, pool, 15, rng) == 0,
            "col bersaglio già raggiunto non aggiunge nessuno");

        // Un pool troppo piccolo non inventa personaggi.
        var piccolo = pool.Take(8).ToList();
        var cast2 = new List<CharacterDefinition>();
        RosterBuilder.FillRandom(cast2, piccolo, 32, rng);
        Check(cast2.Count == 8, $"con 8 disponibili non si va oltre 8 (ottenuto {cast2.Count})");
    }

    private static void CheckFuzzRealPackages()
    {
        var packages = PackageLoader.ScanPackages();
        var pool = packages.SelectMany(p => p.Characters).ToList();

        if (pool.Count < RosterBuilder.MinRosterSize)
        {
            GD.Print("   fuzz saltato: troppi pochi personaggi nei pacchetti");
            return;
        }

        var rng = new RandomNumberGenerator { Seed = 777 };
        int maxTarget = Mathf.Min(RosterBuilder.MaxRosterSize, pool.Count);
        int runs = 0;

        // Ogni taglia ammessa, molte estrazioni: l'invariante non deve mai rompersi, e il
        // cast misto deve poter attingere a tutti i pacchetti insieme.
        for (int target = RosterBuilder.MinRosterSize; target <= maxTarget; target++)
        {
            for (int i = 0; i < 40; i++)
            {
                var cast = new List<CharacterDefinition>();
                RosterBuilder.FillRandom(cast, pool, target, rng);
                runs++;

                if (cast.Count != target)
                {
                    GD.Print($"!! FALLITO: bersaglio {target}, ottenuti {cast.Count}");
                    _failures++;
                    return;
                }

                var names = cast.Select(c => c.DisplayName).ToList();
                var trues = cast.Select(c => c.TrueName).ToList();

                if (names.Count != names.Distinct().Count())
                {
                    GD.Print($"!! FALLITO: nome presentato duplicato con bersaglio {target}: "
                           + string.Join(", ", names));
                    _failures++;
                    return;
                }
                if (trues.Count != trues.Distinct().Count())
                {
                    GD.Print($"!! FALLITO: stessa persona due volte con bersaglio {target}: "
                           + string.Join(", ", trues));
                    _failures++;
                    return;
                }
            }
        }

        // Un cast grande deve davvero mescolare i pacchetti, altrimenti il "cast misto"
        // non esiste nei fatti.
        if (packages.Count(p => p.Characters.Count > 0) > 1)
        {
            var big = new List<CharacterDefinition>();
            RosterBuilder.FillRandom(big, pool, maxTarget, rng);
            int sorgenti = big.Select(c => c.PackageId).Distinct().Count();
            Check(sorgenti > 1,
                $"un cast da {maxTarget} deve pescare da più pacchetti (ottenuto {sorgenti})");
        }

        GD.Print($"   invariante ok su {runs} cast da {RosterBuilder.MinRosterSize} a {maxTarget} "
               + $"studenti, pescando da {pool.Count} personaggi di {packages.Count} pacchetti");
    }
}
