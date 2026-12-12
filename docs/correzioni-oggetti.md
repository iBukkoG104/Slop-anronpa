# Correzioni al sistema oggetti

Cinque difetti trovati in revisione del sistema oggetti/inventario (commit `32010e4`,
`ee171ee`, `e780607`, `ccc80b7`). Applicane **una per volta** e lancia i check headless fra
una e l'altra. Non aggiungere funzionalità: solo queste correzioni e i test elencati.

I percorsi sono relativi a `fanganronpa-infinite-despair/`.

---

## 1. «riponi» cancella il contenitore (grave)

`Scripts/Core/TurnLoop.cs`, metodo `Interpret`, ramo `if (esito.Action == "riponi")`.

Oggi, se un personaggio porta **solo** il suo kit: la domanda `oggetto` ha una sola opzione
(il kit) e non viene posta, la domanda `contenitore` ha una sola opzione (lo stesso kit) e non
viene posta, e i due ripieghi della madre scelgono lo stesso oggetto come cosa e come
contenitore. `RememberAction` lo toglie dalla tasca e lo mette **dentro se stesso**: il kit e i
suoi quattro-sette contenuti escono dal mondo senza un avviso. È lo scenario più comune che
esista, perché in camera il kit è l'unico oggetto e il primo `prendi` lo mette in tasca.

In più la rimappa del contenitore passa `soloTasche: true`, quindi un contenitore che giace in
stanza non si trova mai e l'azione decade in `resta`; e non c'è nessun controllo che `dove`
sia davvero un contenitore.

Sostituisci il corpo del ramo con:

```csharp
// Ciò che si ripone sta in tasca, e il contenitore si vede: in stanza o portato.
string? cosa = Rimappa(decisioni["oggetto"]?.Sample(_rng), soloTasche: true);
if (cosa == null && inTasca.Count == 1) cosa = inTasca[0];

var contenitori = ctx.RoomItems.Concat(ctx.CarriedItems).Where(i => i.Contents != null).ToList();
string? dove = Rimappa(decisioni["contenitore"]?.Sample(_rng), soloTasche: false);
if (dove == null && contenitori.Count == 1) dove = contenitori[0].InstanceKey;

// Rimettere ciò che non si porta, o in un contenitore che non si vede: no. E riporre una
// cosa dentro se stessa la cancellerebbe dal mondo — è l'unico caso in cui i due ripieghi
// della madre scelgono la stessa istanza (chi porta solo il proprio kit).
if (cosa != null && dove != null && cosa != dove
    && inTasca.Contains(cosa)
    && contenitori.Any(c => c.InstanceKey == dove))
{
    esito.ItemId = cosa;
    esito.ContainerKey = dove;
}
else esito.Action = "resta";
```

## 2. «esamina» disinnesca il contatore dell'inazione

`Scripts/Core/TurnLoop.cs`, metodo `Apply`, la riga:

```csharp
if (mosso || o.Action is "parla" or "segui" or "prendi" or "esamina" or "riponi")
```

Togli `"esamina"`. `esamina` è disponibile quasi sempre (basta un oggetto in stanza o in
tasca) e non cambia niente nel mondo: lasciandolo lì, un personaggio può esaminare lo stesso
oggetto ogni ora per tutta la partita senza che `MaxStillTurns` lo cacci mai dalla stanza —
cioè proprio il bias verso l'inazione che `RizzoTurn.MaxStillTurns` è stato misurato e stretto
per combattere. Il commento sopra la riga già non lo cita.

## 3. Nessun tetto alle opzioni, ma il server ne accetta 26

`Scripts/Core/RizzoTurn.cs`, metodo privato `Add`.

Rizzo-Flow valida `options` con `min_length=2, max_length=26` (`MAX_SLOTS` in
`src/rizzo_flow/schema.py`): oltre 26 è un **422**, e il 422 butta via l'**intera** richiesta,
cioè quel personaggio perde il turno. È lo stesso difetto del limite inferiore che `Add` già
gestisce, preso dall'altro capo. Succede davvero: dal corridoio delle camere `destinazione`
offre una stanza per studente e il roster arriva a 32; `bersaglio_sociale` offre una persona
per presente.

Aggiungi la costante accanto a `MaxStillTurns`:

```csharp
/// <summary>Quante opzioni accetta una «choice»: è MAX_SLOTS del server
/// (rizzo_flow/schema.py), una lettera di risposta per candidato. Oltre è un 422, e il 422
/// butta via l'intera richiesta — il personaggio perde il turno. Il taglio avviene dopo il
/// mescolamento, così non sono sempre le stesse opzioni a cadere.</summary>
public const int MaxOpzioni = 26;
```

e in `Add`, dopo `if (options.Count < 2) return;`, sostituisci l'`questions.Add(...)` esistente
con:

```csharp
var q = new ChoiceQuestion
{
    Id = id,
    Instructions = instructions,
    AllowAbstain = false,
    Options = options,
}.Shuffled(rng);

questions.Add(q.Options.Count <= MaxOpzioni ? q : new ChoiceQuestion
{
    Id = id,
    Instructions = instructions,
    AllowAbstain = false,
    Options = q.Options.Take(MaxOpzioni).ToList(),
});
```

`Interpret` valida già ogni scelta contro `ctx.Reachable` / `estrattibili` / `inTasca`, e le
opzioni tagliate sono un sottoinsieme: non serve toccare niente altro.

## 4. Il budget di token non conta le opzioni

`Scripts/Core/RizzoTurn.cs`, `MemoryBudgetFor`. Oggi stima solo `q.Instructions` e ignora le
`description` delle opzioni e i `levels` dei sensori, che invece viaggiano nella richiesta:
sono quattro-cinquecento token non contati, e quando le stanze si riempiranno il margine di
`RizzoHeadroom` non basterà più — si torna al 422.

Sostituisci:

```csharp
int domandeTokens = TokenBudget.Estimate(string.Join(" ", questions.Select(q => q.Instructions)));
```

con:

```csharp
// La domanda intera, non solo il testo: le description delle opzioni e i levels dei
// sensori viaggiano nella richiesta e pesano più delle istruzioni.
int domandeTokens = questions.Sum(q => TokenBudget.Estimate(q.ToJson().ToJsonString()));
```

`ToJson()` è `internal` e `RizzoTurn` sta nello stesso assembly, quindi si vede.

## 5. I test che mancano

In `Scripts/Tests/OggettiChecks.cs`, nello stile dei metodi esistenti (`Check(...)`,
`NewSession`, `Thinker()`, `Decider(...)`), tre verifiche nuove, chiamate da `Run()`:

- **`CheckRiponiInStanza`** — un personaggio con il proprio kit in tasca, in una camera che ha
  il suo kit: due contenitori visibili, quindi la domanda viene posta davvero. Il decider
  risponde `["azione"] = "riponi"`, `["oggetto"]` = la chiave di una cosa che porta,
  `["contenitore"]` = la chiave del kit **della stanza**. Verifica che l'oggetto finisca dentro
  quel kit e che l'esito non sia `resta`. Oggi questo test fallisce: è il difetto 1.
- **`CheckRiponiSeStesso`** — un personaggio che porta **solo** il suo kit, nessun altro
  contenitore visibile, decider `["azione"] = "riponi"` e nient'altro. Verifica che il kit sia
  ancora in tasca, che `kit.Contents` non contenga il kit stesso, e che l'azione sia decaduta
  in `resta`. Oggi il kit sparisce dal mondo.
- **`CheckEsaminaNonAzzera`** — due turni di `esamina` di fila sullo stesso oggetto: verifica
  che `StillTurns` valga 2.

In `Scripts/Tests/LoopChecks.cs`, una verifica sul tetto: costruisci un `TurnContext` con 30
`Reachable` (o 30 `Present`) e controlla che nessuna `ChoiceQuestion` tornata da
`RizzoTurn.BuildQuestions` abbia più di `RizzoTurn.MaxOpzioni` opzioni.

`CheckRiponi` esistente deve continuare a passare.

---

## Come verificare

I check headless girano **senza** server Rizzo e senza chiavi API, da
`Scripts/Tests/HeadlessCheck.cs`: il totale dei fallimenti deve essere 0. Poi un commit per
correzione, col messaggio in italiano come gli altri del repo.

## Fuori portata (non toccare)

Trovati nella stessa revisione, ma sono scelte dell'autrice, non difetti:
`Assets/Map/oggetti-stanze.json` elenca 91 stanze e contiene 5 oggetti in tutto; `isContainer`
nel pacchetto json è ignorato (il loader guarda `contains`, quindi non si può dichiarare un
contenitore vuoto); la domanda `arma` si chiede ogni turno e nessuno legge la risposta; la
finestra «Inventario» non mostra il contenuto dei contenitori.
