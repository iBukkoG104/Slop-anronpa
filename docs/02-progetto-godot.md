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
| Finestra | parte a schermo intero, `stretch` **disabled**; F11 entra ed esce |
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
| `ThoughtBox` | niente; poi `ShowThought` / `ShowPlaceholder` | `PortraitSize = 96` |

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

La planimetria è **disegnata per il gioco**, non ricalcata dall'originale: **112 stanze su
8 piani**, con coordinate vere su una griglia.

I cinque piani della scuola seguono tutti la stessa pianta, perché chi guarda impari
l'edificio una volta sola:

```
  x=0        x=1 .. x=12                 x=13
  ┌────┬───────────────────────────────┬────┐
  │    │  ala nord      (y=0, alta 2)  │    │
  │scala├──────────────────────────────┤scala│
  │ovest│  CORRIDOIO     (y=2, alta 1) │ est │
  │    ├───────────────────────────────┤    │
  │    │  ala sud       (y=3, alta 2)  │    │
  └────┴───────────────────────────────┴────┘
```

Le scale stanno nei torrini alle due estremità. Il dormitorio ha una pianta sua: due bande
comuni attorno al corridoio principale e, sotto, un'**ala notte** con le camere su due file
ai lati del proprio corridoio — generate una per partecipante, da 6 a 32.

I cinque piani in breve: **1°** ingresso, palestra, infermeria, MonoShop e il vano
dell'ascensore; **2°** la **libreria** con l'archivio, aule e la stanza segreta dietro il
bagno; **3°** piscina, sala ricreazione, sauna; **4°** i laboratori (chimica, fisica, arte,
musica, tutti insonorizzati o pieni di arnesi); **5°** l'ala chiusa — **Lab. biologia che
fa da obitorio**, sala server, sala di controllo di Monokuma, ufficio del preside, dojo e
giardino botanico.
`BuildFloors(students)` li restituisce dall'alto in basso.

Piani: `scuola5` `scuola4` `scuola3` `scuola2` `scuola1` · `dorm2` `dorm1` · `basement`.

#### Il modello di movimento

Ogni piano ha un **corridoio** che fa da snodo; le stanze si affacciano su di esso. Le
sotto-stanze (`ParentId`) si raggiungono **solo attraversando la stanza madre**: in cucina
si entra dalla caffetteria, negli archivi dalla libreria, nella sauna dalle terme. È ciò
che rende verificabili gli alibi — due personaggi possono essersi visti solo se erano in
stanze collegate.

Le **scale** sono una stanza per piano e sbarcano sul *pianerottolo gemello*, non nel
corridoio dell'altro piano: una rampa è la stessa cosa vista dai due lati, ed è l'unico
modo perché il collegamento risulti reciproco.

| Campo di `Room` | Effetto |
| --- | --- |
| `ParentId` | annida la stanza: unica via d'accesso |
| `IsCorridor` | lo snodo del piano, uno per piano |
| `StairsTo` | id del piano collegato |
| `Locked` + `LockNote` | chiusa; `Hidden` = esiste ma va scoperta |
| `AlsoConnects` | collegamenti che l'albero non copre, anche fra piani (`"dorm1/corrscuola"`) |
| `Affordances` | cosa offre la stanza: vedi sotto |
| `OwnerId` | se è la stanza di uno studente |
| `Cols` `Rows` | impronta nella griglia della pianta |

#### Affordance

`[Flags] Affordance` dice cosa una stanza mette a disposizione: `Weapon` `Blade` `Blunt`
`Water` `Fire` `Disposal` `Concealment` `Medical` `Chemicals` `Tools` `Surveillance`
`Records` `Soundproof` `Lockable`.

`Weapon` è la **precondizione dura** dell'omicidio (punto 6): il programma madre la
verifica sul game state, non la chiede mai a Rizzo-Flow. Al capitolo 1 ci sono 20 stanze
con un'arma, la cucina fra queste.

#### Stanze degli studenti

Non sono scritte in `MapData`: ne viene creata una per partecipante, perché il roster va da
6 a 32 (punto 4b, **risolto**). Il kit nei cassetti cambia col sesso — cucito con le
forbici (`Blade`, `Lockable`: la studentessa può chiudersi nel bagno), carpenteria col
martello (`Blunt`, `Tools`) — quindi **ogni stanza è un'occasione**, oltre che insonorizzata.

#### API

| Metodo | Cosa fa |
| --- | --- |
| `BuildFloors(students)` | costruisce l'edificio, stanze degli studenti incluse |
| `Reachable(floors, floorId, roomId, ignoreLocks)` | le stanze raggiungibili in un passo |
| `Accessible(floor, room)` | vero se ci si entra davvero: risale tutta la catena delle madri |
| `OpenRooms(floors)` | le stanze dove un personaggio può trovarsi adesso |
| `ApplyChapterUnlocks(floors, chapter)` | apre i piani che spettano al capitolo |

Costanti: `StartFloor` `TrialFloor` `TrialRoom` `ElevatorFloor` `ElevatorRoom`.
`StudentRoomId(c)` dà l'id della stanza di un personaggio; include il pacchetto, perché un
cast misto può pescare lo stesso id interno da due pacchetti diversi.

**All'avvio ciascuno si sveglia nella propria stanza** (`GameSession.StartSimulation`), non
più sparpagliato a caso: è il primo giorno.

> `Accessible` risale la catena perché *aperta* non basta: la stanza di controllo di
> Monokuma non è chiusa, ma sta dentro il Datacenter blindato. Senza questo controllo la
> simulazione ci piazzerebbe dentro un personaggio da cui non esce più — ed è esattamente
> il bug che `MapChecks` ha trovato.

#### Sblocchi

Un piano per capitolo: `scuola1` e `dorm1` dal capitolo 1, poi `scuola2`…`scuola5`.
`dorm2` al 4. Il `basement` non segue i capitoli: si apre solo per il Class Trial.

#### Verifica

`Scripts/Tests/MapChecks.cs`, dentro `HeadlessCheck`: integrità (madri, scale, collegamenti),
**reciprocità di tutti i 196 collegamenti**, raggiungibilità di tutte le 98 stanze, sblocchi
per capitolo, l'atrio dell'ascensore raggiungibile da ogni stanza aperta (senza, la
convergenza si pianta per sempre), un'arma disponibile al capitolo 1 (senza, non c'è
partita) e le stanze degli studenti da 6 a 32.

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
| `ThoughtLog` | List\<SpokenThought\> | cosa ha pensato chi, in ordine; `LastThought` è l'ultimo |
| `AliveCount` `AtElevatorCount` | int | derivati |

`Participant`: `Character`, `FloorId`, `RoomId`, `Alive`, `AtElevator`.

| Metodo | Stato |
| --- | --- |
| `StartSimulation(pkg, rosterSize)` | **segnaposto** — estrae il roster e distribuisce a caso nelle stanze sbloccate |
| `SetPhase(phase)` | **segnaposto** — in convergenza teletrasporta all'atrio invece di farceli arrivare |
| `RecordThought(who, testo)` | completo — lo chiamerà il loop dei turni |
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
| Client Rizzo-Flow | `Core/RizzoClient.cs`, domande tipizzate, seriale, astensioni `null` |
| Client OpenRouter | `Core/OpenRouterClient.cs`, N chiamate parallele, fallimenti isolati |
| Selezione del cast | a mano, 6–32 studenti, da più pacchetti insieme, conflitti mostrati |
| Memoria | `Core/Memory.cs`, ibrida: fatti protetti dalla madre, prosa dal modello |
| Prompt cloud | `Core/PromptBuilder.cs`, uno per personaggio, isolato e nel budget |
| Inventario | `Core/Inventory.cs`, per personaggio e per stanza; catalogo in `Core/ItemCatalog.cs` |
| Menu di stanza | tasto destro sulla pianta → «Genera oggetto», clampato dentro lo schermo |

### La pianta si disegna, non si impacchetta

`UI/PlanGrid.cs` posiziona le stanze alle loro coordinate; il pannello decide solo quanto
sono larghe le celle, mai dove stanno.

> Prima le stanze venivano messe in fila e mandate a capo quando finiva lo spazio, come le
> parole di un paragrafo. Il grafo delle adiacenze era corretto, ma la pianta non somigliava
> a un edificio, e la diagnosi ovvia — «le stanze sono nell'ordine sbagliato» — era quella
> sbagliata: mancava proprio l'idea di *posizione*.

Da qui il controllo che rende la planimetria verificabile: **ogni passaggio fra due stanze
dello stesso piano deve corrispondere a un muro in comune.** Una porta fra stanze che non
confinano non esiste. È il test che ha trovato subito un difetto vero nel disegno nuovo —
l'ala notte era attaccata al corridoio principale nel grafo ma stava altrove sul foglio.

### Oggetti: catalogo, depositi, menu di generazione

Gli oggetti sono in `Core/Inventory.cs` (`Item`: id stabile + nome leggibile; `Inventory`:
aggiungi/togli/c'è/descrivi). Ciascun personaggio porta il suo in `Participant.Inventory`,
nasce vuoto a ogni partita. Le copie dello stesso id sono ammesse: due martelli sono due
martelli, e `Remove` ne toglie una alla volta, restituendo `Item?` (`null` se non c'è).

Ciò che giace **nelle stanze** sta in `GameSession.ItemsIn(roomId)`, un inventario per
stanza creato al primo accesso e svuotato a ogni nuova partita. Gli id di stanza sono
unici a scala di edificio — verificato in `MapChecks` — quindi una chiave sola basta.

Il catalogo degli oggetti esistenti è `Core/ItemCatalog.cs`: un elenco fisso, non una
generazione casuale, perché l'id è la chiave con cui la madre verificherà precondizioni
(`Affordance`) e poi le prove; un oggetto inventato a runtime non ha precondizioni
verificabili. Quando l'autrice passerà la lista completa, qui si aggiungono righe. La
lista delle stanze su cui distribuire sta in `docs/stanze.json` (authoring: le camere
degli studenti hanno id `stanza-<pacchetto>-<personaggio>`, nascono a runtime).

**Tasto destro su una stanza della pianta** apre il menu di `UI/RoomMenu.cs`: una voce,
«Genera oggetto», che apre il catalogo; si sceglie, l'oggetto atterra nella stanza, il
contatore `×N` accanto al nome e «In stanza: …» nel tooltip lo dicono, e la pianta si
ridisegna. La posizione è *fermata dentro lo schermo* (`ClampToScreen`, puro, verificato
in `MenuChecks`): col cursore ai bordi il menu rientra invece di tagliarsi.

> **Il menu è un Control nella scena, non un popup.** I popup di Godot, mentre sono
> aperti, si prendono tutto l'input: né `_Input` né il segnale `WindowInput` vedono un
> clic fuori, e con gli eventi sintetici (server MCP) finisce nel nulla — misurato. Qui
> il menu è un Control trasparente a tutta schermata con il pannello sopra: il clic
> fuori colpisce il fondo, che chiude; il clic su una voce genera. Il menu lo possiede
> `Supervision` (`ShowRoomMenu`), non la cella — una cella si ricostruisce a ogni
> refresh, e un menu figlio della cella morirebbe con lei. Dalla sola stanza id esiste
> anche `ShowRoomMenu(roomId, pos)`, la via degli strumenti esterni.

> Trappola di `RoomCell`: `_Ready` corre **due volte** — a mano in `Create`, da Godot
> quando la cella entra nell'albero. `GetNode` ridondante non fa danno, ma un `+=` su un
> segnale si collegherebbe due volte; il collegamento è difeso da un flag.

Verifica: `MenuChecks` (catalogo senza id doppi, clamp ai bordi) più `CheckRoomMenu` su
scena vera (menu costruito, montato e popolato). Dal vivo via MCP, con eventi consegnati
alla pipeline GUI con `push_input` (il vero percorso del clic): apertura, chiusura col
clic sinistro fuori, catalogo, generazione di un martello con `×1` sulla stanza.

### `Scenes/Options.tscn` — la schermata opzioni

Copre le due cose da cui dipende la simulazione: il **provider LLM** che muove i personaggi
e il server **Rizzo-Flow** che quantifica.

A sinistra l'elenco degli otto provider, ciascuno con tre stati tenuti distinti — *chiave
trovata*, *senza chiave* (server locale, non gliene serve una), *nessuna chiave* — perché
confonderli manda fuori strada chi sta cercando di capire perché un provider non risponde.
A destra il modello, l'indirizzo, e due pulsanti che toccano la rete: **Elenca modelli**
(chiede il catalogo) e **Prova il modello** (manda una richiesta da 16 token per verificare
indirizzo, chiave e nome del modello in un colpo solo). Sotto, l'endpoint di Rizzo-Flow con
la sua prova, che riporta anche i token di input usati sul budget di contesto.

> **La chiave API si incolla qui, ma non finisce in `settings.cfg`.** Va nel file
> `user://<provider>.key`, che è lo stesso posto da cui il gioco la leggeva già: nessun
> percorso di salvataggio nuovo, nessun formato nuovo. `settings.cfg` viene riletto e
> riscritto a ogni cambio di modello, e un segreto mescolato lì verrebbe copiato in giro
> senza che nessuno se ne accorga; il file della chiave non viene mai riletto per altro.
>
> La casella **non rimostra mai la chiave salvata**: resta vuota, e una riga sotto dice che
> c'è e da dove viene. Riempirla di pallini farebbe credere di poterla rileggere, e la
> metterebbe in ogni screenshot. Premere «Salva» con la casella vuota la toglie.
>
> **Una chiave salvata vince sulla variabile d'ambiente.** Il file esiste solo se qualcuno
> l'ha scritto da questa schermata, adesso; la variabile è aria che il processo si porta
> dietro da chissà dove — e se vincesse lei, una chiave appena incollata verrebbe ignorata
> in silenzio. Verificato in `ClientChecks.CheckApiKeySource`.
>
> Il motivo per cui la casella esiste: la variabile d'ambiente **non arriva** a un gioco
> lanciato da un'icona o da un server MCP, perché quella non eredita l'ambiente della shell
> interattiva. Il codice funzionava, non aveva niente da leggere.

`Core/AppSettings.cs` salva in `user://settings.cfg`: provider attivo, modello e indirizzo
per ciascun provider, temperatura, tetto dei token, endpoint di Rizzo. **Nient'altro** —
in particolare nessun segreto.

### Da fare, in ordine di dipendenza

| # | Cosa | Dove |
| --- | --- | --- |
| 6 | **Policy dell'intento** — `aggressività × occasione² × pressione^1.5` | nuovo `Core/IntentPolicy.cs` |
| 7 | **Omicidio, tracce, prove** | nuovo `Core/Evidence.cs` |
| 8 | **Investigazione** con conto alla rovescia reale | `GameSession.SetPhase` |
| 9 | **Convergenza autonoma** + scorta a chi non arriva | `GameSession.SetPhase` |
| 10 | **Class Trial** — dibattito, prove, voto con doppio controllo | nuova scena |

Fatti: **1** (grafo di adiacenze), **2** (memoria, ibrida dal 2026-12-08), **2b** (prompt
cloud), **2c** (ora: una sola IA, provider a scelta), **4b** (pianta adattiva da 6 a 32
studenti) e **5** (loop dei turni, dal 2026-12-08).

Il punto 6 è il prossimo: oggi `TurnLoop.Interpret` prende l'azione campionandola dalla
distribuzione di Rizzo, e la policy dell'intento si infila proprio lì, fra la risposta del
server e l'azione applicata.

Fuori da questa scaletta: il **redesign completo della UI**, previsto dall'autrice ora che
la planimetria è chiusa.

Il dettaglio di 6 è in [`01-azioni-e-sensori.md`](01-azioni-e-sensori.md), già validato
contro il server Rizzo-Flow reale.

---

## La selezione del cast

Il cast si compone **a mano** e può pescare da **pacchetti diversi**: la lista a sinistra di
`PackageSelect` sceglie quale pacchetto *sfogliare*, non quale *giocare*. Da
`RosterBuilder.MinRosterSize` (6) a `MaxRosterSize` (32). "Riempi a caso" completa il cast
fino al bersaglio, ed è il comportamento vecchio, tenuto perché provare una partita non deve
costare venti clic.

L'invariante di identità sta tutta in `RosterBuilder.CanAdd`, e **scelta a mano e
riempimento casuale ci passano entrambi**: i due modi non possono divergere.

```csharp
var check = RosterBuilder.CanAdd(candidato, cast, pool);   // non modifica niente
if (check.Accepted) RosterBuilder.Add(cast, check, note);
```

Separare la verifica dall'applicazione è ciò che permette di **mostrare** il conflitto
invece di risolverlo in silenzio:

| `SelectionStatus` | Nel segnalino |
| --- | --- |
| `Ok` | cliccabile, entra così com'è |
| `Adjusted` | cliccabile, etichetta `smaschera` e nota: un travestimento cadrà |
| `Blocked` | spento, etichetta `non ammesso`, motivo nel tooltip |

Il `pool` è l'unione dei personaggi di **tutti** i pacchetti, e serve anche a trovare la
versione scoperta di un travestito. Da qui un caso nuovo: lo stesso personaggio presente in
due pacchetti diversi ha id diversi ma è **una persona sola**, e il secondo viene bloccato.

## I due client di rete

Stesso principio dell'architettura, applicato al codice: **il cloud interpreta, Rizzo
quantifica, il madre decide.** Nessuno dei due client decide niente, e nessuno dei due
costruisce i prompt: quelli li costruisce `PromptBuilder`, che sta in `Core/` perché
dipende dalla memoria e non dal trasporto.

### `Core/Llm/` — i provider

**Una sola IA muove tutto il cast** (decisione del 2026-12-06). Il provider è una scelta di
configurazione, non un vincolo di progetto.

La colonna «chiave» è la variabile d'ambiente; in alternativa la si incolla dalle Opzioni,
che la scrive in `user://<provider>.key` e ha la precedenza sull'ambiente.

| Provider | Formato | Chiave |
| --- | --- | --- |
| Anthropic | Messages | `ANTHROPIC_API_KEY` |
| OpenAI | chat/completions | `OPENAI_API_KEY` |
| Google Gemini | generateContent | `GEMINI_API_KEY` |
| OpenRouter | chat/completions | `OPENROUTER_API_KEY` |
| Groq | chat/completions | `GROQ_API_KEY` |
| DeepSeek | chat/completions | `DEEPSEEK_API_KEY` |
| Ollama (locale) | chat/completions | nessuna |
| Compatibile OpenAI | chat/completions | `LLM_API_KEY`, facoltativa |

```csharp
using var llm = LlmProviders.Create(LlmProviderId.Anthropic);
if (!llm.Ready) GD.Print(llm.NotReadyReason);     // dice dove mettere la chiave, mai quale

string modello = await LlmProviders.ResolveModelAsync(llm);
var esito = await llm.AskAsync(new LlmRequest { Model = modello, System = ..., User = ... });
if (esito.Ok) foreach (var t in ThoughtParser.ParseMany(esito.Text)) { … }
```

`LlmProvider` tiene ciò che è identico ovunque — ritentativi su 429 e 5xx con rispetto di
`Retry-After`, backoff esponenziale con jitter, misura dei tempi, risoluzione della chiave da
ambiente o da `user://`. Le sottoclassi implementano solo le due cose che cambiano davvero:
come si costruisce la richiesta e come si legge la risposta.

Tre differenze che costano un pomeriggio se le si scopre a runtime, e che i test fissano:

- **Anthropic** tiene il system fuori dai messaggi e pretende `max_tokens`.
- **Gemini** mette il modello nell'URL, chiama i messaggi `contents`/`parts`, e quando
  blocca un prompt non risponde con un errore ma con zero candidati.
- Diversi gateway rispondono **200 con l'errore nel corpo**: va riconosciuto, altrimenti
  sembra una risposta vuota e si perde la ragione del guasto.

> **Nessun nome di modello è scritto nel codice**, tranne quello Anthropic, dove la famiglia
> è nota. Un catalogo scritto a mano invecchia in settimane e un id sbagliato dà un 404 che
> sembra un guasto di rete: si chiede il catalogo con `ListModelsAsync`. È la stessa regola
> già adottata per la scelta dei modelli.

**La chiave API non viene mai registrata, né messa in un messaggio d'errore, né restituita da
un metodo pubblico.** Esiste solo nell'intestazione della richiesta.

`ThoughtParser` interpreta la risposta. `ParseOne` è la via normale, perché `PromptBuilder`
manda **una richiesta per personaggio**: una risposta sola per tutto il cast farebbe
ragionare il modello su ciò che sanno tutti, ed è esattamente la cosa che il gioco non deve
permettere. `ParseMany` resta per una risposta collettiva — forma a elenco, a dizionario o
annidata — se un giorno servisse.

`ParseOne` scende una scala di ripieghi e **l'ultimo gradino non fallisce mai**: il testo
intero diventa il pensiero. Un pensiero grezzo vale piu' di un turno perso. Legge anche il
campo `sinossi`, presente solo nei turni in cui si compatta la memoria: vuoto è un caso
normale, e `FoldWithModel` ripiega da sé.

### `Core/Memory.cs` — la memoria dei personaggi

Due livelli, perché nessuno dei due basta da solo:

| Livello | Cosa tiene | Perché |
| --- | --- | --- |
| **Fatti** (`MemoryFact`) | turno, luogo, persone, esatti | reggono gli alibi: «si sono visti in biblioteca» non smonta niente, «turno 12, biblioteca, Makoto e Kyoko» sì |
| **Sinossi** | il passato remoto in prosa, a scorrimento | regge il movente, che deve restare vivo dopo venti turni |

`Render(tokenBudget)` **non sfonda mai il tetto**. Serve perché Rizzo-Flow ha `--ctx` 8192 e
non tronca nulla: oltre il limite risponde 422 e il turno si perde. `TokenBudget` stima
prudente (3.2 caratteri per token) perché sbagliare per eccesso costa qualche fatto, sbagliare
nell'altro verso costa l'intera richiesta.

Precedenza nella resa: **prima la sinossi** (è venti turni compressi, perderla perde tutto, e
le si concede al massimo metà del budget), poi i fatti dal piu' recente, a parità di turno
quello che pesa di piu'. Ciò che non entra resta fuori, non viene troncato a metà.

`FoldWithoutModel` comprime senza chiamare nessuno: gli spostamenti spariscono, gli incontri
diventano un conteggio per persona (`Kyoko ×6`), il resto entra per peso finché c'è spazio e
l'avanzo viene **dichiarato dimenticato**. Dimenticare è il comportamento giusto: un
personaggio che ricorda ogni corridoio attraversato non è credibile e non entra nel contesto.
**Le morti non vengono mai piegate via.**

#### Chi scrive la sinossi — ibrido, deciso il 2026-12-08

**La prosa la scrive il modello, la spina dorsale la tiene la madre.** Il perché sta in
`HANDOFF.md` §7; qui le quattro cose da sapere per usarla.

| | |
| --- | --- |
| `Protect(da, a, perché)` | dichiara critica una finestra di turni: i fatti dentro non si piegano **mai**. La chiama la madre quando si scopre un cadavere, via `MemoryBook.ProtectWindow`, che vale anche per le memorie create dopo |
| `FoldWithModel(sinossi, turno)` | applica la prosa del modello; se è vuota o inservibile **ripiega** su `FoldWithoutModel` e restituisce `false`. Un turno non si perde per una risposta mancata |
| `ApplySynopsis` | riporta sempre il testo entro `TokenBudget.SynopsisMaxTokens` e rifiuta ciò che è troppo breve per essere un riassunto. La garanzia sul contesto non dipende da chi scrive la prosa |
| `Render(budget, pinnedFirst: true)` | i fatti protetti davanti ai recenti: va usato in investigazione e al processo |

`NeedsFold` è falso quando non c'è niente di piegabile, anche se la memoria è sopra soglia.
Senza quella condizione una memoria fatta quasi tutta di fatti protetti chiederebbe una
sinossi al modello a ogni turno per poi non piegare nulla.

`MemoryFact.Render()` **non stampa gli id** di stanza e piano: sono per il codice, e in un
prompt sono rumore — le stanze degli studenti si chiamano `stanza-dr-thh-makoto`. Il luogo va
scritto col suo nome dentro `Text`, come fa `RecordEncounter`.

`MemoryBook` distribuisce i fatti: `Witnessed` solo ai presenti, `Private` a uno solo,
`Announce` a tutti, `RecordEncounter` genera gli incontri di una stanza.

> **È qui che vive il mistero.** Anche con una sola IA che muove l'intero cast, ogni
> personaggio deve ragionare su ciò che *lui* sa. Se tutti sapessero tutto, l'assassino
> sarebbe noto al turno dopo e non ci sarebbe nessun processo.


### La finestra dei pensieri

`ThoughtBox` sta in fondo al pannello della pianta, **fuori dallo `ScrollContainer`**: deve
restare ferma mentre si scorre il piano, altrimenti sparisce proprio quando serve. Per questo
`PlanPanel` ha dentro uno `Stack` (`PlanPanel/Stack/Scroll/Column/…`): rinominarlo rompe tre
`GetNode` in `Supervision.cs`.

I nomi dei personaggi dentro il testo vengono colorati col colore del rispettivo segnalino.
Due regole, perché la colorazione non dica bugie: si colora il **nome completo**, e il nome di
battesimo solo quando è **unico** nel cast — con due Junko in partita colorarlo indicherebbe
la persona sbagliata.

Il testo arriva da un modello, quindi passa sempre per `ThoughtBox.Escape`: una quadra aperta
nel punto sbagliato aprirebbe un tag BBCode e farebbe sparire mezza riga. Verificato in
`Scripts/Tests/ThoughtChecks.cs`, insieme al fatto che un tint quasi nero o slavato venga
portato a una luminosità leggibile **senza cambiare tinta** — la tinta è ciò che identifica
il personaggio.

### La cronaca, nella colonna di sinistra

`ThoughtHistory` sta sotto l'elenco dei piani e tiene **tutto** quello che è stato pensato e
annunciato, dal più recente. Serve perché la finestra in basso mostra un pensiero per volta, e
un turno da sedici personaggi ne produce sedici: senza l'elenco quindici scorrono via.

È un solo `RichTextLabel` e non un nodo per voce: a venti turni le voci sono trecento, e
trecento nodi ricostruiti a ogni `Refresh()` si sentono. Si riscrive solo quando il numero di
voci cambia. Il pannello si aggiunge da `Supervision._Ready()` e non dalla scena, perché va in
fondo alla colonna e `AddChild` mette in fondo.

**Le voci escono una ogni tre secondi**, non tutte insieme. Le richieste partono in parallelo
e i pensieri tornano quasi nello stesso istante: senza il freno quindici scorrevano in un
frame e a video restava solo l'ultimo. Il registro della partita si riempie comunque appena le
risposte arrivano — è `Supervision` a tenere il segno di quanto ne è già uscito
(`AdvanceChronicle`, costante `ThoughtDelay`) e a passarlo a `ThoughtHistory.Show(log, count,
cast)`. La prima voce non aspetta, e un annuncio mandato a mano salta la coda: l'ha scritto
chi guarda, in quel momento.

**I pensieri entrano nel registro man mano**, dentro il fan-out, non dopo `Task.WhenAll`:
l'ordine diventa quello in cui hanno risposto invece dell'ordine del cast, e va bene così —
l'alternativa era un elenco fermo per tutto il giro delle richieste. Ci scrivono quindi i
thread delle richieste mentre la schermata lo scorre a ogni frame, e per questo
`GameSession.ThoughtLog` **non è una lista**: è un vettore immutabile ripubblicato a ogni
aggiunta sotto lock. Una `List<T>` letta durante un `Add` restituisce una casella ancora vuota
o un vettore già sostituito. Verificato in `LoopChecks.CheckRegistroVivo`, che fa aspettare il
primo che risponde: se la scrittura tornasse a fine fase, dal suo punto di vista il registro
resterebbe fermo all'annuncio d'apertura.

### Le battute: cosa si dicono, non solo cosa pensano

Quando Rizzo decide che due parlano, nella cronaca finiscono **le loro parole**, una riga per
voce e una volta sola per coppia (A che parla con B e B che parla con A sono lo stesso
scambio). A video si distinguono da un pensiero: fra virgolette, in corsivo, con una freccia
verso chi le ha sentite. Un pensiero lo sa solo chi l'ha pensato; una battuta l'ha sentita
anche l'altro, ed è da lì che nascono i sospetti.

La battuta arriva **col pensiero, nella stessa risposta** (campo `battuta`, chiesto solo
quando nella stanza c'è qualcun altro). Non è un'ottimizzazione: chi parla con chi lo decide
Rizzo *dopo* i pensieri, e generare il dialogo a decisioni prese vorrebbe dire ricaricare il
modello narrativo quando la scheda è già di Rizzo — che su una macchina sola lo sfratta dalla
VRAM e non si rimedia senza riavviarlo (vedi `docs/03`).

Il prezzo è scritto nel codice come `shortcut:`: **non è un botta e risposta vero.** Sono le
due battute che ciascuno aveva in bocca, affiancate; nessuno dei due ha sentito l'altro prima
di parlare. Per un dialogo vero serve una seconda chiamata al modello dopo le decisioni, e
quella la si potrà fare quando le due inferenze non si contenderanno la stessa scheda.

**Una battuta per turno a testa.** Chi parla con uno mentre un altro parla con lui finisce
in due conversazioni, ma di battuta ne ha scritta una sola: a video la ripeterebbe parola per
parola a due righe di distanza, e sembrerebbe un disco rotto invece di una persona. La
seconda conversazione mostra allora solo la riga dell'altro.

Le parole dell'altro restano nella memoria di ciascuno (`FactKind.Conversazione`, troncate a
180 caratteri perché la memoria entra nel prompt con un budget fisso): una conversazione che
non lascia niente non cambia i sospetti di nessuno. Tutto in `LoopChecks.CheckBattute` e
`ThoughtChecks.CheckCronaca`.

### Chi si pianta in una stanza

Rizzo ha un bias documentato verso l'inazione: su tre run di prova, 29 azioni su 48 erano
«non fa niente di particolare». Tre leve, tutte piccole:

- `RizzoTurn.MaxStillTurns` è **2** (era 3): dopo due turni senza far niente, `resta`,
  `appostati` **e `perquisisci`** spariscono dalle opzioni offerte. Frugare sembra un'azione
  e non lo è: in esplorazione non c'è ancora niente da trovare (punto 7), quindi alla terza
  volta nella stessa stanza è solo un modo di non decidere. In investigazione resta, perché
  lì è il mestiere. Se non avanza nient'altro — stanza senza uscite, nessuno presente — le
  tre tornano: una lista vuota non è una scelta.
- Il contatore conta i turni **senza far niente**, non quelli senza muoversi: parlare e
  seguire qualcuno lo azzerano. Altrimenti stringere la vite caccerebbe dalla stanza proprio
  i due che hanno appena attaccato discorso (`LoopChecks.CheckStillTurns`).
- Il prompt chiede esplicitamente di muoversi quando non c'è una ragione per restare, e
  `resta` nel vocabolario è descritto per quello che è: il ripiego di chi non ha idee.

Quanto basti si vede solo correndo. Misurato su una partita da 15, ciascuno nella propria
camera:

| Turno | si muovono | parlano | fermi |
|-------|-----------|---------|-------|
| 1 | 1 | 0 | 14 |
| 2 | 1 | 0 | 14 |
| 3 | **15** | 0 | 0 |
| 4 | — | **6** (3 scambi) | — |

Al turno 1 e 2 non morde niente: il contatore parte da zero e le opzioni ferme sono ancora
tutte sul tavolo. Al terzo spariscono e si muovono tutti. **Si muovono tutti insieme**, ed è
un artefatto della partenza simmetrica — quindici persone identicamente ferme da due turni —
che si scioglie da sé al turno dopo, quando dal corridoio le uscite sono tante e qualcuno si
ferma a parlare. Se un giorno desse fastidio, la cura è una soglia leggermente diversa per
personaggio, non una leva in più.

### Monokuma, e gli annunci a tutti

Il preside non è un partecipante: non ha una stanza, non pensa, non decide. Sta in
`Core/Monokuma.cs` — discorso d'apertura, ritratto, e il fatto come se lo ricorda chi lo
ascolta — e nella cronaca compare come voce con `Who == null`.

`GameSession.Announce(testo)` manda un messaggio a **tutti i vivi insieme**: finisce a video
nella cronaca e nella memoria di ciascuno, nello stesso turno. È l'unico modo che ha la
partita di parlare a tutti — le regole d'apertura, un movente, un cadavere trovato. Due cose
non ovvie:

- **I morti non ricevono niente.** Un morto che ricorda un annuncio successivo alla propria
  morte si ritrova al processo un alibi che nessuno gli ha dato, e l'errore non si vede da
  nessuna parte. Controllato in `LoopChecks.CheckAnnuncio`.
- **Gli annunci non si dimenticano** (`FactKind.Annuncio` e `FactKind.Regola` sono protetti da
  `IsPinned`, come le morti). Sono pochi e sono quelli che fanno muovere la storia: un movente
  scordato è un movente che non morde. Le regole d'apertura in particolare **sono** il movente:
  finché nessuno sa che da lì si esce uccidendo, la simulazione gira a vuoto per sempre senza
  che si veda nessun errore.

Dalla schermata si manda un annuncio col pulsante **Annuncio** in alto: un riquadro, si
scrive, «Manda a tutti». Il pulsante è **spento mentre il turno gira**, e non per educazione:
`Announce` scrive nelle stesse memorie che in quel momento stanno leggendo i thread delle
richieste, e scriverci sopra mentre qualcuno le scorre fa saltare il turno — o peggio lo fa
continuare con un ricordo a metà. In `SendAnnounce` c'è la seconda guardia, per il riquadro
rimasto aperto.

Il ritratto si carica con `ResourceLoader` se il PNG è già importato, altrimenti leggendo il
file: un'immagine appena copiata nel progetto non è ancora una risorsa, e `ResourceLoader` da
sola darebbe un riquadro senza faccia. Vale solo per i ritratti fuori dai pacchetti.

### `Core/PromptBuilder.cs` — il prompt verso il modello cloud

**Un personaggio per richiesta.** Il builder non interroga né la mappa né la sessione: riceve
un `TurnContext` che la madre ha composto, e basta. Non è stile, è sicurezza — ciò che finisce
nel prompt è esattamente ciò che la madre ha deciso di far vedere a *quel* personaggio, e
l'asimmetria di informazione non si rompe per distrazione.

```csharp
var ctx = new TurnContext { Self = def, Phase = ..., RoomName = stanza.Name, ... };
var req = PromptBuilder.Build(memoria.For(def.Id), ctx);   // -> LlmRequest
var thought = ThoughtParser.ParseOne(risultato.Text, def.Id);
if (ctx.NeedsSynopsis) memoria.For(def.Id).FoldWithModel(thought.Sinossi, ctx.Turn);
```

Il prompt di sistema è identico per tutto il cast nello stesso turno (regole + vocabolario
della fase + schema JSON); quello utente è il personaggio, la sua memoria e la situazione, in
quest'ordine perché è l'ordine in cui serve leggerlo.

**Due righe del prompt sono misurate, non scritte a gusto**, e togliendole il gioco si ferma:

- «il pensiero deve contenere un'**INTENZIONE CONCRETA**» — con un pensiero vago l'azione
  `resta` vince con p = 0.799; con un'intenzione precisa `perquisisci` vince con p = 0.83 e
  `resta` esce dai primi tre. Un prompt che lascia il modello nel vago produce un cast immobile.
- «dì cosa ti spinge **ADESSO**» — `forza_motivo` crolla da 0.735 a 0.116 solo cambiando il
  pensiero, a parità di backstory. Se il movente non torna vivo a ogni turno, nessuno ucciderà
  mai e non c'è partita.

`uccidi` **non è nel vocabolario**, in nessuna fase: chiederlo a un modello dà p = 0.0006.
L'omicidio lo decide la policy della madre (punto 6). Il personaggio esprime ostilità a
parole, e la formula fa il resto.

Altri punti fissi: le affordance arrivano **in parole** («coltelli o lame affilate»), non come
bandiere; il nome vero di chi è travestito compare **solo** nel suo prompt; `RoomNotes` è la
cucitura verso le prove (punto 7), che potrà riempirla senza cambiare la forma del prompt.

Verificato in `Scripts/Tests/PromptChecks.cs`, che controlla isolamento fra personaggi,
travestimenti, vocabolario per fase, budget, e — sulla **planimetria vera**, non su stanze
inventate dal test — che nessun id della mappa scivoli nel prompt.

**L'ora del giorno.** La partita comincia alle 12:00 e ogni turno è un'ora
(`GameSession.StartHour`, `ClockHour = (12 + Turn - 1) % 24`). `TurnContext.ClockHour` finisce
nel prompt come «Sono le 22:00», seguito da «un turno è un'ora di gioco: la giornata continua,
non ricomincia da capo». Senza, il modello leggeva «turno» come «giorno» e si svegliava ogni
volta. Alle 22:00 e alle 07:00 `GameSession.AnnounceClock()` manda il discorso del preside
**prima** dei pensieri: è un annuncio normale, quindi entra nella memoria, nella cronaca e a
video col ritratto (verificato in `LoopChecks.CheckOrario`).

La stessa ora si vede nella barra della supervisione, accanto a capitolo e turno
(`ORARIO 13:00`): `Supervision.RefreshTopBar` legge `GameSession.ClockHour`, quindi si
aggiorna a ogni turno senza nessun timer.

### `Core/TurnLoop.cs` + `Core/RizzoTurn.cs` — il loop dei turni

Un turno ha **tre stadi**, e l'ordine non è un dettaglio.

1. **I pensieri, tutti insieme** (`Task.WhenAll`). Ogni personaggio ha la sua richiesta al
   modello: un personaggio non vede il prompt di un altro, quindi non può trapelare niente.
   Chi fallisce tiene il pensiero del turno prima e va avanti — un modello irraggiungibile
   non ferma la partita.
2. **Le decisioni, una per volta.** Rizzo-Flow serializza comunque le richieste: mandarle
   in parallelo non guadagna niente e rende i tempi illeggibili.
3. **L'applicazione, in blocco.** Gli spostamenti si applicano tutti alla fine del turno,
   non mano a mano: altrimenti chi viene deciso per primo vedrebbe una stanza diversa da
   chi viene deciso per ultimo, e l'ordine della lista diventerebbe una regola di gioco.

`RizzoTurn` costruisce lo stato e le domande; `TurnLoop.Interpret` legge le risposte e
`TurnLoop.Apply` le mette in pratica. Fra le due c'è la regola di chi **segue** qualcuno:
chi segue eredita la destinazione del seguito, e poiché si applica tutto alla fine, la
eredita davvero anche se il seguito è stato deciso dopo di lui.

Due vincoli del server, scoperti solo facendolo girare davvero (vedi §Trappole):

- l'id di un'opzione deve rispettare `^[a-zA-Z0-9][a-zA-Z0-9_-]{0,63}$` — da cui
  `RoomRef.SafeOptionId`;
- una `choice` vuole **almeno due opzioni**. Quando ce n'è una sola la domanda non si pone
  e la scelta obbligata la applica la madre: dalla propria camera si esce solo nel
  corridoio, e non è un caso limite, è il primo turno di ogni partita.

### `Core/RizzoClient.cs`

```csharp
using var rizzo = new RizzoClient();                 // 127.0.0.1:8017

var domande = new List<RizzoQuestion> {
    new ScoreQuestion   { Id = "qualita_occasione", Instructions = "...", Levels = [...] },
    new BooleanQuestion { Id = "porta_chiusa", Instructions = "...",
                          TrueDescription = "...", FalseDescription = "..." },
    new ChoiceQuestion  { Id = "azione", Instructions = "...", Options = [...],
                          AllowAbstain = false }.Shuffled(rng),
};

var d = await rizzo.AskAsync(stato, domande);
double occasione = d["qualita_occasione"]!.NormalizedOr(0.5);
string? azione   = d["azione"]!.Sample(rng);          // si campiona, non si prende l'argmax
```

Quattro cose che il client impone da sé, perché violarle è un anti-pattern documentato:

| | |
| --- | --- |
| **`mode: "shared"` sempre** | un solo prefill dello stato per tutte le domande della richiesta |
| **Serializzazione interna** | un `SemaphoreSlim(1,1)`: anche un chiamante distratto non apre N richieste insieme |
| **Guardie sul blocco** | blocco vuoto, oltre 64 domande, id duplicati → eccezione prima di partire |
| **Astensioni `null`** | `NormalizedScore` è `double?`: un sensore astenuto non è uno zero |

Quell'ultimo punto è il motivo per cui il progetto è in C#. `insufficient_evidence` su
`ostilita_rin` significa «nello stato non c'è nulla su Rin», non «non la odia»: trattarlo
come zero falserebbe la formula dell'intento. Il compilatore costringe a scegliere un
ripiego esplicito con `NormalizedOr(x)`.

`AllowAbstain` emette `policy` **solo quando è falso**: il default del server è già
"astensione permessa" (verificato nel banco di prova) e un campo superfluo rischia un 422.

Il 422 ha un messaggio dedicato, perché è l'errore che si incontrerà davvero: oltre gli
8192 token **nulla viene troncato**, la richiesta viene rifiutata intera.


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

**Cambiare la mappa** — `MapData.BuildFloors()`. Ogni stanza ha `X, Y, W, H` in celle:
spostarne una vuol dire cambiare quelle, e `MapChecks.CheckGeometry` rifiuta la partita se
due stanze si accavallano, se una esce dalla griglia, o se si può passare fra due stanze
che non condividono un muro. Una
stanza nuova va aggiunta al piano giusto, con `ParentId` se è annidata: `MapChecks` rifiuta
le stanze orfane, i collegamenti a senso unico e i vicoli ciechi. `Cols`/`Rows` sono l'impronta nella
griglia a 6 unità.

**Cambiare cosa sa e cosa vede un personaggio** — `TurnContext`, che compone la madre. Il
`PromptBuilder` non va a cercarsi niente da sé: se una cosa non è nel contesto, il
personaggio non la sa. Il testo delle regole e il vocabolario delle azioni stanno in
`PromptBuilder.SystemPrompt` e `Vocabulary`, e due di quelle righe sono misurate — vedi la
sezione del builder prima di toccarle.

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
