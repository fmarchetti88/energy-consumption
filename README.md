# Casa · Consumi

Dashboard per monitorare il consumo di metano di casa (riscaldamento a pavimento + acqua calda) in
relazione a temperatura esterna, docce, camino e split, con consigli su cosa conviene accendere.

- **Backend**: ASP.NET Core 10 (minimal API), Dapper + MySqlConnector, JWT
- **Frontend**: Angular 22, Apache ECharts, responsive e installabile sul telefono
- **Database**: MySQL 8 (o compatibile, es. TiDB Cloud)
- **Meteo**: [Open-Meteo](https://open-meteo.com) (gratuito, senza chiave)

Il funzionamento del modello di calcolo è descritto in [docs/design.md](docs/design.md).

## Sviluppo locale

Prerequisiti: .NET SDK 10, Node.js 22+, MySQL 8.

1. Crea database e utente di sviluppo (chiede la password di root di MySQL):
   ```powershell
   & "C:\Program Files\MySQL\MySQL Server 8.0\bin\mysql.exe" -u root -p -e "source scripts/dev-db.sql"
   ```
2. Avvia il backend (porta 5080). Le tabelle vengono create all'avvio e l'utente `admin` /
   `admin-dev-password` viene creato da `appsettings.Development.json`:
   ```powershell
   dotnet run --project src/Energy.Api
   ```
3. In un altro terminale avvia il frontend (porta 4200, inoltra `/api` al backend):
   ```powershell
   cd src/web; npm install; npm start
   ```
4. Test del motore di calcolo:
   ```powershell
   dotnet test
   ```

## Deploy gratuito: Render + TiDB Cloud

L'app è un unico container Docker (API + frontend). Render la pubblica dal repository GitHub;
il database è un'istanza gratuita TiDB Cloud Starter (compatibile MySQL, 5 GiB).

> Aiven ha ritirato il MySQL gratuito (niente nuove istanze dal 6/11/2026, spegnimento il 21/12/2026),
> per questo si usa TiDB Cloud.

### 1. Codice su GitHub
Crea un repository (anche privato) e fai il push di questo progetto.

### 2. Database su TiDB Cloud
1. Registrati su <https://tidbcloud.com> e crea un cluster **Starter** (gratuito), regione
   Europa (es. Frankfurt).
2. Dal pulsante **Connect** genera la password e annota host, porta (4000) e utente
   (del tipo `xxxx.root`).
3. Crea il database: nella SQL Editor esegui `CREATE DATABASE energy;`.
4. La stringa di connessione per l'app è:
   ```
   Server=<host>;Port=4000;Database=energy;User ID=<utente>;Password=<password>;SslMode=VerifyFull;
   ```

### 3. App su Render
1. Registrati su <https://render.com> con l'account GitHub.
2. **New → Blueprint** e scegli il repository: Render legge `render.yaml`.
3. Inserisci le variabili richieste:
   - `ConnectionStrings__Default`: la stringa del punto 2
   - `ADMIN_USERNAME` e `ADMIN_PASSWORD`: l'utente con cui accederete (creato al primo avvio)
   - `Jwt__Secret` viene generato da Render.
4. Al termine del build l'app è su `https://energy-consumption-xxxx.onrender.com`.
   Aprila dal telefono e usa "Aggiungi alla schermata Home".

Note sul piano gratuito di Render: dopo 15 minuti senza visite il servizio si addormenta e la
prima apertura richiede circa un minuto. I dati sono al sicuro nel database.

Ogni `git push` sul ramo principale ripubblica automaticamente l'app.
