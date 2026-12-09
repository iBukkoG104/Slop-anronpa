# Handoff — Fanganronpa: Infinite Despair

Documento per riprendere il lavoro da zero di contesto. Aggiornato al 2026-12-08.

Repo: <https://github.com/iBukkoG104/Slop-anronpa> · branch `main` · lingua di lavoro: **italiano**.

---

## 1. Cos'è

Una simulazione in cui **un modello LLM muove un cast di personaggi** che giocano una partita
in stile Danganronpa. Da 6 a 32 studenti chiusi in una scuola, liberi di esplorare, parlare e
sospettarsi. L'idea iniziale era un modello diverso per personaggio; dal 2026-12-06 è una sola
IA, perché l'asimmetria che fa il gioco sta nella **memoria per personaggio**, non nel marchio
del modello. **Nessuno è designato assassino**: l'omicidio è
emergente. Dopo la scoperta di un cadavere parte l'investigazione a tempo, poi il Class
Trial, dove i sopravvissuti discutono e votano. Voto corretto → muore solo l'assassino;
voto sbagliato → muoiono tutti gli altri e l'assassino scappa.

Regole fissate dall'autrice: massimo **2 omicidi per round**; i piani si sbloccano
progressivamente; al termine dell'investigazione i personaggi devono raggiungere
**autonomamente** l'atrio del 1° piano e prendere l'ascensore per il basement.

---

## 2. L'architettura, e perché è così

Tre stadi, con ruoli distinti:

```
modello cloud (OpenRouter)      Rizzo-Flow (locale)        programma madre (Godot/C#)
──────────────────────────      ───────────────────        ──────────────────────────
interpreta il personaggio  ──▶  traduce in numeri     ──▶  applica la policy
e produce un pensiero           (sensori tipizzati)        e aggiorna il gioco
```

[Rizzo-Flow](https://github.com/Rizzo-AI-Academy/rizzo-flow) **non genera testo**: prefilla
lo stato una volta e legge i logit delle lettere di risposta. Restituisce decisioni
tipizzate (`boolean`, `choice`, `score`, `numeric`) con le probabilità. Gira in locale, per
cui quello stadio è **gratuito**.

### Le due scoperte che reggono tutto

Sono misurate, non ipotizzate. Riprodurle con `probe/ab_opportunita.py`.

**(1) Rizzo-Flow va usato come sensore, mai come decisore.** Due stati identici tranne che
per i testimoni presenti in stanza:

| Domanda | Da solo | Con 3 testimoni | |
| --- | ---: | ---: | --- |
| «decide di uccidere?» (boolean) | 0.142 | 0.148 | **piatta, inutilizzabile** |
| `uccidi` come opzione di `choice` | 0.0006 | 0.0037 | **inutilizzabile** |
| «quanto è sorvegliata la stanza?» (score) | 0.763 | 0.208 | **reagisce 3.7×** |

L'intento omicida lo calcola il programma madre combinando i sensori:
`aggressività × occasione² × pressione^1.5` → sugli stessi due stati dà **12:1**.

**(2) L'`ultimo_pensiero` del modello cloud domina tutto.** Stesso personaggio, stessa
backstory, pensiero diverso: `forza_motivo` crolla da 0.735 a 0.116, `disperazione` da
0.739 a 0.399. È il design giusto (il cloud interpreta, Rizzo quantifica) **ed è il rischio
principale del progetto**: se il prompt cloud non tiene vivo il movente a ogni turno,
nessuno ucciderà mai e non c'è partita.

Dettaglio completo, vocabolario di azioni e trappole: **[`docs/01-azioni-e-sensori.md`](docs/01-azioni-e-sensori.md)**.

---

## 3. Stato attuale

**Scheletro funzionante e verificato. La simulazione non esiste ancora.**

Gira end-to-end: `MainMenu` → `PackageSelect` → `Supervision`. I personaggi pensano, si
muovono e si parlano da soli; **nessuno muore ancora**, e il processo di classe non esiste.
Le tre fasi in alto non sono più pulsanti: le decide la partita, restano a video solo per
dire a che punto del ciclo siamo.

La partita si apre col discorso di Monokuma, che è anche il movente: entra nella memoria di
tutti e non si dimenticherà mai. Da codice, `GameSession.Announce(testo)` manda un messaggio
a tutti i vivi nello stesso modo.

| Area | Stato |
| --- | --- |
| Caricamento pacchetti personaggi | fatto, parsing tollerante con avvisi |
| Segnalini (bordo proporzionale, tint dal PNG, fallback) | fatto |
| Invariante di identità (regola Mukuro/Junko) | fatto, verificato su 500 estrazioni |
| Navigazione fra le tre schermate | fatto |
| Schermata di supervisione (edificio, pianta, roster, fasi) | fatto |
| Sistema di stile (`UI/Theme.tres`, 32 varianti) | fatto |
| Verifica automatica in CI (`HeadlessCheck`) | fatto |
| Client Rizzo-Flow (`Core/RizzoClient.cs`) | fatto, verificato offline + sonda dal vivo |
| Client OpenRouter (`Core/OpenRouterClient.cs`) | fatto, verificato offline |
| Selezione del cast a mano, 6–32, fra più pacchetti | fatto, verificato a schermo |
| Memoria per personaggio (`Core/Memory.cs`) | fatto, ibrida: vedi §7 |
| Prompt cloud (`Core/PromptBuilder.cs`) | fatto, verificato su prompt reali |
| **Tutto il resto** | **da fare** |

---

## 4. Ambiente

```bash
# il gioco  —  serve godot-mono, NON godot (quello in PATH non ha il C#)
cd fanganronpa-infinite-despair
dotnet build
godot-mono -e          # editor
godot-mono             # esegui

# verifica automatica, senza interfaccia (esce 1 su fallimento)
godot-mono --headless res://Scenes/HeadlessCheck.tscn

# banco di prova Rizzo-Flow (serve il server attivo)
cd ~/AI/rizzo-flow && uv run rizzo serve --device vulkan
python3 probe/ab_opportunita.py
```

| | |
| --- | --- |
| Godot | 4.7.2, binario `/usr/bin/godot-mono` |
| .NET | SDK 10, target `net8.0`, `Godot.NET.Sdk/4.7.2` |
| Namespace | `Fanganronpa.Data` · `.Core` · `.UI` · `.Tests` |
| Rizzo-Flow | `~/AI/rizzo-flow`, 4B Q8_0 fine-tuned, Vulkan, porta 8017 |
| GPU | AMD RX 6650 XT, 8 GB — Q8_0 entra ma è stretto (5.6 GiB + KV cache) |
| godot-mcp | `~/AI/godot-mcp`, build dal sorgente v3.1.0 (npm è fermo a 1.0.0) |

### Server MCP di Godot

Registrato in scope `local` con `GODOT_PATH=/usr/bin/godot-mono` e
`GODOT_MCP_ALLOWED_DIRS=/home/alexandra/AI/Slop-anronpa`. Due regole scoperte sul campo:

- i tool `game_*` parlano **solo** con un processo lanciato da `run_project`, non con
  un'istanza avviata a mano né con l'editor;
- un clic su un pulsante va **preceduto da `game_mouse_move`** sulla stessa posizione,
  altrimenti non viene raccolto.

`Scripts/Autoload/mcp_interaction_server.gd` è l'autoload che apre il TCP su `127.0.0.1:9090`
quando il gioco gira. Il server MCP ne deposita una copia identica nella radice del
progetto a ogni `run_project`: è gitignorata, non committarla.

---

## 5. Struttura

```
Slop-anronpa/                          (repo)
├── HANDOFF.md                         questo file
├── README.md
├── danganronpa-ai-handoff.md          handoff ORIGINALE, storico: superato da questo
├── docs/
│   ├── 01-azioni-e-sensori.md         spec Rizzo-Flow, validata empiricamente
│   ├── 02-progetto-godot.md           riferimento del codice: classi, API, trappole
│   ├── mappa-completa.md + Mappa.png  planimetria della scuola (chiusa, implementata)
│   └── segnalini/                     PNG di lavoro
├── probe/                             banco di prova Rizzo-Flow (solo stdlib Python)
└── fanganronpa-infinite-despair/      il progetto Godot
    ├── UI/Theme.tres                  TUTTE le scelte stilistiche
    ├── Scenes/                        tre schermate + Components/ (5 riusabili)
    ├── Scripts/Data|Core|UI|Tests|Autoload
    ├── Shaders/grayscale.gdshader
    └── Assets/Characters/
        ├── dr-thh/                    cast di Trigger Happy Havoc, 17 voci, 17 immagini
        ├── fr-id/                     16 OC originali, 16 voci, 0 immagini
        └── custom/                    solo .example: ignorato dallo scanner
```

**L'interfaccia vive nelle scene, non nel codice.** Layout, testi statici e stile stanno
nei `.tscn` e in `Theme.tres`. Gli script C# fanno due cose: `GetNode` e riempimento.
L'unico accoppiamento sono i **nomi dei nodi** che il codice riempie (`SchoolTower`,
`DormTower`, `Rows`, `PackageList`, `MarkerGrid`, `Errors`, `WarningsList`): rinominarli
nell'editor rompe il `GetNode` corrispondente.

---

## 6. Decisioni già prese — non rimetterle in discussione

| Decisione | Motivo |
| --- | --- |
| **Godot 4 + C#**, non Python né GDScript | C# ha `async/await` veri per le chiamate cloud in parallelo (una per personaggio, da 6 a 32), e JSON tipizzato (`double?` costringe a gestire i sensori astenuti, che in GDScript diventano zeri silenziosi) |
| **Rizzo-Flow = sensori, madre = policy** | misurato, vedi §2 |
| **Una richiesta per personaggio per turno**, non una per domanda | il prefill dello stato è condiviso fra le domande; una per domanda è un anti-pattern esplicito del repo Rizzo-Flow |
| **Un solo server Rizzo-Flow**, non 15 | è stateless e serializza comunque; "avviare un altro processo per andare più veloce" è un anti-pattern documentato |
| **Cloud in parallelo, Rizzo in serie** | `Task.WhenAll` per i personaggi, poi le decisioni una alla volta |
| **UI nelle scene, non nel codice** | perché mappa e grafica vanno rifinite nell'editor |
| **Colore del personaggio ricavato dal PNG** | `SampleBackground` campiona un anello dentro il bordo bianco; `FallbackTint` usa un hash dell'id quando manca l'immagine. Nessuna tabella colori da mantenere |

### L'invariante di identità (regola Mukuro/Junko)

> Due personaggi selezionati non possono **presentarsi con lo stesso nome**, né **essere la
> stessa persona**.

Il controllo è sul **nome presentato**, non sugli id. Copre da solo i tre casi richiesti
dall'autrice e regge per pacchetti futuri con altri travestimenti, senza toccare il codice.
`fr-id` ne ha già uno proprio: Karelia Jumbo / Oriel Naghi. Implementato in
`Core/RosterBuilder.cs`, verificato su 500 estrazioni da `HeadlessCheck`.

---

## 7. Da dove ripartire

### In attesa dell'autrice — non iniziare senza di lei

Una cosa è **ferma per scelta**, aggiornato al 2026-12-06:

- **Il redesign completo della UI.** La planimetria è chiusa, quindi adesso tocca a questo,
  ma lo imposta l'autrice. Nel frattempo **non si rifinisce la grafica di niente**: layout,
  colori e margini delle schermate esistenti sono materiale di consumo. Servono a far
  funzionare la logica, non a essere belle.

L'autrice sta inoltre preparando i **segnalini dei personaggi OC** del pacchetto `fr-id`
(16 voci, immagini in arrivo a 600×600).

Il lavoro utile nel frattempo è quello **senza interfaccia**. Memoria (punto 2) e prompt
cloud (2b) sono fatti; restano il loop dei turni (5) e la policy dell'intento (6).

### Opzioni — fatta il 2026-12-06

`Scenes/Options.tscn`: provider LLM e Rizzo-Flow, con prova di connessione per entrambi.
Le impostazioni stanno in `user://settings.cfg` tramite `Core/AppSettings.cs`. **Le chiavi
API non ci finiscono mai**: stanno nei file `user://*.key`, dove le scrive la casella della
schermata, o nelle variabili d'ambiente. La casella non rimostra mai la chiave salvata, e
una chiave salvata ha la precedenza sull'ambiente.

### La mappa — fatta il 2026-12-06

Due fonti, ed è importante non confonderle: **`docs/newmappa/`** (sette PNG: `piano1`…
`piano5`, `dorms1`, `dorms2`) dà **nomi e disposizione** delle stanze ed è autorevole;
`docs/mappa-completa.md` dà le **descrizioni**. Implementate in `Core/MapData.cs`: **98
stanze su 8 piani**, col grafo di adiacenze (punto 1) e la pianta adattiva da 6 a 32
studenti (punto 4b), che `dorms1` conferma esplicitamente («GENERAZIONE DINAMICA 6-32»).

Una prima versione era stata costruita leggendo solo l'elenco testuale: le adiacenze
reggevano, ma l'ordine delle stanze dentro ogni piano era arbitrario, perché una lista non
è una disposizione. I disegni l'hanno corretto.

Il modello di movimento segue la planimetria disegnata: ogni piano ha un **corridoio** su
cui si affacciano le stanze, le sotto-stanze si attraversano dalla stanza madre (in cucina
si entra dalla caffetteria), le scale collegano i piani pianerottolo a pianerottolo. È la
base degli alibi: due personaggi possono essersi visti solo se erano in stanze collegate.

Le affordance rilevanti per l'omicidio sono codificate: coltelli in cucina, inceneritore,
kit nelle stanze degli studenti. `Affordance.Weapon` è la precondizione dura del punto 6.

Verifica in `Scripts/Tests/MapChecks.cs`. Ha già trovato due difetti veri del modello —
le scale collegate a senso unico, e la stanza di controllo di Monokuma come vicolo cieco
dentro il Datacenter blindato. Il dettaglio è in `docs/02-progetto-godot.md`.

Sulla **finestra**: il progetto parte a schermo intero e lo `stretch` è `disabled`, quindi
allargare dà più spazio invece di ingrandire tutto (con `canvas_items` l'interfaccia veniva
scalata da 1280×720: a schermo intero era la stessa schermata, solo zoomata). F11 entra ed
esce dal fullscreen, vedi `Core/WindowSetup.cs`. Segnalini: 28px negli slab dei piani, 32px
nel roster, 44px nella pianta.

Sui **segnalini**: il bordo bianco lo disegna il codice (`UI/Marker.cs`), non serve cuocerlo
nei PNG. Fino al 2026-12-06 non lo disegnava davvero per un bug — lo stile veniva letto
prima che il nodo entrasse nell'albero, quindi usciva quasi nero su fondo nero. Ora è
corretto, e le **mipmap sono attive** (`project.godot`, `[importer_defaults]`), necessarie
perché i segnalini si vedono a 20–44px mentre le immagini sono 296px o 600px.

### Roadmap, in ordine di dipendenza

| # | Cosa | Dove |
| --- | --- | --- |
| 2 | ~~Memoria per personaggio~~ | **fatto**, `Core/Memory.cs` |
| 2b | ~~Prompt cloud~~ | **fatto**, `Core/PromptBuilder.cs` |
| 2c | ~~Cast dei modelli~~ | **superato**: una sola IA, provider a scelta |
| 3 | ~~Client OpenRouter~~ | **fatto**, `Core/OpenRouterClient.cs` |
| 4 | ~~Client Rizzo-Flow~~ | **fatto**, `Core/RizzoClient.cs` |
| 4b | ~~Roster flessibile 6–32 + selezione fra più pacchetti~~ | **fatto**, `RosterBuilder` + `PackageSelect` |
| 5 | ~~Loop dei turni~~ | **fatto**, `Core/TurnLoop.cs` + `Core/RizzoTurn.cs` |
| 6 | **Policy dell'intento** — la formula di §2 | nuovo `Core/IntentPolicy.cs` |
| 7 | **Omicidio, tracce, prove** | nuovo `Core/Evidence.cs` |
| 8 | **Investigazione** con conto alla rovescia reale | `GameSession.SetPhase` |
| 9 | **Convergenza autonoma** + scorta a chi non arriva entro il limite | `GameSession.SetPhase` |
| 10 | **Class Trial** — dibattito, prove, voto con doppio controllo invertito | nuova scena |

Il punto 1 è bloccante per 7 e 9: il sistema degli alibi ha bisogno di sapere quali stanze
confinano.

### La memoria è ibrida — deciso dall'autrice il 2026-12-08

*Chi scrive la sinossi della memoria a lungo termine?* La decisione, rimasta aperta per due
sessioni, è: **la prosa la scrive il modello, la spina dorsale la tiene la madre.**

Il motivo per cui non la scrive la madre: la sinossi è il carburante del movente, e il
movente è il rischio numero uno del progetto (§2). Un elenco di trattini — `hai incrociato:
byakuya ×7` — è fattualmente corretto e motivazionalmente morto. Una riga in prima persona
— *«Byakuya non ha smesso un attimo di trattarti come servitù»* — tiene in piedi
`forza_motivo`, che è il sensore su cui si decide se qualcuno uccide.

Il motivo per cui non la scrive solo il modello: `ApplySynopsis` **cancella** i fatti piegati,
quindi chi scrive la sinossi diventa il padrone dell'archivio degli alibi. Un alibi del turno
12 letto al turno 30 vivrebbe solo dentro la prosa, e un processo deciso su un ricordo che
nessuno può ispezionare non è un mistero deducibile.

Come sta in piedi, in `Core/Memory.cs`:

| | |
| --- | --- |
| **Finestre critiche** | `Protect(da, a)` / `MemoryBook.ProtectWindow`: i fatti dentro l'intorno di un omicidio non si piegano **mai**. Le morti erano già immuni |
| **Prosa dal modello** | campo `sinossi` nel JSON del turno, chiesto **solo** quando `NeedsFold` è vero: nessuna chiamata in più, nessun carico nei turni normali |
| **Ripiego** | `FoldWithModel` applica la prosa e, se è vuota o inservibile, chiama `FoldWithoutModel`. Un turno non si perde per una risposta mancata |
| **Tetto duro** | `ApplySynopsis` riporta sempre il testo entro `TokenBudget.SynopsisMaxTokens`: la garanzia sul contesto non dipende da chi scrive la prosa |
| **Ordine di lettura** | `Render(budget, pinnedFirst: true)` in investigazione e al processo: lì un incontro di dieci turni fa conta più di un corridoio attraversato adesso |

Dimenticare lo facevano già entrambe le vie (`FoldWithoutModel` butta gli spostamenti e
collassa gli incontri in un conteggio). Quello che aggiunge il modello è **ricordare storto**,
e lo aggiunge dove è interessante — i rapporti, le impressioni — non dove romperebbe il gioco.

---

## 8. Trappole note

**Rizzo-Flow**

- **Niente aritmetica.** Documentato nel repo: ha detto che 60 giorni *non* sono più di 30,
  con p = 0.75. Il ragionamento sugli alibi è tutto confronto di orari: il madre precalcola
  i fatti e Rizzo valuta solo quanto sono sospetti.
- **Bias di posizione**: opzioni sempre mescolate; per il voto, stessa domanda due volte con
  ordine invertito, accettata solo se concorda.
- **Bias verso l'inazione**, ma battibile con un pensiero che esprime un'intenzione concreta.
- **`--ctx` 8192 token** per stato+domanda e **nulla viene troncato**: oltre il limite è 422.
- **Il 422 non parla solo di contesto.** Il server valida anche la forma della richiesta, e
  ogni 422 butta via l'*intera* richiesta: un solo campo storto e quel personaggio perde il
  turno. Due regole scoperte solo facendolo girare davvero, perché nessun client finto
  valida niente:
  - l'id di un'opzione deve rispettare `^[a-zA-Z0-9][a-zA-Z0-9_-]{0,63}$` — niente barre,
    quindi `piano/stanza` non va (vedi `RoomRef.SafeOptionId`);
  - una `choice` vuole **almeno due opzioni**. Succede di continuo: dalla propria camera si
    esce solo nel corridoio, e in una stanza in due c'è un solo interlocutore. La domanda
    non si pone e la scelta obbligata la applica la madre.
  Leggere sempre il **corpo** della risposta: dice la causa vera.
- **Probabilità non calibrate su Vulkan**: i numeri ufficiali del repo sono CUDA.
- Un round di 15 personaggi ≈ **41 s** di inferenza locale (misurato, 18 domande a testa).

**I modelli locali**

- **Il modello locale è `slopanronpa:9b`**, creato qui da `qwen3.5:9b` con
  [`tools/Modelfile`](tools/Modelfile). Prima era il 4 B della stessa famiglia: giusto ma
  generico, e il 9 B costa gli stessi 1,5–2 s a caldo occupando però 5,7 GiB di VRAM. Il
  perché, le alternative provate e i tempi stanno in
  [`docs/03-modello-locale.md`](docs/03-modello-locale.md). In breve: il ragionamento si
  spegne con `reasoning_effort: "none"` (lo manda il gioco) e la finestra si allarga a 8192
  con il Modelfile, perché `num_ctx` non passa dall'endpoint compatibile OpenAI e a 4096
  Ollama **tronca in silenzio dall'inizio**, buttando via le regole del prompt.
- **Ai modelli di ragionamento 1024 token non bastano.** Con `lfm3` (1,7 B) il campo
  `content` restava vuoto, la risposta arrivava tutta in `reasoning`, e il pensiero del
  personaggio diventava il ragionamento del modello in inglese («We need to write a
  first-person monologue of…»). Non è il modello a essere inadatto: **spende tutto il budget
  a ragionare e non arriva mai alla risposta.** Misurato: a 1024 token non risponde mai, a
  3000 risponde in JSON pulito e in italiano. Il valore sta in Opzioni → «token massimi»,
  di partenza 1024.
- Il provider ripiega su `reasoning` quando `content` è vuoto, ma **solo se la risposta è
  finita**: se si è fermata per esaurimento token è un guasto dichiarato, non un pensiero.
  Spacciare il ragionamento per monologo è peggio di un errore, perché sembra funzionare.
- **Tempi misurati** su questa macchina (RX 6650 XT) con 16 personaggi: ~2,5 minuti a
  turno, di cui tre quarti sono Rizzo. Le richieste al modello sono parallele ma Ollama ha
  uno slot solo e le serializza comunque.
- **I due modelli si contendono la scheda.** Quando Ollama carica i suoi 3,4 GiB, i pesi di
  Rizzo vengono **sfrattati** dalla VRAM: una decisione passa da meno di un secondo a 7–20 s
  e non torna indietro da sola — Rizzo va riavviato. Il loop lo previene restituendo la
  memoria fra i pensieri e le decisioni (`LlmProvider.ReleaseAsync`).

**Godot**

- **`Button` non è un container**: non si dimensiona sul contenuto. Per un riquadro
  cliccabile a contenuto variabile si usa un `PanelContainer` + un Button piatto a tutta
  area sovrapposto (pattern `ClickOverlay` / nodo `Hit`).
- **Negli `.tscn` gli enum sono numeri e il formato non li valida.** `stretch_mode = 1` su un
  `TextureRect` è `TILE`, non `SCALE`: i segnalini mostravano l'angolo bianco dell'immagine
  senza un solo avviso. Scrivendo scene a mano, verificare ogni enum.
- **`ScrollContainer` non vincola la larghezza del figlio**: serve
  `horizontal_scroll_mode = 0`.
- **Non ricostruire una lista cliccabile mentre la si clicca.** Rifare i nodi di una griglia
  dentro uno `ScrollContainer` a ogni clic fa saltare lo scorrimento, e il clic successivo
  colpisce un altro elemento: sembra che la UI selezioni a caso. Si aggiornano i nodi **sul
  posto** (vedi `PickMarker.Fill`), collegando il segnale una volta sola. E `QueueFree()`
  libera a fine frame: finché non lo fa, il contenitore ha vecchi e nuovi figli insieme, con
  nodi cliccabili fantasma sovrapposti. Per svuotare davvero serve `RemoveChild` + `QueueFree`.
- **`HSplitContainer.SplitOffsets` è un offset relativo**, non una larghezza.
- **Il JSON dei personaggi va escapato**: virgolette non escapate dentro `description`
  facevano scartare la voce **in silenzio** (solo un avviso, e `CountMismatch` vero).
- **I `.json` dei pacchetti non sono risorse Godot**: per l'export vanno aggiunti ai filtri
  dei file non-risorsa, altrimenti il gioco esportato non trova nessun pacchetto.
- **`godot` ≠ `godot-mono`**.

---

## 9. Convenzioni

- **Si lavora in italiano**: codice commentato in italiano, documentazione in italiano,
  messaggi di commit in italiano. I dati dei personaggi sono in inglese (sono contenuto).
- **Niente stile in C#.** Colori, bordi, raggi, font → `UI/Theme.tres`. Le misure
  (`MarkerSize`, `RowHeight`) restano costanti nei componenti: sono misure, non stile.
- **Verificare, non supporre.** Il progetto ha due reti di sicurezza da usare sempre:
  `HeadlessCheck` per la logica e il server MCP per guardare la UI davvero. Più di un bug
  (segnalini tagliati, pannello fuori schermo, ritratti affiancati) era invisibile ai test
  e ovvio in uno screenshot.
- **graphify**: è installato e c'è un grafo in `graphify-out/` (gitignorato), ma è
  **obsoleto** — gli id dei nodi contengono il vecchio nome `slopanronpa` e metà del livello
  UI non esiste più. Rigenerarlo con `/graphify .` **dopo** la rifinitura della mappa.

---

## 10. Stato non committato

Niente di aperto nel codice: l'ultimo commit (`feat(loop)`) chiude il punto 5.

Resta un solo file non tracciato, **`docs/mappa.md.bak`**: è la copia di `docs/mappa.md`
di prima della riscrittura della planimetria. Non è stata cancellata perché la decisione è
dell'autrice — o si butta, o il suo contenuto va rifuso in `docs/mappa.md`.

Quando l'autrice apre l'editor, Godot ri-serializza i `.tscn` e i `.tres` che tocca
(aggiunge `uid`, riordina le sub-resource, elimina i commenti `;`): quelle modifiche sono
sue, **non sovrascriverle**.
