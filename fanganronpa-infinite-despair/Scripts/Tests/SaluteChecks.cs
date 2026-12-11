using System.Collections.Generic;
using Fanganronpa.Core;
using Godot;

namespace Fanganronpa.Tests;

/// <summary>
/// Verifica la salute fisica. Le tre cose che non devono mai storto: le undici parti
/// del corpo nascono con i punti vita del contratto (la tavola è ciò che le armi
/// colpiranno), il sangue dipende dall'età, e le due soglie — svenire al 30%, morire
/// al 45% — sono esatte: una goccia di perdita di più o di meno è la differenza fra una
/// persona svenuta e un cadavere.
/// </summary>
public static class SaluteChecks
{
    private static int _failures;

    private static void Check(bool ok, string what)
    {
        if (ok) return;
        GD.Print($"!! FALLITO: {what}");
        _failures++;
    }

    private static Salute Adulta() => Salute.Nuova(16, new RandomNumberGenerator { Seed = 42 });

    public static int Run()
    {
        _failures = 0;
        GD.Print("== Salute");

        CheckCorpo();
        CheckSangue();
        CheckPerdita();
        CheckGruppo();
        CheckStato();

        GD.Print(_failures == 0 ? "   salute: tutto ok" : $"   salute: {_failures} problemi");
        return _failures;
    }

    private static void CheckCorpo()
    {
        var s = Adulta();

        // La tavola dei punti vita è il contratto con chi colpisce: cambiare un numero
        // qui senza saperlo deve rompere un test, non una persona.
        var attese = new Dictionary<ParteCorpo, int>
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

        Check(System.Enum.GetValues<ParteCorpo>().Length == 11, "le parti del corpo sono undici");
        foreach (var (parte, vita) in attese)
            Check(s.VitaMassima(parte) == vita && s.Vita(parte) == vita,
                $"{parte} nasce con {vita} punti vita");

        s.Ferisci(ParteCorpo.Torace, 10);
        Check(s.Vita(ParteCorpo.Torace) == 50 && s.VitaMassima(ParteCorpo.Torace) == 60,
            "ferire toglie vita senza toccare il massimo");

        s.Ferisci(ParteCorpo.Collo, 999);
        Check(s.Vita(ParteCorpo.Collo) == 0, "i punti vita si fermano a zero");
        s.Ferisci(ParteCorpo.Collo, 0);
        s.Ferisci(ParteCorpo.Collo, -5);
        Check(s.Vita(ParteCorpo.Collo) == 0, "e una ferita nulla o negativa non cura");
    }

    private static void CheckSangue()
    {
        Check(Salute.Nuova(20, new RandomNumberGenerator()).SangueTotale == Salute.SangueAdulto,
            "un adulto possiede 5,5 litri di sangue");
        Check(Salute.Nuova(15, new RandomNumberGenerator()).SangueTotale == Salute.SangueAdulto,
            "e un quindicenne pure: il limite del bambino è a 14");
        Check(Salute.Nuova(14, new RandomNumberGenerator()).SangueTotale == Salute.SangueBambino,
            "a 14 anni si possiedono 3 litri");
        Check(Salute.Nuova(10, new RandomNumberGenerator()).SangueTotale == Salute.SangueBambino,
            "e anche a 10");

        var s = Adulta();
        s.Ferisci(ParteCorpo.Testa, 20);
        Check(s.Sangue == s.SangueTotale, "ferire una parte non fa perdere sangue da solo");
    }

    private static void CheckPerdita()
    {
        // Le soglie sono esatte: al 30% si sviene, al 45% si muore. Su un adulto sono
        // 1,65 e 2,475 litri; su un bambino 0,9 e 1,35.
        var s = Adulta();
        s.PerdiSangue(1.0);
        Check(!s.Svenuto && !s.Morto, "un litro perso su un adulto non fa niente di grave");

        s.PerdiSangue(0.65);
        Check(s.Svenuto && !s.Morto, "a 1,65 litri persi (30%) si sviene, e si resta vivi");

        s.PerdiSangue(0.5);
        Check(!s.Morto, "fra il 30% e il 45% si è svenuti, non morti");

        s.PerdiSangue(0.325);
        Check(s.Morto, "a 2,475 litri persi (45%) si muore");

        Check(s.PerdiSangue(10) > 3, "il sangue di un cadavere può ancora perdersi: la morte non è una valvola");
        Check(s.Sangue == 0, "ma il volume scende fino a svuotarsi");
        Check(s.Morto, "e morto resta morto a qualunque perdita");
        Check(s.PerdiSangue(-1) == 0, "un volume negativo non fa tornare il sangue");

        var bimbo = Salute.Nuova(12, new RandomNumberGenerator());
        bimbo.PerdiSangue(0.9);
        Check(bimbo.Svenuto && !bimbo.Morto, "un bambino sviene a 0,9 litri persi");
        bimbo.PerdiSangue(0.45);
        Check(bimbo.Morto, "e muore a 1,35");
    }

    private static void CheckGruppo()
    {
        // Stessa seme, stessa persona: il gruppo si pesca una volta e non cambia.
        var a = Salute.Nuova(16, new RandomNumberGenerator { Seed = 7 });
        var b = Salute.Nuova(16, new RandomNumberGenerator { Seed = 7 });
        Check(a.Gruppo == b.Gruppo, "la stessa seme pesca lo stesso gruppo");

        // In duecento persone mancare un gruppo avrebbe probabilità di pochi miliardesimi.
        var visti = new HashSet<string>();
        for (int i = 0; i < 200; i++)
        {
            var r = new RandomNumberGenerator();
            r.Randomize();
            visti.Add(Salute.Nuova(16, r).Sigla);
        }
        Check(visti.Count == 4, "in duecento persone escono tutti e quattro i gruppi");

        Check(Salute.SiglaDi(GruppoSanguigno.Ab) == "AB", "le sigle parlano AB0 senza Rh");
        Check(Salute.SiglaDi(GruppoSanguigno.Zero) == "0", "e lo zero si scrive zero");
    }

    private static void CheckStato()
    {
        var s = Adulta();
        Check(s.Stato == StatoSalute.Ok && Salute.Etichetta(s.Stato) == "OK",
            "una persona intatta è «OK»");

        // Un graffio: meno di un quarto del corpo, ferite minori.
        s.Ferisci(ParteCorpo.Torace, 20); // 20 punti su 380: il 5%
        Check(s.Stato == StatoSalute.FeriteMinori,
            "un graffio sul torace conta come ferite minori");
        Check(Salute.Etichetta(s.Stato) == "ferite minori", "e la scritta lo dice");

        // Un quarto del corpo distrutto: gravi. 100 punti su 380 sono il 26%.
        s.Ferisci(ParteCorpo.Addome, 45);
        s.Ferisci(ParteCorpo.Bacino, 35);
        Check(s.Stato == StatoSalute.FeriteGravi,
            "un quarto del corpo distrutto è «ferite gravi»");

        // Il sangue pesa più del corpo: svenuta ma con la pelle intatta non è «OK».
        var svenuta = Adulta();
        svenuta.PerdiSangue(1.65);
        Check(svenuta.Condizione == 1 && svenuta.Stato == StatoSalute.FeriteGravi,
            "svenuta per emorragia: ferite gravi anche col corpo intatto");

        // Al 45% di sangue perso non c'è più niente da leggere.
        svenuta.PerdiSangue(0.825);
        Check(svenuta.Stato == StatoSalute.FeriteMortali, "morta di emorragia: ferite mortali");

        // Il corpo a pezzi oltre il 60%: mortali anche senza toccare il sangue.
        var macellata = Adulta();
        foreach (var parte in new[]
        {
            ParteCorpo.Torace, ParteCorpo.Addome, ParteCorpo.Bacino,
            ParteCorpo.BraccioSinistro, ParteCorpo.BraccioDestro,
            ParteCorpo.GambaSinistra, ParteCorpo.GambaDestra,
        })
            macellata.Ferisci(parte, macellata.VitaMassima(parte)); // 315 punti su 380: l'83%
        Check(macellata.Stato == StatoSalute.FeriteMortali,
            "il corpo distrutto oltre il 60% è «ferite mortali»");
    }
}
