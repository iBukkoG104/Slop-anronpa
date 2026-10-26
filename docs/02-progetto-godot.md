# 02 — Progetto Godot: struttura, API e stato dell'implementazione

Riferimento per mettere le mani sul codice. Copre cosa c'è, cosa manca, dove intervenire.

Stato: **scheletro funzionante e verificato**. Menu → selezione pacchetto → supervisione
girano end-to-end. La simulazione non esiste ancora: i comandi di fase sono manuali.

---

## Avvio

Il progetto è in `fanganronpa-infinite-despair/`. Richiede **godot-mono**, non `godot`:
il binario in PATH è la build senza C#.

```bash
cd fanganronpa-infinite-despair

dotnet build                  # compila l'assembly C#
godot-mono -e                 # apre l'editor
godot-mono                    # esegue il gioco (scena principale: MainMenu)

# verifica automatica, senza interfaccia:
godot-mono --headless res://Scenes/HeadlessCheck.tscn
```

`HeadlessCheck` controlla il caricamento dei pacchetti, l'invariante del roster su 500
estrazioni e la costruzione delle tre schermate. Esce con codice 1 se qualcosa fallisce,
quindi è usabile in CI.

| | |
| --- | ---: |
| Godot | 4.7.2 (godot-mono) |
| Target framework | net8.0 |
| SDK | Godot.NET.Sdk/4.7.2 |
| Assembly / csproj | `fanganronpa-infinite-despair` |
| Namespace radice | `Fanganronpa` |

> `project/assembly_name` in `project.godot` è stato allineato al nome del `.csproj`
> (prima era `"fanganronpa infinite despair"`, con spazi). Devono combaciare.

---

## Struttura

```
fanganronpa-infinite-despair/
├── fanganronpa-infinite-despair.csproj
├── project.godot                  autoload GameSession + scena principale
├── UI/Theme.tres                  **tutte le scelte stilistiche**
├── Assets/Characters/             i pacchetti personaggi
│   ├── dr-thh/                    metadata.json + character-code/ + character-image/
│   ├── fr-ud/                     pacchetto OC, work in progress
│   └── custom/                    solo file .example: ignorato dallo scanner
├── Scenes/
│   ├── MainMenu.tscn              schermata intera
│   ├── PackageSelect.tscn         schermata intera
│   ├── Supervision.tscn           schermata intera
│   ├── HeadlessCheck.tscn         verifica senza interfaccia
│   └── Components/                componenti riusabili, uno per file
│       ├── Marker.tscn            segnalino di un personaggio
│       ├── FloorSlab.tscn         un piano nella sezione
│       ├── RoomCell.tscn          una stanza nella pianta
│       ├── RosterRow.tscn         una riga dell'elenco partecipanti
│       └── PackageRow.tscn        una riga dell'elenco pacchetti
├── Shaders/grayscale.gdshader     desatura i segnalini dei deceduti
└── Scripts/
    ├── Data/                      caricamento pacchetti
    │   ├── CharacterDefinition.cs
    │   ├── CharacterPackage.cs
    │   └── PackageLoader.cs
    ├── Core/                      stato e regole
    │   ├── MapData.cs
    │   ├── RosterBuilder.cs
    │   └── GameSession.cs
    ├── UI/                        solo logica, nessuno stile
    │   ├── Marker.cs  FloorSlab.cs  RoomCell.cs  RosterRow.cs  PackageRow.cs
    │   ├── MainMenu.cs  PackageSelect.cs  Supervision.cs
    ├── Autoload/mcp_interaction_server.gd
    └── Tests/HeadlessCheck.cs
```

**L'interfaccia vive nelle scene, non nel codice.** Layout, testi statici, ancoraggi,
margini e stile stanno nei `.tscn` e in `UI/Theme.tres`. Gli script C# fanno solo due
cose: leggere i nodi con `GetNode` e riempirli di dati.

### `UI/Theme.tres` — il sistema di stile

Un Theme di Godot, modificabile dal Theme editor senza toccare una riga di codice.
Nessun colore e nessuno stylebox è più scritto in C#. Le scene scelgono l'aspetto con
`theme_type_variation`, che è la variante di tipo del tema.

| Famiglia | Varianti |
| --- | --- |
| Pannelli | `PanelBar` `PanelSlab` `PanelSlabSelected` `PanelSlabLocked` `PanelRoom` `PanelRoomElevator` `PanelRoomBody` `PanelStatus` `PanelStatusAmber` `PanelStatusPink` `PanelRowHighlight` `PanelRowPlain` `PanelMarker` `PanelShaft` |
| Testo | `LabelTitle` `LabelSubtitle` `LabelBig` `LabelH2` `LabelH3` `LabelDim` `LabelFaint` `LabelTiny` `LabelStat` `LabelStatKey` `LabelAmber` `LabelAmberBig` `LabelPink` `LabelPinkBig` `LabelRoom` `LabelMarkerName` |
| Pulsanti | `ButtonPrimary` `ButtonInvisible`, più lo stile base di `Button` |

Cambiare il colore d'accento del gioco significa cambiare un valore in `Theme.tres`:
si propaga a pulsanti primari, bordo del piano selezionato e barra di convergenza.

### Componenti riusabili

Ogni componente è una scena con il proprio script, istanziata dal codice con un metodo
`Create(...)` statico. Aggiungere un elemento alla UI non vuol dire costruire nodi a mano:
vuol dire istanziare il componente giusto.

| Componente | `Create(...)` riceve | Costanti |
| --- | --- | --- |
| `Marker` | definizione, lato, deceduto, mostra nome | `BorderRatio = 0.068f`, `RadiusRatio = 0.14f` |
| `FloorSlab` | piano, presenti, selezionato, cadavere, nota, callback | `MarkerSize = 20` |
| `RoomCell` | stanza, occupanti, ascensore attivo, cadavere | `MarkerSize = 34`, `RowHeight = 86` |
| `RosterRow` | partecipante, posizione, evidenziato | `MarkerSize = 26` |
| `PackageRow` | pacchetto, callback | — |

## Flusso fra le scene

```
MainMenu ──"Gioca"──▶ PackageSelect ──"Avvia simulazione"──▶ Supervision
   ▲                       │                                      │
   └───────"Indietro"──────┘◀──────────────"Menu"─────────────────┘
```

Lo stato sopravvive ai cambi di scena nell'autoload **`GameSession`**, registrato in
`project.godot` e raggiungibile da ovunque con `GameSession.Instance`.

---

## Livello dati — i pacchetti

Un pacchetto è una cartella sotto `Assets/Characters/` con `metadata.json`,
`character-code/` e `character-image/`. Una cartella senza `metadata.json` viene ignorata
in silenzio: è il caso di `custom/`, che ne ha solo un `.example`.

### `CharacterDefinition`

Un personaggio. Gli array `name` e `ultimate` del JSON hanno due slot `[usato, vero/segreto]`.

| Proprietà | Tipo | Significato |
| --- | --- | --- |
| `Id` | string | id della voce in metadata.json (`"mukuro-disguise"`) |
| `DisplayName` | string | nome con cui si presenta — `name[0]` |
| `TrueName` | string | nome reale — `name[1]`, oppure `DisplayName` se lo slot è vuoto |
| `DisplayUltimate` | string | ultimate pubblico — `ultimate[0]` |
| `SecretUltimate` | string | ultimate segreto (Despair/Hope) — `ultimate[1]` |
| `Sex` | Sex | dalla chiave `"sex"`: `M` → Male, `F` → Female, `NB` → NonBinary |
| `Subject` `Object` `Possessive` | string | pronomi inglesi (`he/she/they`…), per i prompt cloud |
| `SexTag` | string | sigla per la UI: `M`, `F`, `NB`, `?` se non dichiarato |
| `Description` `Backstory` `Behaviour` | string | testi del personaggio |
| `ImagePath` | string | percorso `res://` del segnalino; vuoto se manca |
| `PackageId` | string | pacchetto di provenienza |
| `Tint` | Color | **colore di fondo ricavato dal PNG** |
| `Marker` | Texture2D? | texture caricata pigramente |
| `IsDisguised` | bool | `TrueName != DisplayName` |
| `ShortName` | string | primo nome, per le etichette sulla mappa |

Un valore `sex` assente o non riconosciuto diventa `Sex.Unspecified`, registra un avviso
nel pacchetto e usa i pronomi neutri. Il caricamento non fallisce mai per questo.

### `CharacterPackage`

| Proprietà | Tipo | Significato |
| --- | --- | --- |
| `Id` | string | nome della cartella |
| `Name` `Description` | string | dal metadata.json |
| `DeclaredCount` | int | campo `characters` del metadata |
| `Characters` | List | voci caricate con successo |
| `Warnings` | List\<string\> | voci saltate, file mancanti, JSON invalido |
| `CountMismatch` | bool | `DeclaredCount` ≠ voci caricate |
| `IsPlayable` | bool | almeno `MinCharacters` (4) personaggi |

### `PackageLoader` — statico

| Metodo | Firma | Cosa fa |
| --- | --- | --- |
| `ScanPackages()` | `List<CharacterPackage>` | scansiona la radice, ordine alfabetico di id |
| `EnsureMarker(def)` | `void` | carica texture e ricava `Tint`; idempotente |
| `LastErrors` | `List<string>` | errori non attribuibili a un pacchetto |

**Non lancia mai eccezioni verso l'alto.** Un pacchetto scritto male perde la singola voce
e registra un avviso, invece di far cadere il gioco. È il comportamento giusto per un
sistema in cui l'utente aggiunge cartelle a mano.

Due dettagli non ovvi:

- **Caricamento immagini a due vie.** Prima prova `ResourceLoader`/`GD.Load<Texture2D>`
  (PNG importato da Godot), poi ripiega su `Image.LoadFromFile`. La seconda via serve per
  i pacchetti che l'utente aggiunge **dopo l'export**, che non sono risorse importate.
- **`Tint` è ricavato, non configurato.** `SampleBackground` campiona 36 punti su un anello
  appena dentro il bordo bianco (inset 10% del lato), scarta i pixel quasi bianchi e
  prende il colore più frequente. Il ritratto raramente tocca tutti e quattro i lati,
  quindi la moda è lo sfondo. Nessuna tabella colori da mantenere a mano.
- **Senza immagine c'è comunque un colore.** `FallbackTint` deriva una tinta stabile
  dall'hash FNV dell'id, con saturazione e luminosità in una banda stretta. Serve ai
  pacchetti ancora senza artwork, dove altrimenti tutti i segnalini uscirebbero dello
  stesso grigio: con 16 personaggi e zero PNG restano comunque distinguibili. Appena
  l'immagine esiste, `SampleBackground` la sovrascrive.

---

## Core — regole e stato

### `RosterBuilder` — la regola Mukuro/Junko

```csharp
static List<CharacterDefinition> Build(
    CharacterPackage pkg, int size, RandomNumberGenerator rng, List<string>? log = null)
```

`DefaultRosterSize = 15`.

**Invariante:** due personaggi selezionati non possono presentarsi con lo stesso nome, né
essere la stessa persona.

Il controllo è sul **nome**, non sugli id, quindi copre da solo i tre casi richiesti e
continua a funzionare per pacchetti futuri che introducano altri travestimenti:

| Situazione | Esito |
| --- | --- |
| Junko già dentro, entra Mukuro | Mukuro forzata a `mukuro-normal` (nome duplicato) |
| Mukuro travestita dentro, entra Junko | la travestita perde il travestimento, Junko entra |
| Solo Mukuro, senza Junko | entrambe le versioni ammesse, scelta casuale |
| Le due versioni di Mukuro insieme | impossibile: stessa `TrueName` |

Verificato su 500 estrazioni (`HeadlessCheck`):

```
470x  junko=True  disguise=False normal=True
 15x  junko=False disguise=False normal=True
 13x  junko=False disguise=True  normal=False
  2x  junko=True  disguise=False normal=False
```

Mai `junko+disguise`, mai `disguise+normal`.

### `MapData`

`BuildFloors()` restituisce gli 8 piani dall'alto in basso. `Room` è un record
`(Id, Name, Cols, Rows, Elevator)`; `Cols`/`Rows` sono l'impronta nella griglia della pianta.

Piani: `scuola5` `scuola4` (bloccati) · `scuola3` `scuola2` `scuola1` · `dorm2` `dorm1` ·
`basement` (si sblocca in convergenza).

> **Le stanze sono provvisorie.** Il grafo di adiacenze — quali stanze confinano, dove sono
> le scale, quali passaggi si aprono con gli sblocchi — **non è ancora modellato**. È il
> prossimo pezzo di design, e serve sia al movimento sia al sistema degli alibi.

### `GameSession` — autoload

| Proprietà | Tipo | Note |
| --- | --- | --- |
| `Instance` | GameSession? | accesso statico |
| `Package` | CharacterPackage? | pacchetto in uso |
| `Participants` | List\<Participant\> | chi è in partita |
| `Floors` | List\<Floor\> | copia mutabile della mappa |
| `CurrentPhase` | Phase | `Exploration` `Investigation` `Convergence` `Trial` |
| `Chapter` `Turn` | int | contatori |
| `TurnsToTrial` | int | conto alla rovescia, solo in investigazione |
| `InvestigationLength` | int | denominatore della barra |
| `SetupLog` | List\<string\> | note del roster (travestimenti risolti) |
| `AliveCount` `AtElevatorCount` | int | derivati |

`Participant`: `Character`, `FloorId`, `RoomId`, `Alive`, `AtElevator`.

| Metodo | Stato |
| --- | --- |
| `StartSimulation(pkg, rosterSize)` | **segnaposto** — estrae il roster e distribuisce a caso nelle stanze sbloccate |
| `SetPhase(phase)` | **segnaposto** — in convergenza teletrasporta all'atrio invece di farceli arrivare |
| `FindFloor` `InFloor` `InRoom` | completi |

---

## UI

### Come si legge una schermata

Ogni schermata è una scena con la struttura statica completa. Lo script trova i nodi che
deve riempire e lascia stare tutto il resto. Esempio da `Supervision.cs`:

```csharp
const string body = "Margin/Page/Body";
_schoolTower = GetNode<VBoxContainer>($"{body}/BuildingPanel/Column/Towers/SchoolTower");
_planRows    = GetNode<VBoxContainer>($"{body}/PlanPanel/Scroll/Column/Rows");
```

I contenitori che il codice riempie sono quelli con un nome parlante: `SchoolTower`,
`DormTower`, `Rows`, `PackageList`, `MarkerGrid`, `Errors`, `WarningsList`. Rinominare un
nodo nell'editor rompe il `GetNode` corrispondente: sono l'unico accoppiamento fra scene
e codice.

| Scena | Script | Cosa fa lo script |
| --- | --- | --- |
| `MainMenu.tscn` | `MainMenu.cs` (21 righe) | collega due pulsanti |
| `PackageSelect.tscn` | `PackageSelect.cs` | elenco pacchetti, dettaglio, avvio |
| `Supervision.tscn` | `Supervision.cs` | `Refresh()` → barra, edificio, pianta, roster |

`Supervision.Refresh()` ricostruisce tutto da zero a ogni cambio di fase o di piano.
Va bene a queste dimensioni; se diventerà pesante, il punto da ottimizzare è aggiornare i
componenti esistenti invece di ricrearli.

## Implementato vs da implementare

### Fatto

| Area | |
| --- | --- |
| Caricamento pacchetti | scansione, parsing tollerante, avvisi, `custom/` ignorato |
| Segnalini | bordo proporzionale, tint automatico dal PNG, fallback iniziali, grigio per i morti |
| Regola identità | invariante nome/persona, verificata su 500 estrazioni |
| Navigazione | tre scene, autoload, stato condiviso |
| Supervisione | sezione edificio, pianta, roster, barra di fase, vano ascensore |
| Sistema di stile | `UI/Theme.tres` con 32 varianti di tipo, zero stile in C# |
| Componenti | cinque scene riusabili istanziate dal codice |
| Verifica | `HeadlessCheck` eseguibile in CI |

### Da fare, in ordine di dipendenza

| # | Cosa | Dove |
| --- | --- | --- |
| 1 | **Grafo di adiacenze delle stanze** — confini, scale, sblocchi | `MapData` |
| 2 | **Memoria per personaggio** — fatti strutturati + sinossi narrativa | nuovo `Core/Memory.cs` |
| 3 | **Client OpenRouter** — 15 chiamate parallele `Task.WhenAll` | nuovo `Core/OpenRouterClient.cs` |
| 4 | **Client Rizzo-Flow** — POST a `127.0.0.1:8017/v1/decisions`, seriale | nuovo `Core/RizzoClient.cs` |
| 5 | **Loop dei turni** — fan-out cloud, fan-in Rizzo, applicazione | `GameSession` |
| 6 | **Policy dell'intento** — `aggressività × occasione² × pressione^1.5` | nuovo `Core/IntentPolicy.cs` |
| 7 | **Omicidio, tracce, prove** | nuovo `Core/Evidence.cs` |
| 8 | **Investigazione** con conto alla rovescia reale | `GameSession.SetPhase` |
| 9 | **Convergenza autonoma** + scorta a chi non arriva | `GameSession.SetPhase` |
| 10 | **Class Trial** — dibattito, prove, voto con doppio controllo | nuova scena |

Fuori da questa scaletta e in attesa del documento della mappa: **rifinitura di mappa e
grafica**, per avvicinarsi alla planimetria reale di Danganronpa e per le scelte stilistiche.

Il dettaglio di 3, 4 e 6 è in [`01-azioni-e-sensori.md`](01-azioni-e-sensori.md), già
validato contro il server Rizzo-Flow reale.

---

## Guidare il gioco da fuori (MCP)

`Scripts/Autoload/mcp_interaction_server.gd` è registrato come autoload `McpInteractionServer`
e apre un TCP su `127.0.0.1:9090` **quando il gioco è in esecuzione** — non nell'editor.
Da lì i tool `game_*` del server MCP di Godot possono leggere l'albero delle scene,
simulare clic e catturare screenshot.

Due cose da sapere:

- i tool `game_*` funzionano solo su un processo **lanciato dal server MCP** (`run_project`),
  non su un'istanza avviata a mano;
- un clic su un pulsante va preceduto da un `game_mouse_move` sulla stessa posizione,
  altrimenti non viene raccolto.

Se un giorno distribuirai una build, conviene rendere l'autoload condizionale
(`OS.IsDebugBuild()`): altrimenti la porta si apre anche per chi gioca.

## Dove mettere le mani

**Cambiare colori, font, bordi, raggi, spaziature** — `UI/Theme.tres`, dall'editor
(Theme editor) o a mano. Non serve toccare C#. Il colore dei personaggi fa eccezione:
viene dal PNG, vedi `SampleBackground` / `FallbackTint`.

**Cambiare il layout di una schermata** — la sua scena in `Scenes/`. Finché i nodi che il
codice riempie mantengono il nome, lo script continua a funzionare.

**Cambiare l'aspetto di un segnalino, di un piano, di una stanza** — la scena del
componente in `Scenes/Components/`. La modifica si propaga a ogni istanza.

**Cambiare la dimensione dei segnalini** — la costante `MarkerSize` nel componente che li
contiene (`FloorSlab`, `RoomCell`, `RosterRow`), non nel tema: è una misura, non uno stile.

**Aggiungere un pacchetto** — crea `Assets/Characters/<id>/` con `metadata.json`,
`character-code/` e `character-image/` (PNG 296×296). Nessun codice da toccare.

**Cambiare la mappa** — `MapData.BuildFloors()`. `Cols`/`Rows` sono l'impronta nella
griglia a 6 unità.

**Collegare la simulazione** — `GameSession.StartSimulation` e `SetPhase` sono i due punti
di innesto. La UI legge solo lo stato, quindi si aggiorna chiamando `Supervision.Refresh()`.

## Trappole note

**`GridContainer` non supporta lo span** — risolto, ma vale la pena sapere perché. La
pianta non usa più `GridContainer`: le stanze sono impaccate in righe da `PlanColumns`
unità, e dentro una riga ogni stanza prende una frazione della larghezza pari alle sue
colonne (`SizeFlagsStretchRatio = span`). Così la pianta si adatta al pannello. Resta
un'approssimazione: le stanze non hanno posizioni reali, solo un ordine e una larghezza.

**Uno `ScrollContainer` non vincola la larghezza del figlio.** Dimensiona il figlio alla
sua dimensione minima e lo lascia scorrere, quindi una pianta "adattiva" dentro uno
ScrollContainer scorreva in orizzontale invece di restringersi. Serve
`HorizontalScrollMode = ScrollMode.Disabled`.

**Gli enum nei `.tscn` sono numeri, e sbagliarli non dà errore.** `stretch_mode = 1` su un
`TextureRect` è `TILE`, non `SCALE`: i segnalini mostravano l'angolo bianco dell'immagine da
296px affiancata dentro un riquadro da 32, senza una sola riga di avviso. Il valore giusto è
`stretch_mode = 0`. Quando si scrive una scena a mano, ogni enum va verificato contro la
documentazione della classe: il formato `.tscn` non li valida.

**`Button` non è un container.** Aggiungere figli a un Button non ne cambia la dimensione
minima: con molti segnalini questi debordavano fuori dal riquadro del piano. I riquadri
sono ora `PanelContainer`, che prendono la dimensione dal contenuto, con sopra un
`ClickOverlay` — un Button piatto con stylebox vuote, a tutta area, che raccoglie il clic
senza influenzare la dimensione. È il pattern da riusare per qualsiasi riquadro cliccabile
con contenuto variabile.

**`HSplitContainer.SplitOffsets` è un offset relativo**, non una larghezza. Impostarlo a
380 spingeva il divisore 380px oltre la posizione di default, fuori dalla finestra. La
selezione pacchetti usa un `HBoxContainer` con `SizeFlagsStretchRatio`.

**Il JSON dei personaggi va escapato.** `mukuro-disguise.json` conteneva virgolette non
escapate dentro `description` e veniva scartato in silenzio — il caricatore registrava
l'avviso ma il personaggio spariva dal pool. Dentro una stringa JSON le virgolette si
scrivono `\"`. Il sintomo è una voce in meno e `CountMismatch` vero.

**`godot` non è `godot-mono`.** Il binario in PATH non ha il supporto C# e aprirebbe il
progetto senza script. Il server MCP di questo progetto punta a `/usr/bin/godot-mono`.

**File JSON ed export.** I `.json` dei pacchetti non sono risorse Godot: per includerli
in una build esportata vanno aggiunti ai filtri di export
(`*.json` in "Filtri per esportare file non risorsa"). Altrimenti il gioco esportato non
trova nessun pacchetto.

**`Celestia` e `Toko` risultano `IsDisguised`.** È corretto: hanno un nome vero diverso da
quello usato. Non creano conflitti perché nessun altro si presenta con quel nome, quindi
l'invariante non interviene mai su di loro.
