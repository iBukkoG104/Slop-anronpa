using System.Collections.Generic;
using System.Linq;
using Godot;
using Fanganronpa.Core;
using Fanganronpa.Data;
using Fanganronpa.UI;

namespace Fanganronpa.Tests;

/// <summary>
/// Verifica la finestra dei pensieri. Qui il testo arriva da un modello, quindi le due
/// cose da garantire sono che <b>non possa rompere la resa</b> (il BBCode va messo al
/// sicuro) e che i nomi colorati siano quelli giusti: colorare «Junko» dentro «Junko
/// Enoshima» spezzerebbe un nome in due, e colorare un nome di battesimo portato da due
/// personaggi direbbe una bugia a chi guarda.
/// </summary>
public static class ThoughtChecks
{
    private static int _failures;

    private static void Check(bool ok, string what)
    {
        if (ok) return;
        GD.Print($"!! FALLITO: {what}");
        _failures++;
    }

    public static int Run()
    {
        _failures = 0;
        GD.Print("== Finestra dei pensieri");

        CheckEscape();
        CheckNames();
        CheckColors();
        CheckCronaca();

        GD.Print(_failures == 0 ? "   pensieri: tutto ok" : $"   pensieri: {_failures} problemi");
        return _failures;
    }

    private static CharacterDefinition Def(string id, string nome, Color tint) => new()
    {
        Id = id, DisplayName = nome, TrueName = nome, PackageId = "test", Tint = tint,
    };

    private static List<CharacterDefinition> Cast() => new()
    {
        Def("junko", "Junko Enoshima", new Color(0.9f, 0.4f, 0.6f)),
        Def("mukuro", "Mukuro Ikusaba", new Color(0.3f, 0.3f, 0.4f)),
        Def("celestia", "Celestia Ludemberg", new Color(0.8f, 0.2f, 0.2f)),
        Def("leon", "Leon Kuwata", new Color(0.9f, 0.5f, 0.2f)),
    };

    /// <summary>
    /// La cronaca: quante voci escono, in che ordine, e la differenza fra un pensiero e
    /// una battuta. È la differenza che conta di più per chi guarda — un pensiero lo sa
    /// solo chi l'ha pensato, una battuta l'ha sentita anche l'altro — e se a video si
    /// somigliano, l'elenco racconta una partita che non è quella che sta succedendo.
    /// </summary>
    private static void CheckCronaca()
    {
        var cast = Cast();
        var junko = cast[0];
        var leon = cast[3];

        var log = new List<SpokenThought>
        {
            new(null, "Puhuhuhu!", 1, 1),
            new(junko, "Non mi fido di Leon Kuwata.", 2, 1),
            new(junko, "Dove eri ieri sera?", 2, 1) { Spoken = true, To = leon },
        };

        var storia = ThoughtHistory.Create();
        var testo = (RichTextLabel)storia.GetChild(1).GetChild(0);

        // Il freno: a video esce una voce per volta, e la schermata dice fin dove.
        storia.Show(log, 1, cast);
        Check(testo.Text.Contains("Puhuhuhu!"), "la prima voce esce");
        Check(!testo.Text.Contains("Dove eri"), "e quelle dopo aspettano il loro turno");

        storia.Show(log, 3, cast);
        int pensiero = testo.Text.IndexOf("Non mi fido", System.StringComparison.Ordinal);
        int battuta = testo.Text.IndexOf("Dove eri", System.StringComparison.Ordinal);

        // La risposta in chat privata torna a Monokuma, che non è un personaggio: la
        // freccia la colora col colore del preside, non con quello di un alunno.
        log.Add(new SpokenThought(junko, "Puhuhuhu, caro preside!", 3, 1) { Spoken = true, Privato = true });
        storia.Show(log, 4, cast);
        string monokumaHex = ThoughtBox.Hex(Supervision.MonokumaColor);
        Check(testo.Text.Contains($"[color={monokumaHex}]Monokuma[/color]"),
            "la risposta in privato si vede rivolta a Monokuma");
        Check(testo.Text.Contains("Puhuhuhu, caro preside!"),
            "e il testo della risposta sta nella cronaca");

        Check(battuta >= 0 && pensiero > battuta, "la voce più recente sta in cima");
        Check(testo.Text.Contains("«Dove eri ieri sera?»"),
            "una battuta si vede che è detta: sta fra virgolette");
        Check(!testo.Text.Contains("«Non mi fido"), "un pensiero no");
        Check(testo.Text.Contains("→") && testo.Text.Contains("Leon Kuwata"),
            "e si vede a chi è stata detta");

        storia.Free();
    }

    private static void CheckEscape()
    {
        var cast = Cast();

        // Un modello che scrive una quadra non deve poter aprire un tag.
        string reso = ThoughtBox.Colorize("Ho visto [qualcosa] nella dispensa.", cast);
        Check(!reso.Contains("[qualcosa]"), "le quadre del testo non restano quadre");
        Check(reso.Contains("[lb]qualcosa]"), "vengono messe al sicuro, non cancellate");

        string conNome = ThoughtBox.Colorize("[color=red]Junko Enoshima[/color] mente.", cast);
        Check(conNome.StartsWith("[lb]color=red]"),
            "nemmeno un tag scritto apposta dal modello viene interpretato");

        Check(ThoughtBox.Colorize("", cast) == "", "un pensiero vuoto non produce niente");
    }

    private static void CheckNames()
    {
        var cast = Cast();

        string reso = ThoughtBox.Colorize("Junko Enoshima mi ha convinta.", cast);
        Check(reso.StartsWith("[color=#"), "un nome completo viene colorato");
        Check(reso.Contains("Junko Enoshima[/color]"),
            "e viene colorato tutto: non si spezza in «Junko» piu' «Enoshima»");

        // Nome di battesimo unico: si colora.
        string breve = ThoughtBox.Colorize("Leon non mi convince.", cast);
        Check(breve.Contains("[color=#") && breve.Contains("Leon[/color]"),
            "un nome di battesimo unico nel cast viene colorato");

        // Cognome unico: si colora col colore del suo proprietario.
        string cognome = ThoughtBox.Colorize("Enoshima mi ha convinta.", cast);
        Check(cognome.Contains("Enoshima[/color]")
            && cognome.Contains(ThoughtBox.Hex(ThoughtBox.NameColor(cast[0]))),
            "un cognome unico nel cast viene colorato col colore del suo proprietario");

        // Cognome portato da due personaggi: non si colora, anche se i battesimi differiscono.
        var famiglia = new List<CharacterDefinition>
        {
            Def("makoto", "Makoto Naegi", new Color(0.2f, 0.6f, 0.9f)),
            Def("komaru", "Komaru Naegi", new Color(0.9f, 0.6f, 0.2f)),
        };
        string fraterno = ThoughtBox.Colorize("Naegi non mi convince.", famiglia);
        Check(!fraterno.Contains("[color"),
            "un cognome portato da due personaggi non viene colorato");
        Check(ThoughtBox.Colorize("Makoto Naegi mente.", famiglia).Contains("[color=#"),
            "ma il nome completo di uno dei due resta colorato");

        // Nome di battesimo ambiguo: non si colora, perche' non si sa di chi si parla.
        var ambiguo = Cast();
        ambiguo.Add(Def("junko2", "Junko Something", new Color(0.2f, 0.9f, 0.3f)));
        string r = ThoughtBox.Colorize("Junko mi ha convinta.", ambiguo);
        Check(!r.Contains("[color"),
            "un nome di battesimo portato da due personaggi non viene colorato");

        // Non si colora un pezzo di un'altra parola.
        string dentro = ThoughtBox.Colorize("Il leoncino non c'entra niente.", cast);
        Check(!dentro.Contains("[color"), "un nome dentro un'altra parola non viene colorato");

        // Chi non e' nel cast resta testo normale.
        string estraneo = ThoughtBox.Colorize("Monokuma ha parlato.", cast);
        Check(!estraneo.Contains("[color"), "chi non e' nel cast non viene colorato");

        // Due nomi nella stessa riga, nell'ordine giusto.
        string due = ThoughtBox.Colorize("Devo eliminare Celestia Ludemberg, come io e Junko Enoshima avevamo ideato.", cast);
        Check(due.IndexOf("Celestia Ludemberg") < due.IndexOf("Junko Enoshima"),
            "due nomi nella stessa riga restano nell'ordine in cui erano");
        Check(due.Split("[color=#").Length == 3, "e vengono colorati tutti e due");
        Check(due.Contains("Devo eliminare ") && due.EndsWith(" avevamo ideato."),
            "il testo attorno ai nomi non viene toccato");
    }

    private static void CheckColors()
    {
        // Il tint arriva dal PNG del segnalino: su fondo scuro va alzato, o non si legge.
        var cupo = Def("x", "X", new Color(0.08f, 0.08f, 0.10f));
        var c = ThoughtBox.NameColor(cupo);
        Check(c.V >= 0.79f, $"un tint quasi nero viene schiarito fino a leggersi (V={c.V:0.00})");

        var slavato = Def("y", "Y", new Color(0.72f, 0.70f, 0.71f));
        var s = ThoughtBox.NameColor(slavato);
        Check(s.S >= 0.44f, $"un tint slavato viene saturato (S={s.S:0.00})");

        // Ma la tinta, che e' cio' che identifica il personaggio, non cambia.
        var rosso = Def("z", "Z", new Color(0.6f, 0.1f, 0.1f));
        Check(Mathf.Abs(ThoughtBox.NameColor(rosso).H - rosso.Tint.H) < 0.01f,
            "la tinta resta quella del segnalino: e' cio' che identifica il personaggio");
    }
}
