using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using Fanganronpa.Data;

namespace Fanganronpa.UI;

/// <summary>
/// La finestra dei pensieri: chi ha pensato, il suo segnalino, e cosa ha pensato.
///
/// <para>È l'unico punto in cui si vede la simulazione <b>ragionare</b> invece che
/// muoversi. I nomi dei personaggi dentro il testo vengono colorati col colore di
/// ciascuno — lo stesso del segnalino sulla pianta — così si capisce di chi si sta
/// parlando senza leggere tutta la riga.</para>
///
/// <para>Layout e stile stanno in <c>Scenes/Components/ThoughtBox.tscn</c> e nel tema.</para>
/// </summary>
public partial class ThoughtBox : PanelContainer
{
    /// <summary>Lato del ritratto. È una misura, non uno stile: resta qui.</summary>
    public const int PortraitSize = 96;

    private static readonly PackedScene Scene =
        GD.Load<PackedScene>("res://Scenes/Components/ThoughtBox.tscn");

    private VBoxContainer _portraitSlot = null!;
    private RichTextLabel _text = null!;

    public override void _Ready()
    {
        _portraitSlot = GetNode<VBoxContainer>("Row/PortraitSlot");
        _text = GetNode<RichTextLabel>("Row/Text");
    }

    public static ThoughtBox Create()
    {
        var b = Scene.Instantiate<ThoughtBox>();
        b._Ready();
        return b;
    }

    /// <summary>
    /// Mostra il pensiero di un personaggio. <paramref name="cast"/> serve solo a sapere
    /// quali nomi colorare e di che colore: chi non è nel cast resta testo normale.
    /// </summary>
    public void ShowThought(
        CharacterDefinition who, string thought, IReadOnlyList<CharacterDefinition> cast)
    {
        Fill(who, thought, cast);
        Visible = true;
    }

    /// <summary>
    /// Mostra una voce che non è di un partecipante: oggi solo Monokuma, che parla ma non
    /// gioca — non ha una stanza, non pensa, non decide, quindi non ha un
    /// <c>CharacterDefinition</c> e il ritratto si carica per conto suo.
    /// </summary>
    public void ShowAnnouncement(
        string speaker, string text, string portraitPath, Color color,
        IReadOnlyList<CharacterDefinition> cast)
    {
        ClearPortrait();

        var tex = LoadPortrait(portraitPath);
        if (tex != null)
            _portraitSlot.AddChild(new TextureRect
            {
                Texture = tex,
                CustomMinimumSize = new Vector2(PortraitSize, PortraitSize),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            });

        _text.Text = $"[b][color={Hex(color)}]{Escape(speaker)}:[/color][/b]  "
                   + Colorize(text, cast);
        Visible = true;
    }

    /// <summary>
    /// Il riquadro quando non c'è ancora niente da mostrare. Resta visibile invece di
    /// sparire, perché un pannello che appare e scompare fa ballare la pianta sopra.
    /// </summary>
    public void ShowPlaceholder(string message)
    {
        ClearPortrait();

        _text.Text = $"[color=#6c6c80]{Escape(message)}[/color]";
        Visible = true;
    }

    private void Fill(CharacterDefinition who, string thought, IReadOnlyList<CharacterDefinition> cast)
    {
        ClearPortrait();
        _portraitSlot.AddChild(Marker.Create(who, PortraitSize));

        string nome = Escape(who.DisplayName);
        string corpo = Colorize(thought, cast);

        _text.Text = $"[b][color={Hex(NameColor(who))}]{nome}:[/color][/b]  {corpo}";
    }

    /// <summary>
    /// Carica un ritratto che non viene da un pacchetto.
    ///
    /// <para>Prima come risorsa: è l'unico modo che continua a funzionare in un gioco
    /// esportato, dove <c>res://</c> è un archivio e non una cartella. Un PNG appena
    /// copiato nel progetto però non è ancora importato — l'importatore gira all'avvio
    /// dell'editor o del gioco — e allora si legge il file così com'è: meglio un avviso
    /// che un riquadro senza faccia.</para>
    /// </summary>
    private static Texture2D? LoadPortrait(string path)
    {
        if (ResourceLoader.Exists(path))
            return ResourceLoader.Load<Texture2D>(path);

        var img = Image.LoadFromFile(path);
        return img != null ? ImageTexture.CreateFromImage(img) : null;
    }

    /// <summary>
    /// Svuota il posto del ritratto. <c>RemoveChild</c> <b>e</b> <c>QueueFree</c>: il
    /// secondo da solo libera a fine frame, e fino ad allora il contenitore avrebbe il
    /// vecchio e il nuovo ritratto insieme.
    /// </summary>
    private void ClearPortrait()
    {
        foreach (Node c in _portraitSlot.GetChildren())
        {
            _portraitSlot.RemoveChild(c);
            c.QueueFree();
        }
    }

    // ---------------------------------------------------------------- colore

    /// <summary>
    /// Il colore con cui si scrive il nome di un personaggio.
    ///
    /// <para>Non è il tint così com'è: quello viene campionato dal PNG del segnalino, e su
    /// un fondo scuro un tint scuro o slavato diventa illeggibile. Si tiene la <b>tinta</b>
    /// — che è ciò che identifica il personaggio — e si alzano saturazione e luminosità
    /// fino alla soglia in cui si legge.</para>
    /// </summary>
    public static Color NameColor(CharacterDefinition def)
    {
        var t = def.Tint;
        float h = t.H, s = t.S, v = t.V;
        return Color.FromHsv(h, Mathf.Max(s, 0.45f), Mathf.Max(v, 0.80f));
    }

    public static string Hex(Color c) => "#" + c.ToHtml(false);

    /// <summary>
    /// Colora i nomi del cast dentro il testo.
    ///
    /// <para>Si cercano i nomi completi e, quando nome di battesimo o cognome sono
    /// <b>unici</b> nel cast, anche quelli: i personaggi si chiamano per nome, e due Junko
    /// in partita renderebbero la colorazione una bugia. Le sovrapposizioni vengono scartate tenendo
    /// la corrispondenza più lunga, altrimenti «Junko» dentro «Junko Enoshima» spezzerebbe
    /// il nome in due.</para>
    /// </summary>
    public static string Colorize(string text, IReadOnlyList<CharacterDefinition> cast)
    {
        if (text.Length == 0) return "";

        var bersagli = new List<(string Nome, Color Colore)>();

        foreach (var d in cast)
        {
            if (d.DisplayName.Length > 0) bersagli.Add((d.DisplayName, NameColor(d)));

            // Il nome di battesimo solo se non lo porta nessun altro.
            string breve = d.ShortName;
            if (breve.Length > 2 && breve != d.DisplayName
                && cast.Count(x => x.ShortName == breve) == 1)
                bersagli.Add((breve, NameColor(d)));

            // Il cognome come il nome di battesimo: solo se è l'unico nel cast.
            string cognome = d.Surname;
            if (cognome.Length > 2 && cast.Count(x => x.Surname == cognome) == 1)
                bersagli.Add((cognome, NameColor(d)));
        }

        // Prima i nomi lunghi: così «Junko Enoshima» vince su «Junko».
        bersagli = bersagli.OrderByDescending(b => b.Nome.Length).ToList();

        var presi = new bool[text.Length];
        var trovati = new List<(int Start, int Len, Color Colore)>();

        foreach (var (nome, colore) in bersagli)
        {
            int i = 0;
            while (i <= text.Length - nome.Length)
            {
                int k = text.IndexOf(nome, i, StringComparison.OrdinalIgnoreCase);
                if (k < 0) break;

                bool libero = true;
                for (int j = k; j < k + nome.Length; j++)
                    if (presi[j]) { libero = false; break; }

                if (libero && Isolato(text, k, nome.Length))
                {
                    for (int j = k; j < k + nome.Length; j++) presi[j] = true;
                    trovati.Add((k, nome.Length, colore));
                }
                i = k + nome.Length;
            }
        }

        if (trovati.Count == 0) return Escape(text);

        var sb = new StringBuilder();
        int pos = 0;

        foreach (var (start, len, colore) in trovati.OrderBy(t => t.Start))
        {
            sb.Append(Escape(text[pos..start]));
            sb.Append($"[color={Hex(colore)}]{Escape(text.Substring(start, len))}[/color]");
            pos = start + len;
        }

        sb.Append(Escape(text[pos..]));
        return sb.ToString();
    }

    /// <summary>Vero se la corrispondenza è una parola intera e non un pezzo di un'altra.</summary>
    private static bool Isolato(string text, int start, int len)
    {
        bool primaOk = start == 0 || !char.IsLetterOrDigit(text[start - 1]);
        int dopo = start + len;
        bool dopoOk = dopo >= text.Length || !char.IsLetterOrDigit(text[dopo]);
        return primaOk && dopoOk;
    }

    /// <summary>
    /// Mette al sicuro il testo dal BBCode. Il pensiero lo scrive un modello: una quadra
    /// aperta nel punto sbagliato farebbe sparire mezza riga, o peggio, farebbe interpretare
    /// come tag qualcosa che il modello ha solo scritto.
    /// </summary>
    public static string Escape(string text) => text.Replace("[", "[lb]");
}
