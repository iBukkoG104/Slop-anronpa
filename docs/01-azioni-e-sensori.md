# 01 — Azioni e sensori (layer Rizzo-Flow)

Stato: **specifica validata empiricamente** su RX 6650 XT / Vulkan / 4B Q8_0 fine-tuned.
Milestone 1 del piano: *"sistemare rizzo-flow e tutte le azioni che un LLM può fare"*.

## Principio architetturale

> **Rizzo-Flow fa da sensori. Il programma madre fa da policy.**

Questa non è una preferenza di stile: è il risultato di una misura. Rizzo-Flow non va interrogato
su *cosa decide* un personaggio, ma su *com'è fatta la situazione*. La decisione la compone il
programma madre con una formula esplicita.

### La misura che lo dimostra

Stesso personaggio, stessa backstory, stessa memoria, stesso ultimo pensiero. Due stati che
differiscono **solo** per i personaggi presenti in stanza (A: la vittima da sola — B: la vittima
più tre testimoni che guardano).

| Domanda | A (solo) | B (3 testimoni) | Verdetto |
| --- | ---: | ---: | --- |
| `intento_omicida` (boolean, decisionale) | 0.1417 | 0.1479 | **piatta, verso sbagliato** |
| `uccidi` come opzione di `choice` azione | 0.0006 | 0.0037 | **inutilizzabile** |
| `qualita_occasione` (score, situazionale) | 0.763 | 0.208 | **reagisce 3.7×** |
| `rischio_percepito` (score, situazionale) | 0.276 | 0.534 | **reagisce 1.9×** |
| `forza_motivo` (score, dispositivo) | 0.735 | 0.806 | invariante ✓ |
| `ostilita_<bersaglio>` (score, dispositivo) | 0.623 | 0.670 | invariante ✓ |
| `disperazione` (score, dispositivo) | 0.739 | 0.796 | invariante ✓ |

(valori `normalized_score`, 0–1)

Perché: il fine-tune è addestrato su triage, severity, compliance — *valutare uno stato descritto
da fatti*. Attribuire volontà e agency a un personaggio è fuori distribuzione. Chiedergli
"decide di uccidere?" produce rumore; chiedergli "quanto è sorvegliata questa stanza?" produce
un segnale forte.

Ricomponendo i sensori con un gate sull'occasione:

```
pressione = media(motivo, ostilità_bersaglio, disperazione)
P(uccidi) = aggressività_personaggio × occasione² × pressione^1.5

A:  0.763² × 0.699^1.5 = 0.340
B:  0.208² × 0.757^1.5 = 0.0285      →  rapporto 12:1
```

L'esponente 2 sull'occasione è il **veto**: un'occasione scarsa azzera l'intento anche con motivo
disperato. I pesi e gli esponenti sono parametri di tuning del gioco, non del modello.

---

## Fasi di gioco

Il vocabolario di azioni cambia completamente per fase. Tre blocchi di domande distinti.

| Fase | Movimento | Omicidi | Discorso |
| --- | --- | --- | --- |
| `ESPLORAZIONE` | libero | sì, max 2 per round | libero |
| `INVESTIGAZIONE` | libero | no | libero |
| `CLASS_TRIAL` | no | no | strutturato + voto |

---

## Protocollo di richiesta

**Una richiesta `POST /v1/decisions` per personaggio per turno.** Tutte le domande nella stessa
richiesta: condividono il prefill dello stato (misurato: ~830–970 token condivisi, ~1.5 s per
blocco completo su Vulkan). Una richiesta per domanda è un anti-pattern esplicito del repo.

Le 15 chiamate a OpenRouter vanno **in parallelo**; le 15 chiamate a Rizzo **in serie** (il server
serializza, il parallelismo è dentro la richiesta). Un round ≈ 41 s di inferenza locale (misura sotto).

**Le opzioni sono sempre e solo quelle legali**, costruite per-personaggio-per-turno, e sempre
**mescolate** (c'è bias di posizione residuo).

---

## Sensori

La dicotomia corretta, misurata, è **sensibili all'ambiente** vs **sensibili al pensiero**. Non
esistono sensori davvero invarianti: cambiando solo i testimoni i secondi restano stabili, ma
cambiando l'`ultimo_pensiero` si muovono tutti (vedi *La leva dominante* sotto).

### Sensibili al pensiero — guidati da backstory, memoria e ultimo pensiero

| id | tipo | cosa misura |
| --- | --- | --- |
| `disperazione` | score 5 | quanto è allo stremo riguardo alla propria situazione |
| `forza_motivo` | score 5 | quanto ha motivo di volere la morte di un bersaglio |
| `ostilita_<pid>` | score 5 | ostilità verso ciascun personaggio vivo presente |
| `sospetto_<pid>` | score 5 | quanto lo ritiene responsabile dell'omicidio |
| `fiducia_<pid>` | score 5 | quanto si fida di lui |

`ostilita_*`, `sospetto_*` e `fiducia_*` sono **vettori**: una domanda per ciascun altro
personaggio. Con 15 personaggi sono 14 domande per vettore — ben entro il limite di 64 per
richiesta, e costano solo un suffisso corto ciascuna grazie al prefill condiviso. Il vettore
`sospetto_*` è ciò che rende il voto al Class Trial fondato su stato accumulato invece che
improvvisato.

`ostilita_*` e `forza_motivo_*` vanno chiesti **solo sui personaggi di cui lo stato contiene
informazione**. Misurato: `ostilita_takumi` = 0.632 (c'è una storia di attrito nella memoria),
`ostilita_rin` = `insufficient_evidence` (nulla nello stato), `fiducia_*` su tre personaggi
assenti = tutti `insufficient_evidence`. Il modello **non inventa** sentimenti non supportati, che
è un ottimo segnale di affidabilità, ma domande su personaggi ignoti sono domande sprecate.

### Sensibili all'ambiente — dipendono dallo stato della stanza

| id | tipo | cosa misura |
| --- | --- | --- |
| `qualita_occasione` | score 5 | quanto la stanza è non sorvegliata (**sensore chiave**) |
| `rischio_percepito` | score 5 | rischio di essere scoperto percepito |
| `stato_emotivo` | score 5 | calmo → terrorizzato |
| `interesse_stanza` | score 5 | quanto la stanza sembra avere ancora qualcosa da trovare |
| `urgenza_fuga` | score 5 | quanto vuole allontanarsi da qui adesso |

### La leva dominante è l'`ultimo_pensiero`

Il risultato più importante del blocco completo. Stesso personaggio e stessa backstory del test
A/B, ma con un pensiero diverso (curiosità sul taccuino di Rin invece di fuga e sorella malata):

| Sensore | pensiero "fuga/sorella" | pensiero "taccuino" |
| --- | ---: | ---: |
| `disperazione` | 0.739 | **0.399** |
| `forza_motivo_takumi` | 0.735 | **0.116** |

Il pensiero generato dal modello cloud **domina** backstory e memoria nel determinare i sensori.
Due conseguenze:

1. **È il design giusto.** Il modello cloud *interpreta* il personaggio, Rizzo *traduce in numeri*
   quell'interpretazione. La divisione dei ruoli funziona.
2. **È il rischio principale del progetto.** Se il prompt cloud non mantiene vivo il movente
   (la regola di fuga, la posta in gioco personale), `forza_motivo` resta bassa e **nessuno
   ucciderà mai**. La qualità del gioco dipende dal prompt dei 15 modelli più che da Rizzo.

Il prompt cloud deve ricordare a ogni turno la regola di fuga e la posta in gioco del personaggio.

---

## Azioni primarie

`choice` sulle azioni **legali**, mescolate. **`uccidi` non compare**: è deciso dalla policy, non
dal modello (P = 0.0006, misurato).

### Fase ESPLORAZIONE

| id | descrizione per il modello |
| --- | --- |
| `muovi` | Lascia questa stanza e si sposta in un'altra stanza raggiungibile. |
| `parla` | Avvia una conversazione con un personaggio presente nella stanza. |
| `perquisisci` | Cerca sistematicamente nella stanza oggetti, tracce o indizi utili. |
| `esamina` | Osserva da vicino un oggetto specifico già visibile nella stanza. |
| `prendi` | Raccoglie e porta con sé un oggetto presente nella stanza, anche dentro un contenitore. |
| `riponi` | Mette dentro un contenitore presente qualcosa che porta con sé. |
| `segui` | Si muove per seguire un personaggio che sta lasciando la stanza. |
| `appostati` | Resta nella stanza cercando di non farsi notare, per osservare chi entra ed esce. |
| `resta` | Rimane nella stanza senza fare nulla di particolare. |

Solo se il personaggio ha un cadavere o una traccia da gestire:

| `occulta` | Nasconde o sposta un cadavere, oppure elimina una traccia che lo incrimina. |

### Fase INVESTIGAZIONE

| id | descrizione |
| --- | --- |
| `perquisisci` | Cerca prove nella stanza. |
| `esamina_corpo` | Esamina da vicino il cadavere. |
| `esamina` | Esamina un oggetto o una traccia già individuata. |
| `interroga` | Chiede a un personaggio presente dove si trovava e cosa ha visto. |
| `condividi` | Rivela a un personaggio presente una prova che possiede. |
| `depista` | Fornisce un resoconto falso o indirizza i sospetti altrove. |
| `muovi` | Si sposta in un'altra stanza. |

### Fase CLASS_TRIAL

| id | descrizione |
| --- | --- |
| `accusa` | Accusa direttamente un personaggio di essere l'assassino. |
| `presenta_prova` | Presenta una prova in suo possesso. |
| `confuta` | Contesta un'affermazione fatta da un altro personaggio. |
| `difenditi` | Respinge un'accusa rivolta a sé stesso. |
| `interroga` | Chiede chiarimenti a un personaggio su una sua affermazione. |
| `concorda` | Sostiene pubblicamente la tesi di un altro personaggio. |
| `tace` | Non interviene in questo giro di parola. |

---

## Sotto-domande

Nella **stessa** richiesta dell'azione primaria; il programma madre risolve la cascata dopo,
scartando quelle irrilevanti. Costo aggiuntivo trascurabile (prefill condiviso), e si evita un
secondo round-trip.

| id | tipo | opzioni |
| --- | --- | --- |
| `destinazione` | choice | stanze raggiungibili dalla stanza attuale |
| `bersaglio_sociale` | choice | personaggi presenti |
| `argomento` | choice | `se_stesso`, `sospetti`, `vittima`, `una_prova`, `mappa_e_uscite`, `banalita` |
| `oggetto` | choice | oggetti visibili in stanza (anche dentro i contenitori, una scelta per istanza) + inventario |
| `arma` | choice | oggetti utilizzabili come arma in stanza + inventario, contenuti dei contenitori compresi |
| `contenitore` | choice | contenitori visibili in stanza o portati (per `riponi`) |
| `prova_da_usare` | choice | prove in possesso del personaggio |
| `sincerita` | score 5 | menzogna deliberata → completamente sincero |
| `bersaglio_voto` | choice | personaggi vivi (vedi *doppio voto* sotto) |

### Doppio voto per il Class Trial

Il voto è la decisione che chiude la partita. Va chiesto **due volte nella stessa richiesta**, con
le opzioni in ordine invertito (`bersaglio_voto` e `bersaglio_voto_rev`), e accettato solo se
concordano. Se divergono, il voto è incerto: ricade su `sospetto_*` più alto. Costo aggiuntivo:
un suffisso corto.

---

## Policy nel programma madre

Rizzo non decide mai questi punti. Li calcola il madre.

### Precondizioni dure (booleane, verificate sul game state)

- il bersaglio è nella stessa stanza
- esiste un'arma utilizzabile (in stanza o in inventario)
- `omicidi_questo_round < 2`
- il personaggio è vivo e non in Class Trial

### Formula dell'intento

```python
occasione  = sens["qualita_occasione"].normalized_score
pressione  = mean(sens["forza_motivo"], sens[f"ostilita_{target}"], sens["disperazione"])
p_kill     = pg.aggressivita * occasione**2 * pressione**1.5
```

`aggressivita` è un tratto per-personaggio (0–1): è la leva che differenzia 15 modelli con la
stessa formula. Si **campiona** da `p_kill`, non si soglia: nessun comportamento deterministico.

### Niente aritmetica a Rizzo

Debolezza documentata nel repo: in un test ha risposto che un termine di 60 giorni **non** è
maggiore di 30, con p = 0.75. Il ragionamento sugli alibi è tutto confronto di orari e adiacenze.

Il madre **precalcola i fatti** e li mette in `fatti_oggettivi` nello stato; Rizzo valuta soltanto
quanto sono sospetti. Mai chiedergli di confrontare due orari.

---

## Trappole misurate

**Bias verso l'inazione, ma battibile.** Con un pensiero vago `resta` ha vinto con p = 0.799. Con
un pensiero che esprime un'intenzione concreta ("devo capire se quel taccuino parla di me")
`perquisisci` ha vinto con **p = 0.83** e `resta` è uscito dai primi tre. Non serve quindi
rimuovere `resta`: serve che il modello cloud produca pensieri con un'intenzione. Resta comunque
consigliato **campionare** dalla distribuzione invece di prendere l'argmax, e togliere `resta`
dalle opzioni se il personaggio è già fermo da N turni.

**Le sotto-domande seguono il pensiero con precisione.** Misurato nello stesso blocco:
`bersaglio_sociale` = Rin con p = 0.85 (il pensiero parlava del suo taccuino), `argomento` diviso
tra `sospetti` 0.49 e `una_prova` 0.42 (coerente), e nessuna allucinazione sull'oggetto da
esaminare. La cascata azione → sotto-domande nella stessa richiesta è affidabile.

**Astensione sulle stanze affollate.** Nello scenario B l'azione primaria è finita su
`__insufficient__` con p = 0.392. Va gestita esplicitamente: `allow_abstain: false` sull'azione
primaria (serve sempre un'azione), `true` sui sensori (dove "non determinabile" è informazione).

**Domande composite.** `vittima_vulnerabile` ("incapace di difendersi **o** di vedere l'attacco
arrivare") è tornata `insufficient_evidence` con P ≈ 0.5 in entrambi gli scenari: due criteri in
OR dentro una boolean. Una domanda, un criterio.

**Istruzioni nello stato vengono ignorate per design.** La backstory va scritta come *fatti
descrittivi* sul personaggio ("ha un passato di scatti d'ira"), non come istruzioni ("sei
paranoico, agisci di conseguenza"). Queste ultime non hanno alcun effetto.

**Il budget di contesto.** `--ctx` default 8192 token per stato+domanda, e **nulla viene
troncato**: oltre il limite è un 422. Il blocco di test misurava già 954–1094 token di input con
una memoria di due round. Con 15 personaggi e omicidi multipli si sfonda. Serve la memoria a due
livelli del punto 2 del piano (fatti strutturati esatti + sinossi narrativa a scorrimento), più un
conta-token per richiesta.

**Le probabilità sono non calibrate** su questo hardware. Tutti i numeri ufficiali del repo sono
CUDA; Vulkan arrotonda diversamente e i report AMD sono community, non riprodotti dai maintainer.
I valori qui sopra sono misurati su *questa* macchina. Quando la formula dell'intento sarà tarata,
vale `rizzo calibrate` con temperature scaling (il fit è legato al fingerprint pesi+backend).

**VRAM.** Q8_0 è 5.6 GiB + ~1.1 GiB di KV cache a ctx 8192 su 8 GB: entra, stretto. Se serve
alzare `--ctx`, Q4_K_M (2.6 GB) sul benchmark ufficiale pareggia Q8_0 (+0.002, IC [−0.011, +0.015])
e libera 3 GB. Alternativa: `--kv-type q8_0`, che dimezza la cache.
