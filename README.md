# LedgerRaceLab

Concurrency control benchmark for money transfers using C# and PostgreSQL —
lost updates, row locking, deadlocks and SERIALIZABLE retries.

The same seeded workload of 20,000 transfers is executed by 32 concurrent workers under
four concurrency control strategies. After every run the database is checked for
correctness (is any money created or destroyed?) and the cost of each strategy is
measured (throughput, goodput, tail latency, retries, deadlocks).

![Mode 1 corrupts the ledger, Mode 3 keeps it consistent](docs/screenshots/dashboard-demo.gif)

*Two real runs on the dashboard, replayed at real speed. Mode 1 (unprotected): the total
that should always be 1,000,000 swings up to 1,260,901 and ends 140,765 cents too high.
Mode 3 (conditional `UPDATE`): the same workload keeps the total at exactly 1,000,000.*

## Key findings

Hot scenario (10 accounts, heavy contention), median of 3 measured runs:

| Mode | Strategy | Consistent runs | Committed/s | p99 |
|------|----------|----------------:|------------:|----:|
| 1 | Unprotected read-modify-write | **0 / 3** | 2,299 | 178.0 ms |
| 2 | `SELECT ... FOR UPDATE` | 3 / 3 | 1,787 | 222.6 ms |
| 3 | Atomic conditional `UPDATE` | 3 / 3 | **2,514** | 171.9 ms |
| 4 | `SERIALIZABLE` + retry | 3 / 3 | 1,052 | 79.2 ms* |

- **Lost updates are real without any artificial delay.** Mode 1 corrupted the ledger in
  every run; the median absolute drift was 83,285 cents (hot) and 59,524 cents (cold).
- **The atomic conditional `UPDATE` is the fastest correct strategy:** 41 % more committed
  transfers per second than `FOR UPDATE` under contention (hot) and 28 % more without it (cold).
- **`SERIALIZABLE` fixes the broken Mode 1 code without changing it**, but under contention
  it needed ~2 retries per transfer on average and 21 % of the transfers still failed after 5 retries.
  Its goodput is 58 % lower than Mode 3.
- **Lock order decides availability.** Locking `from → to` instead of by ascending id turned
  a 0.41 s run into a 255.7 s run with 330 deadlocks — the money stayed consistent, but
  69 % of the transfers failed.
- **Contention dominates everything.** With 10,000 accounts (cold) every safe mode commits
  5–8× more transfers per second than with 10 accounts, and p99 drops below 25 ms.

\* Mode 4's p99 is low only because failing transfers give up after 5 attempts: the tail is
cut off, not improved.

Full tables for both scenarios: [`results/summary.md`](results/summary.md).

## The four modes

| Mode | How a transfer runs | What it shows |
|------|---------------------|---------------|
| 1 · Unprotected | `SELECT` both balances → compute in C# → `UPDATE` absolute values, READ COMMITTED | Lost updates: two transactions read the same balance and one overwrites the other |
| 2 · `FOR UPDATE` | Lock both rows with `SELECT ... FOR UPDATE` (ascending id, or `from → to` with `--lock-order naive`) → relative `UPDATE`s | Pessimistic locking and the deadlock experiment |
| 3 · Conditional `UPDATE` | `UPDATE ... SET balance = balance - @amount WHERE account_id = @id AND balance >= @amount`, 0 rows → rejected | Check and write in one statement, no read step |
| 4 · `SERIALIZABLE` + retry | **Exactly the Mode 1 code** at `ISOLATION LEVEL SERIALIZABLE`; on `40001`/`40P01` retry up to 5 times with 1–10 ms random back-off | Letting the database detect conflicts, and what the retries cost |

`accounts.balance` intentionally has **no** `CHECK (balance >= 0)` constraint, so a broken
strategy can produce negative balances and the verifier can detect them.

## Results

### Hot scenario — 10 accounts × 100,000 cents

| Mode | Consistent runs | Median \|drift\| (cents) | Committed | Failed | Retries | Throughput (tx/s) | Committed/s | p99 (ms) |
|------|----------------:|----------------------:|----------:|-------:|--------:|------------------:|------------:|---------:|
| 1 · Unprotected | 0 / 3 | 83,285 | 19,920 | 0 | 0 | 2,308 | 2,299 | 178.0 |
| 2 · FOR UPDATE | 3 / 3 | 0 | 19,609 | 0 | 0 | 1,822 | 1,787 | 222.6 |
| 3 · Conditional UPDATE | 3 / 3 | 0 | 19,618 | 0 | 0 | 2,563 | 2,514 | 171.9 |
| 4 · SERIALIZABLE + retry | 3 / 3 | 0 | 15,426 | 4,268 | 40,070 | 1,364 | 1,052 | 79.2 |

### Cold scenario — 10,000 accounts × 100,000 cents

| Mode | Consistent runs | Median \|drift\| (cents) | Committed | Failed | Retries | Throughput (tx/s) | Committed/s | p99 (ms) |
|------|----------------:|----------------------:|----------:|-------:|--------:|------------------:|------------:|---------:|
| 1 · Unprotected | 0 / 3 | 59,524 | 20,000 | 0 | 0 | 9,358 | 9,358 | 8.8 |
| 2 · FOR UPDATE | 3 / 3 | 0 | 20,000 | 0 | 0 | 9,410 | 9,410 | 7.8 |
| 3 · Conditional UPDATE | 3 / 3 | 0 | 20,000 | 0 | 0 | 12,027 | 12,027 | 7.5 |
| 4 · SERIALIZABLE + retry | 3 / 3 | 0 | 20,000 | 0 | 1,669 | 8,066 | 8,066 | 24.2 |

**Throughput** counts every finished transfer (committed, rejected for insufficient funds,
or failed). **Committed/s** (goodput) counts only committed transfers; it is the number
that matters for Mode 4, where many transfers fail. In the hot scenario ~2 % of the
transfers are legitimately rejected for insufficient funds in Modes 2–4.

Even in the cold scenario, Mode 1 lost money in every run: with 10,000 accounts collisions
are rare, but 20,000 transfers are enough to hit some.

### Deadlock experiment — lock order matters

Mode 2, 500 transfers (seed 42, 32 workers), hot scenario:

| Lock order | Duration | Committed | Failed | Deadlocks | p50 / p99 | Ledger |
|------------|---------:|----------:|-------:|----------:|----------:|--------|
| Sorted (ascending id) | **0.41 s** | 500 / 500 | 0 | 0 | 5.0 ms / 191 ms | consistent |
| Naive (`from → to`) | **255.7 s** | 155 / 500 | 345 | 330 | 15.9 s / 40.4 s | consistent |

- With `from → to` ordering, A→B and B→A wait on each other. PostgreSQL detects each
  deadlock after `deadlock_timeout` (1 s) and aborts one of the transactions (`40P01`).
- The remaining 15 failures were most likely Npgsql command timeouts (30 s) while waiting
  on locks.
- An aborted transaction is fully rolled back, so money stays consistent: deadlocks are
  an **availability** problem, not a correctness problem.

An earlier version of Mode 1 also updated rows in `from → to` order and fell into a
deadlock storm (all 32 connections waiting on locks). Updating rows in ascending id order
removed the deadlocks but, as intended, **not** the lost updates.

## Web dashboard

An ASP.NET Core minimal API with a static dashboard. Runs execute in the background
(one at a time) and progress is streamed with Server-Sent Events.

- Start a single mode or all four, choose scenario, transfer count, concurrency, repeat count,
  race delay and lock order; cancel a running experiment
- Live progress, current speed and the **total money in the system** (turns red on drift)
- Account balance chart refreshed while the run is in progress
- Mode comparison charts (goodput, p99, failures, retries / deadlocks) for the CLI benchmark
  or for web runs, plus the latest runs with their verification result

| Mode 3 — total money stays at 1,000,000 | Mode comparison |
|---|---|
| ![Mode 3 live](docs/screenshots/dashboard-mode3-live.png) | ![Mode comparison](docs/screenshots/mode-comparison.png) |

![Recent runs](docs/screenshots/recent-runs.png)

| Endpoint | Description |
|----------|-------------|
| `GET /api/health` | Database connectivity and whether a run is in progress |
| `POST /api/reset` | Reset accounts for a scenario (`409` while a run is in progress) |
| `POST /api/runs` | Start a run, returns `202` with the batch id (`409` if one is already running) |
| `POST /api/runs/cancel` | Cancel the running experiment; the interrupted run is not saved |
| `GET /api/runs/live` | SSE stream of the run status (every 250 ms) |
| `GET /api/runs?scenario=&limit=` | Latest saved runs |
| `GET /api/summary?source=cli\|web` | Medians of the latest batch that covers all four modes |
| `GET /api/accounts?limit=` | Total balance, expected total, drift and the first accounts |

Concurrency is limited to 48 on the web (below the connection pool size), and naive lock
order is limited to 2,000 transfers.

## Getting started

### Prerequisites

- [.NET 11 SDK](https://dotnet.microsoft.com/download) (pinned in `global.json`)
- PostgreSQL 17 (any recent version should work)

### 1. Create the database

Create a database named `ledger` and run [`sql/schema.sql`](sql/schema.sql) in it,
for example from the pgAdmin Query Tool, or with `psql` (if it is on your `PATH`):

```powershell
psql -U postgres -c "CREATE DATABASE ledger;"
psql -U postgres -d ledger -f sql/schema.sql
```

### 2. Set the connection string

The connection string is read only from the `LEDGER_DB` environment variable, so no
password is stored in the repository.

```powershell
setx LEDGER_DB "Host=localhost;Port=5432;Database=ledger;Username=postgres;Password=<your-password>;Maximum Pool Size=64"
```

Open a new terminal afterwards so the variable is visible.

### 3. Build and test

```powershell
dotnet build
dotnet test
```

The integration tests create and use a separate `ledger_test` database on the same server
(the user needs the `CREATEDB` privilege). They never touch the `ledger` database.

### 4. Run the benchmark

```powershell
dotnet run -c Release --project src/Ledger.Bench -- run --all --repeat 3
dotnet run -c Release --project src/Ledger.Bench -- report --out results/summary.md
```

### 5. Start the dashboard

```powershell
dotnet run --project src/Ledger.Web
```

Then open <http://localhost:5253>.

### CLI reference

```text
ledger-bench reset    --scenario hot|cold
ledger-bench verify   [--scenario hot|cold]   (detected from the account count if omitted)
ledger-bench workload --scenario hot|cold [--count 10] [--seed 42]
ledger-bench run      --mode 1|2|3|4 --scenario hot|cold [--transfers 20000]
                      [--concurrency 32] [--seed 42] [--race-delay 0]
                      [--lock-order sorted|naive]   (Mode 2 only)
ledger-bench run      --all [--repeat 3] [--transfers 20000] [--concurrency 32] [--seed 42]
ledger-bench report   [--out results/summary.md]
```

`verify` exits with code `2` if the ledger is corrupted.

## Methodology

- **Workload:** 20,000 transfers generated from a fixed seed (42); amounts between 1 and
  5,000 cents; sender and receiver are always different accounts. Every mode receives the
  identical list of transfers.
- **Scenarios:** `hot` = 10 accounts, `cold` = 10,000 accounts, each starting with
  100,000 cents. Accounts and transfers are reset before every run.
- **Runner:** closed loop — 32 workers take the next transfer from a shared counter as soon
  as they finish the previous one. Latency is measured per transfer, including retries;
  percentiles use the nearest-rank method.
- **Repetitions:** `run --all` executes one warm-up run plus 3 measured runs per mode and
  scenario; reports show the median of the measured runs. All runs are stored in
  `benchmark_runs` with a batch id.
- **Verification after every run:**
  1. total money equals the initial total,
  2. no account is negative,
  3. every balance equals its initial balance plus incoming minus outgoing transfers in
     the `transfers` table.
- **Amounts** are stored as `BIGINT` in cents to avoid floating-point rounding.

## Test environment

| Component | Version |
|-----------|---------|
| CPU | AMD Ryzen AI 7 350 (8 cores / 16 threads) |
| RAM | 31.3 GB |
| OS | Windows 11 Home (build 26300) |
| Database | PostgreSQL 17, default configuration, same machine |
| Runtime | .NET 11, Release build for the CLI benchmark |

## Limitations

- The benchmark client and PostgreSQL run on the same laptop, so they compete for CPU;
  absolute numbers are only comparable within this table, not across machines.
- The closed-loop runner never sends more work than the workers can finish, so latency
  under overload is underestimated (coordinated omission).
- Throughput varies between runs and sessions (Mode 2 hot ranged from 1,813 to 2,759 tx/s
  across sessions); medians of three measured runs reduce but do not remove this noise.
- Mode 4's retry limit (5) and back-off are fixed; a higher limit would trade latency for
  fewer failures.
- Numbers shown for web runs are for demonstration: they run in a Debug build while the
  dashboard polls the database every ~0.7 s. The reported results come from the CLI.

## Project structure

```text
src/
  Ledger.Core/    strategies, workload generator, runner, verifier, result store
  Ledger.Bench/   command-line benchmark and report generator
  Ledger.Web/     ASP.NET Core API and the dashboard (wwwroot)
tests/
  Ledger.Tests/   unit tests and PostgreSQL integration tests (xUnit)
sql/              database schema
results/          generated benchmark report
docs/screenshots/ dashboard screenshots
```

## Tech

C# · .NET 11 · ASP.NET Core · PostgreSQL 17 · Npgsql · xUnit · Chart.js

## License

[MIT](LICENSE)
