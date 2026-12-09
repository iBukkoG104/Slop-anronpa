# Il modello locale che muove i personaggi

> Misurato l'8 e il 9 dicembre 2026 su questa macchina: Radeon RX 6650 XT (8 GiB), Ollama su
> ROCm, Rizzo-Flow acceso su Vulkan. Tutti i tempi qui sotto sono su quella scheda, con
> Rizzo in memoria: una scheda libera è un'altra storia.

## Cosa gira, e perché proprio quello

`slopanronpa:9b`, creato in locale a partire da **qwen3.5:9b**. Il Modelfile è
[`tools/Modelfile`](../tools/Modelfile), e si ricrea con:

```sh
ollama pull qwen3.5:9b
ollama create slopanronpa:9b -f tools/Modelfile
```

Il vincolo che decide tutto è la **VRAM**: la scheda è una 6650 XT da 8 GiB e Rizzo-Flow ne
occupa ~5,6 GiB quando è residente. Il 9 B (5,7 GiB in VRAM) ci sta **da solo** — `ollama ps`
dice `100% GPU` — ma insieme a Rizzo non ci sta, quindi mentre i personaggi pensano Ollama
sfratta Rizzo. Il loop lo sa già: finiti i pensieri scarica il modello locale con
`keep_alive: 0` prima delle decisioni (vedi sotto). Quello che non entra nemmeno da solo
resta fuori: `gemma4:12b` su questa macchina non ha risposto affatto.

| modello | risposta (a caldo) | JSON valido | note |
| --- | --- | --- | --- |
| `lfm3` 1,7 B | mai, a 1024 token | no | spendeva tutto il budget a ragionare |
| `qwen2.5:3b` | 0,5–3,7 s | sempre | italiano corretto ma pensieri piatti: «Non so cosa fare» |
| `qwen3.5:4b` | 23–42 s | no | ragiona fino al tetto |
| `qwen3.5:4b` + ragionamento spento | 1,5–2 s | sempre | `slopanronpa:4b`: giusto ma generico («vado al corridoio») |
| `granite4.2:8b` + ragionamento spento | 4,7 s | sempre | verboso e piatto, scartato |
| `qwen3.5:9b` + ragionamento spento | **1,5–2 s** | **sempre** | è questo: aggancia lo stato del personaggio |
| `gemma4:12b` | — | — | non entra in VRAM accanto a Rizzo |

Confronto sul prompt vero del gioco (stesso personaggio, stesso stato): il 4 B scriveva
«Devo trovare qualcuno con cui parlare prima che passi il primo minuto, altrimenti rischio
di sentirmi solo»; il 9 B «Devo capire subito se qualcuno mi odia già da adesso o se c'è
qualcosa nell'arredo che non ho notato, perché l'ottimismo non serve se la porta è già una
tomba». Su quattro personaggi diversi il 9 B è sempre specifico, il 4 B no; il JSON e i
tempi sono identici.

## I due aggiustamenti, e perché servono tutti e due

**Il ragionamento si spegne.** Quasi tutti i modelli piccoli usciti di recente ragionano
prima di rispondere, e ragionando finiscono i token: la risposta non arriva mai. Non è un
difetto del modello, è un budget. Si spegne con `reasoning_effort: "none"` nella richiesta,
che Ollama traduce in `think: false`; il gioco lo manda da sé sui provider locali, vedi
`LlmProviderConfig.ReasoningEffort`. Sullo stesso prompt: 23–42 s senza risposta contro
1,5–2 s con una risposta pulita.

**La finestra si allarga.** Ollama parte da `num_ctx` 4096 e un prompt di personaggio
arriva a ~2500 token, più 1500 di memoria, più la risposta. A 4096 Ollama **tronca in
silenzio dall'inizio**, cioè butta via proprio le regole del prompt di sistema: il modello
non sbaglia, non le ha mai lette. `num_ctx` non si può passare dall'endpoint compatibile
OpenAI, e per questo esiste il Modelfile.

## Quanto costa un turno

Tre turni veri, 16 personaggi di Trigger Happy Havoc, Capitolo 1:

| turno | pensieri | decisioni |
| --- | --- | --- |
| 1 | 27,5 s | 112,3 s |
| 2 | 36,8 s | 121,6 s |
| 3 | 36,6 s | 129,6 s |

Cioè **~2,5 minuti a turno**, di cui tre quarti sono Rizzo. I pensieri crescono col turno
perché cresce la memoria nel prompt; le decisioni crescono perché cresce lo stato. Numeri
misurati col 4 B: col 9 B i pensieri restano 1,5–2 s l'uno (misurato sul prompt vero), le
decisioni sono Rizzo e non cambiano.

## La scheda è una sola, e i due modelli se la contendono

Il guaio da conoscere su questa macchina: quando Ollama prende la VRAM, **i pesi di Rizzo
vengono sfrattati** e finiscono nella RAM di sistema. Si vede con `rocm-smi`: la scheda
scende al 16% mentre Rizzo sta lavorando. Misurato con il 9 B residente (5,7 GiB): la sonda
di Rizzo passa da **0,93 s a 2,59 s**; senza Ollama torna sotto il secondo.

Per questo il loop, finiti i pensieri e prima delle decisioni, chiede al server locale di
restituire la memoria (`LlmProvider.ReleaseAsync` → `keep_alive: 0` su Ollama). Costa ~2 s
di ricarica al turno dopo e vale un ordine di grandezza sulle decisioni.

Se Rizzo è già stato sfrattato in una sessione precedente, va **riavviato** per tornare
veloce: il gioco può prevenire lo sfratto, non annullarlo.
