namespace Fanganronpa.Core;

/// <summary>
/// Il preside. Non è un partecipante: non ha una stanza, non pensa, non decide. È la voce
/// che apre la partita e detta le regole, e per questo sta qui e non fra i personaggi.
///
/// <para>Il suo discorso d'apertura è <b>il movente di tutto</b>: finché nessuno sa che
/// uccidere è la via d'uscita, non c'è partita. Per questo entra nella memoria di ciascuno
/// come fatto di tipo <see cref="FactKind.Regola"/>, che il compattamento non può buttare
/// via — vedi <c>CharacterMemory.IsPinned</c>.</para>
/// </summary>
public static class Monokuma
{
    public const string Id = "monokuma";
    public const string DisplayName = "Monokuma";

    /// <summary>Il ritratto, usato ovunque parli.</summary>
    public const string PortraitPath = "res://Assets/Characters/monokuma.png";

    /// <summary>
    /// Il discorso con cui comincia ogni partita, parola per parola come lo vuole l'autrice.
    /// </summary>
    public const string Opening =
        "Puhuhuhu! Benvenuti, carissimi Ultimates, nella vostra nuova casa per sempre! "
        + "Niente panico, le regole sono semplicissime: qui dentro vivrete insieme, ma se "
        + "volete tornare là fuori c'è un solo modo. Dovete uccidere uno dei vostri compagni "
        + "e farla franca senza essere scoperti durante il processo di classe. Se indovinate "
        + "il colpevole, punizione esemplare per lui e tutti gli altri restano in gioco. Se "
        + "invece sbagliate, il colpevole si laurea e voi venite tutti spazzati via!\n"
        + "Facile, no? Ora fate conoscenza e regalatemi un po' di sana disperazione!";

    /// <summary>La buonanotte delle 22:00. Annuncio fisso della giornata.</summary>
    public const string Nightfall =
        "Buonasera studenti, sono le 22:00 di sera! E' ora di tornare nelle proprie camere "
        + "e dormire, Buonanotte a tutti!";

    /// <summary>Il buongiorno delle 07:00. Annuncio fisso della giornata.</summary>
    public const string Morning =
        "Buongiorno ragazzi! Sono le 7:00 di mattina! Preparatevi a vivere una "
        + "beeeeelllissima giornata!";

    /// <summary>
    /// Il fatto come se lo ricorda un personaggio. In terza persona e descrittivo, mai
    /// un'istruzione al modello: dice cosa ha sentito, non cosa deve fare.
    /// </summary>
    public static MemoryFact OpeningFact(int turn = 0, int chapter = 1) => new()
    {
        Turn = turn,
        Chapter = chapter,
        Kind = FactKind.Regola,
        Text = "Monokuma vi ha radunati e ha detto che da qui si esce in un modo solo: "
             + "uccidere un compagno e non farsi scoprire al processo di classe. Se al "
             + "processo il colpevole viene indovinato, muore lui; se sbagliano, muoiono "
             + "tutti gli altri e il colpevole esce libero.",
        Weight = 1f,
        Public = true,
    };
}
