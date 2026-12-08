# Il modello locale che muove i personaggi

> Misurato il 2026-12-08 su questa macchina: Radeon RX 6650 XT (8 GiB), Ollama su ROCm,
> Rizzo-Flow già acceso su Vulkan. Tutti i tempi qui sotto sono su quella scheda, con
> Rizzo in memoria: una scheda libera è un'altra storia.

## Cosa gira, e perché proprio quello

`slopanronpa:4b`, creato in locale a partire da **qwen3.5:4b**. Il Modelfile è
[`tools/Modelfile`](../tools/Modelfile), e si ricrea con:

```sh
ollama create slopanronpa:4b -f tools/Modelfile
```

Il vincolo che decide tutto è la **VRAM**: Rizzo-Flow ne occupa ~5,6 GiB degli 8, quindi al
modello narrativo ne restano poco più di 2. Qualunque cosa sopra i 4 B di parametri non
entra, e quando non entra Ollama la spezza sulla CPU: `gemma4:12b` su questa macchina non
ha risposto affatto.

| modello | risposta | JSON valido | note |
| --- | --- | --- | --- |
| `lfm3` 1,7 B | mai, a 1024 token | no | spendeva tutto il budget a ragionare |
| `qwen2.5:3b` | 0,5–3,7 s | sempre | italiano corretto ma pensieri piatti: «Non so cosa fare» |
| `qwen3.5:4b` | 23–42 s | no | ragiona fino al tetto |
| `qwen3.5:4b` + ragionamento spento | **1,5–2 s** | **sempre** | è questo, con la finestra allargata |
| `gemma4:12b` | — | — | non entra in VRAM accanto a Rizzo |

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
perché cresce la memoria nel prompt; le decisioni crescono perché cresce lo stato.

## La scheda è una sola, e i due modelli se la contendono

Il guaio da conoscere su questa macchina: quando Ollama prende i suoi 3,4 GiB, **i pesi di
Rizzo vengono sfrattati dalla VRAM** e finiscono nella RAM di sistema. Si vede con
`rocm-smi`: la scheda scende al 16% mentre Rizzo sta lavorando. Una decisione passa da meno
di un secondo a 7–20 s, e **non torna indietro da sola**: una volta sfrattato, Rizzo resta
lento finché non lo si riavvia.

Per questo il loop, finiti i pensieri e prima delle decisioni, chiede al server locale di
restituire la memoria (`LlmProvider.ReleaseAsync` → `keep_alive: 0` su Ollama). Costa ~2 s
di ricarica al turno dopo e vale un ordine di grandezza sulle decisioni.

Se Rizzo è già stato sfrattato in una sessione precedente, va **riavviato** per tornare
veloce: il gioco può prevenire lo sfratto, non annullarlo.
