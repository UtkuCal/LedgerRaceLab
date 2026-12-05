# LedgerRaceLab

Concurrency control benchmark for money transfers using C# and PostgreSQL —
lost updates, row locking, deadlocks and SERIALIZABLE retries.

> 🚧 Work in progress.

## Planned
- Mode 1: Unprotected read-modify-write (reproduces lost updates)
- Mode 2: Pessimistic locking (`SELECT ... FOR UPDATE`) + deadlock experiment
- Mode 3: Atomic conditional `UPDATE`
- Mode 4: `SERIALIZABLE` isolation with retry
- Web dashboard with live progress and charts

## Results so far

### Mode 1 — Unprotected read-modify-write

Scenario `hot`: 10 accounts × 100,000 kuruş, 20,000 transfers (seed 42),
32 concurrent workers, **no artificial delay** (`--race-delay 0`).

| Run | Money drift (kuruş) | Accounts not matching ledger | Rejected | Throughput | p99 |
|-----|--------------------:|-----------------------------:|---------:|-----------:|----:|
| 1 | +20,343 | 10 / 10 | 48 | 2,076 tx/s | 200.6 ms |
| 2 | +1,325 | 10 / 10 | 6 | 2,323 tx/s | 177.9 ms |
| 3 | −10,587 | 10 / 10 | 90 | 2,295 tx/s | 180.2 ms |

- Lost updates occur in **every run** without any artificial delay.
- Same seed, same workload — yet money is **created** in some runs and **destroyed**
  in others: the outcome depends only on timing.
- Note: the first version of Mode 1 updated rows in `from → to` order and fell into
  a deadlock storm (all 32 connections waiting on locks). Updating rows in
  ascending id order removes the deadlocks but **not** the lost updates.

## Tech
C# · .NET 11 · ASP.NET Core · PostgreSQL 17 · Npgsql · Chart.js