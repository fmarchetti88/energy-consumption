# Energy Consumption – Design

Dashboard per il monitoraggio del metano di una casa di ~110 m² con riscaldamento a pavimento,
caldaia a condensazione (anche ACS), camino a inserto e due split Haier (sala + studio).

## Architettura

```
Browser (Angular, responsive, PWA) ──HTTPS/JWT──▶ ASP.NET Core 10 (API + file statici)
                                                     │            │
                                                     ▼            ▼
                                                 MySQL 8     Open-Meteo (meteo)
```

- **Un solo container** (Docker): l'API ASP.NET Core serve anche il frontend Angular compilato.
- **Database**: MySQL (Dapper + MySqlConnector), schema creato/aggiornato all'avvio da script SQL numerati.
- **Auth**: un solo utente (creato all'avvio da `ADMIN_USERNAME`/`ADMIN_PASSWORD`), JWT firmato HS256.
- **Meteo**: Open-Meteo (gratuito, senza chiave). Temperature orarie aggregate per giorno;
  API *forecast* (ultimi 92 giorni + 7 di previsione) e *archive* per date più vecchie. Cache in `weather_daily`.
- **Deploy**: Render (piano free, Docker) + MySQL gestito gratuito. Configurazione in `render.yaml`.

## Modello dati

| Tabella | Contenuto |
|---|---|
| `users` | utente unico, hash password |
| `meters` | contatori (`gas`, in futuro `electricity`) |
| `meter_readings` | lettura: contatore, data-ora, valore (m³) |
| `daily_logs` | per giorno: docce, ore camino, ore split sala, ore split studio, setpoint giorno/notte, nota |
| `weather_daily` | per giorno: T media/min/max |
| `settings` | prezzi e parametri (chiave/valore) |

## Calcoli

### Gradi giorno (HDD)
`HDD(d) = max(0, Tbase − Tmedia(d))`. `Tbase` è scelta automaticamente (14–20 °C) come quella che
spiega meglio i consumi quando ci sono abbastanza dati; altrimenti 18 °C.

### Modello di consumo (regressione sugli intervalli)
Le letture possono essere irregolari. Invece di "inventare" i giorni mancanti, il modello è stimato
direttamente sugli **intervalli tra due letture**: ogni variabile è la somma, sui giorni coperti
(pesati per la frazione di giorno coperta), di:

```
consumo = a·giorni + k·HDD + s·docce
        + f0·camino(d) + f1·camino(d−1) + f2·camino(d−2)      ← effetto ritardato sul massetto
        + l0·splitSala(d) + l1·splitSala(d−1)                  ← stesso problema del termostato
        + t·splitStudio(d)
        + p·(setpoint medio − 19 °C)·giorni
```

Minimi quadrati pesati (peso = 1/giorni) con una leggera regolarizzazione (ridge) sui coefficienti
"comportamentali". Una variabile entra nel modello solo quando ci sono abbastanza giorni con e senza
quella condizione. Ogni coefficiente ha un errore standard, da cui un livello di affidabilità
(bassa/media/alta).

### Ripartizione giornaliera (letture saltate)
Il consumo di un intervallo viene distribuito sui giorni in proporzione al consumo **previsto dal
modello** per ciascun giorno (o, senza modello, ai gradi giorno + quota fissa). I giorni coperti da un
intervallo > 1,5 giorni sono marcati come *stimati* nei grafici.

### Indici
- **k** = m³ per grado giorno (e per 100 m²): efficienza dell'involucro + impianto
- **quota fissa** m³/giorno e **m³ per doccia**
- **consumo normalizzato** settimanale/mensile = m³ / HDD (confrontabile tra periodi)
- **firma energetica**: scatter consumo vs temperatura con retta del modello
- **costi**: € del periodo e € per grado giorno

### Consigli
- **Teorici** (subito): costo di 1 kWh di calore da metano, split (COP in funzione della T esterna
  prevista) e legna; avviso sull'effetto termostato per camino e split della sala.
- **Dai dati** (quando affidabili): effetto netto per ora di camino/split (somma dei coefficienti
  ritardati) in m³ e €, confrontato con il costo di legna/elettricità.
- Per il setpoint: effetto stimato in m³/giorno per °C.

## API (tutte sotto `/api`, JWT tranne login e health)
`POST auth/login` · `PUT auth/password` · `GET/POST/PUT/DELETE readings` · `GET/PUT daily-logs` ·
`POST entries` (lettura + diario in un colpo) · `GET consumption?granularity=day|week|month` ·
`GET dashboard` · `GET analysis` · `GET/PUT settings` · `GET /health`

## Frontend
Mobile-first. Pagine: **Oggi** (KPI, consigli, grafico 30 giorni), **Inserisci** (form rapido con
stepper), **Consumi** (giorno/settimana/mese), **Analisi** (firma energetica, camino, split, indici),
**Storico** (letture e diario modificabili), **Impostazioni**. Navigazione in basso su mobile, laterale
su desktop. Tema chiaro/scuro automatico. Grafici con Apache ECharts.
