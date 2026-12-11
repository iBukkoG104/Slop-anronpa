using System.Collections.Generic;
using Godot;

namespace Fanganronpa.Core;

/// <summary>
/// Le undici parti del corpo, ognuna con i propri punti vita. Il numero che regge è
/// l'anatomia a colpo d'occhio: il collo è la parte più fragile, il torace la più
/// robusta, e il resto scala fra questi due.
/// </summary>
public enum ParteCorpo
{
    Testa,
    Collo,
    Torace,
    Addome,
    Bacino,
    BraccioSinistro,
    BraccioDestro,
    ManoSinistra,
    ManoDestra,
    GambaSinistra,
    GambaDestra,
}

/// <summary>I gruppi del sistema AB0, senza il fattore Rh. La sigla è in <see cref="Salute.SiglaDi"/>.</summary>
public enum GruppoSanguigno
{
    A,
    B,
    Ab,
    Zero,
}

/// <summary>Lo stato generale di una persona, come lo legge chi guarda la finestra salute.</summary>
public enum StatoSalute
{
    Ok,
    FeriteMinori,
    FeriteGravi,
    FeriteMortali,
}

/// <summary>
/// La salute fisica di una persona: undici parti del corpo con i propri punti vita e
/// il sangue, che ha regole sue.
///
/// <para><b>Punti vita per parte</b> — la scala è pensata per le armi che arriveranno:
/// colpire la testa o il collo manda a zero in poche botte, il torace regge di più di
/// tutto il resto. Il resto dell'anatomia scala in mezzo:</para>
///
/// <list type="table">
/// <item><term>Testa</term><description>20</description></item>
/// <item><term>Collo</term><description>15</description></item>
/// <item><term>Torace</term><description>60</description></item>
/// <item><term>Addome</term><description>45</description></item>
/// <item><term>Bacino</term><description>50</description></item>
/// <item><term>Braccio Sinistro / Destro</term><description>35</description></item>
/// <item><term>Mano Sinistra / Destra</term><description>15</description></item>
/// <item><term>Gamba Sinistra / Destra</term><description>45</description></item>
/// </list>
///
/// <para><b>Sangue</b> — una persona adulta ne possiede 5,5 litri; chi non ha più di
/// 14 anni ne possiede 3. Perde sangue e non lo recupera: al 30% di volume perso
/// <see cref="Svenuto"/> diventa vero, al 45% <see cref="Morto"/>. Le due soglie sono
/// derivate dal volume corrente, non flag scritti: uno stato che non può restare stantio.</para>
///
/// <para>Il gruppo sanguigno è pescato a caso all'inizio della simulazione (chi crea la
/// salute passa il generatore): servirà per le trasfusioni, quando gli oggetti lo
/// permetteranno.</para>
///
/// <para>Chi danneggia una parte e chi toglie sangue sono due primitive separate:
/// <see cref="Ferisci"/> e <see cref="PerdiSangue"/>. Come si collegano lo decide chi
/// colpisce — un colpo nella gamba perde meno sangue di una nell'addome — e arrivano
/// con gli oggetti. Quando la perdita raggiunge la morte, chi tiene il partecipante
/// deve porre <c>Participant.Alive</c> a falso: la salute registra, non comanda.</para>
/// </summary>
public sealed class Salute
{
    /// <summary>Il sangue di un adulto, in litri.</summary>
    public const double SangueAdulto = 5.5;

    /// <summary>Il sangue di chi non ha più di 14 anni, in litri.</summary>
    public const double SangueBambino = 3.0;

    /// <summary>ETA massima per contare come bambino: 14 anni o meno.</summary>
    public const int EtaBambino = 14;

    /// <summary>Percentuale di volume perso oltre la quale si sviene.</summary>
    public const double PerditaSvenimento = 0.30;

    /// <summary>Percentuale di volume perso oltre la quale si muore.</summary>
    public const double PerditaMorte = 0.45;

    /// <summary>
    /// Le soglie si leggono con una tolleranza: 1,35/3,0 in virgola mobile vale
    /// 0,44999999999999996, e un morto che scampa per un errore di arrotondamento è un
    /// morto che torna a giocare.
    /// </summary>
    private const double Tolleranza = 1e-9;

    /// <summary>La frazione di corpo distrutto oltre la quale le ferite contano come gravi (25%).</summary>
    public const double SogliaFeriteGravi = 0.25;

    /// <summary>La frazione di corpo distrutto oltre la quale le ferite contano come mortali (60%).</summary>
    public const double SogliaFeriteMortali = 0.60;

    /// <summary>I punti vita di partenza, per parte. È il contratto: i test li discono.</summary>
    private static readonly IReadOnlyDictionary<ParteCorpo, int> VitaBase =
        new Dictionary<ParteCorpo, int>
        {
            [ParteCorpo.Testa] = 20,
            [ParteCorpo.Collo] = 15,
            [ParteCorpo.Torace] = 60,
            [ParteCorpo.Addome] = 45,
            [ParteCorpo.Bacino] = 50,
            [ParteCorpo.BraccioSinistro] = 35,
            [ParteCorpo.BraccioDestro] = 35,
            [ParteCorpo.ManoSinistra] = 15,
            [ParteCorpo.ManoDestra] = 15,
            [ParteCorpo.GambaSinistra] = 45,
            [ParteCorpo.GambaDestra] = 45,
        };

    /// <summary>Il gruppo sanguigno, pescato all'inizio della simulazione.</summary>
    public GruppoSanguigno Gruppo { get; }

    /// <summary>Quanto sangue c'era all'inizio, in litri: 5,5 da adulti, 3 da bambini.</summary>
    public double SangueTotale { get; }

    /// <summary>Quanto sangue resta adesso, in litri. Non torna su da solo.</summary>
    public double Sangue { get; private set; }

    private readonly Dictionary<ParteCorpo, int> _vita = new();

    private Salute(int eta, GruppoSanguigno gruppo)
    {
        Gruppo = gruppo;
        SangueTotale = eta <= EtaBambino ? SangueBambino : SangueAdulto;
        Sangue = SangueTotale;

        foreach (var (parte, vita) in VitaBase)
            _vita[parte] = vita;
    }

    /// <summary>
    /// Una salute nuova per una persona di <paramref name="eta"/> anni, col gruppo
    /// sanguigno pescato dal generatore. La stessa seme produce la stessa persona.
    /// </summary>
    public static Salute Nuova(int eta, RandomNumberGenerator rng)
    {
        var gruppo = (GruppoSanguigno)rng.RandiRange(0, 3);
        return new Salute(eta, gruppo);
    }

    /// <summary>I punti vita rimasti a una parte.</summary>
    public int Vita(ParteCorpo parte) => _vita[parte];

    /// <summary>I punti vita di partenza di una parte.</summary>
    public int VitaMassima(ParteCorpo parte) => VitaBase[parte];

    /// <summary>
    /// Tolge punti vita a una parte, fermi a zero. Danni nulli o negativi non fanno
    /// niente: una ferita non cura.
    /// </summary>
    public void Ferisci(ParteCorpo parte, int danni)
    {
        if (danni <= 0) return;
        _vita[parte] = System.Math.Max(0, _vita[parte] - danni);
    }

    /// <summary>
    /// Perde sangue, fermi a svuotarsi: restituisce i litri davvero persi. Un volume
    /// negativo non fa niente — il sangue non torna da solo.
    /// </summary>
    public double PerdiSangue(double litri)
    {
        if (litri <= 0) return 0;

        double persi = System.Math.Min(litri, Sangue);
        Sangue -= persi;
        return persi;
    }

    /// <summary>La frazione di sangue persa dall'inizio, da 0 a 1.</summary>
    public double PerditaPercentuale => (SangueTotale - Sangue) / SangueTotale;

    /// <summary>Vero al 30% di volume perso: la persona è svenuta.</summary>
    public bool Svenuto => PerditaPercentuale >= PerditaSvenimento - Tolleranza;

    /// <summary>Vero al 45% di volume perso: la persona è morta.</summary>
    public bool Morto => PerditaPercentuale >= PerditaMorte - Tolleranza;

    /// <summary>
    /// Quanto il corpo resta in piedi, da 0 (tutto distrutto) a 1 (intatto): la somma
    /// dei punti vita di tutte le parti sul loro massimo.
    /// </summary>
    public double Condizione
    {
        get
        {
            double vita = 0, massima = 0;
            foreach (var (parte, baseVita) in VitaBase)
            {
                vita += _vita[parte];
                massima += baseVita;
            }
            return massima == 0 ? 1 : vita / massima;
        }
    }

    /// <summary>
    /// Lo stato generale: il corpo conta, ma il sangue conta più di tutto. Un corpo
    /// intatto svenuto per emorragia non è «OK», e al 45% di sangue perso non c'è più
    /// niente da leggere: ferite mortali.
    /// </summary>
    public StatoSalute Stato
    {
        get
        {
            if (Morto) return StatoSalute.FeriteMortali;

            var perso = 1.0 - Condizione;
            var stato = perso <= 0 ? StatoSalute.Ok
                : perso < SogliaFeriteGravi ? StatoSalute.FeriteMinori
                : perso < SogliaFeriteMortali ? StatoSalute.FeriteGravi
                : StatoSalute.FeriteMortali;

            if (Svenuto && stato < StatoSalute.FeriteGravi) stato = StatoSalute.FeriteGravi;
            return stato;
        }
    }

    /// <summary>La scritta dello stato, come la legge la finestra salute.</summary>
    public static string Etichetta(StatoSalute stato) => stato switch
    {
        StatoSalute.Ok => "OK",
        StatoSalute.FeriteMinori => "ferite minori",
        StatoSalute.FeriteGravi => "ferite gravi",
        _ => "ferite mortali",
    };

    /// <summary>La sigla del gruppo, come la scrive il sistema AB0 italiano: «0+», «AB-»…</summary>
    public string Sigla => SiglaDi(Gruppo);

    /// <summary>La sigla di un gruppo, come la scrive il sistema AB0: «A», «B», «AB», «0».</summary>
    public static string SiglaDi(GruppoSanguigno gruppo) => gruppo switch
    {
        GruppoSanguigno.A => "A",
        GruppoSanguigno.B => "B",
        GruppoSanguigno.Ab => "AB",
        _ => "0",
    };
}
