# probe — banco di prova del layer Rizzo-Flow

Script autonomi (solo stdlib) per verificare i blocchi di domande contro un server locale.
Richiedono `rizzo serve` attivo su `127.0.0.1:8017`.

```bash
cd ~/AI/rizzo-flow && uv run rizzo serve --device vulkan   # in un altro terminale
python3 probe/ab_opportunita.py     # A/B: i sensori reagiscono all'opportunita'?
python3 probe/blocco_completo.py    # blocco ESPLORAZIONE completo: token, tempi, coerenza
```

`ab_opportunita.py` e' il test di regressione da rilanciare dopo ogni modifica alle domande:
se `qualita_occasione` smette di separare i due scenari, la formula dell'intento non funziona piu'.

Risultati di riferimento su RX 6650 XT / Vulkan / 4B Q8_0: vedi `docs/01-azioni-e-sensori.md`.
