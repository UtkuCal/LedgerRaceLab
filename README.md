# LedgerRaceLab

Concurrency control benchmark for money transfers using C# and PostgreSQL —
lost updates, row locking, deadlocks and SERIALIZABLE retries.

> 🚧 Work in progress.

All amounts are stored as integers in cents (minor units) to avoid floating-point rounding.

## Planned
- Mode 1: Unprotected read-modify-write (reproduces lost updates)
- Mode 2: Pessimistic locking (`SELECT ... FOR UPDATE`) + deadlock experiment
- Mode 3: Atomic conditional `UPDATE`
- Mode 4: `SERIALIZABLE` isolation with retry
- Web dashboard with live progress and charts

## Results so far

### Mode 1 — Unprotected read-modify-write

Scenario `hot`: 10 accounts × 100,000 cents, 20,000 transfers (seed 42),
32 concurrent workers, **no artificial delay** (`--race-delay 0`).

| Run | Money drift (cents) | Accounts not matching ledger | Rejected | Throughput | p99 |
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

### Mode 2 — Pessimistic locking (`SELECT ... FOR UPDATE`)

Same scenario and workload as Mode 1. Both accounts are locked in ascending id order
before the balances are read.

| Run | Money drift (cents) | Accounts not matching ledger | Rejected | Deadlocks | Throughput | p99 |
|-----|--------------------:|-----------------------------:|---------:|----------:|-----------:|----:|
| 1 | 0 | 0 | 398 | 0 | 2,236 tx/s | 192.7 ms |
| 2 | 0 | 0 | 421 | 0 | 2,584 tx/s | 157.9 ms |
| 3 | 0 | 0 | 415 | 0 | 2,759 tx/s | 142.0 ms |

- Lost updates are gone: the ledger is consistent in **every run**.
- Throughput is on par with Mode 1. Mode 1 also held row locks during its `UPDATE`s,
  so here correctness comes almost for free.
- The number of rejected transfers (insufficient funds) is now stable (~400).
  In Mode 1 it varied randomly (6–90) because balances were wrong.

#### Deadlock experiment — lock order matters

Same 500 transfers (seed 42, 32 workers), Mode 2 with two different lock orders:

| Lock order | Duration | Committed | Failed | Deadlocks | Throughput | p50 / p99 | Ledger |
|------------|---------:|----------:|-------:|----------:|-----------:|----------:|--------|
| Sorted (ascending id) | **0.41 s** | 500 / 500 | 0 | 0 | 1,227 tx/s | 5.0 / 191 ms | consistent |
| Naive (`from → to`) | **255.7 s** | 155 / 500 | 345 | 330 | 2 tx/s | 15.9 / 40.4 s | consistent |

- Locking in `from → to` order lets A→B and B→A wait on each other. PostgreSQL detects
  each deadlock after `deadlock_timeout` (1 s) and aborts one transaction.
- With naive ordering **69 % of the transfers failed** and the system slowed down
  ~620×. The remaining 15 failures were most likely Npgsql command timeouts (30 s) while waiting
  on locks.
- Money stays consistent either way: an aborted transaction is fully rolled back.
  Deadlocks are an **availability** problem, not a correctness problem.

### Mode 3 — Atomic conditional `UPDATE`

Same scenario and workload. No `SELECT` at all: the balance check and the debit happen
in a single statement, and the two rows are updated in ascending id order.

```sql
UPDATE accounts SET balance = balance - @amount
WHERE account_id = @id AND balance >= @amount;   -- 0 rows → rejected
```

| Run | Money drift (cents) | Accounts not matching ledger | Rejected | Deadlocks | Throughput | p99 |
|-----|--------------------:|-----------------------------:|---------:|----------:|-----------:|----:|
| 1 | 0 | 0 | 440 | 0 | 3,175 tx/s | 131.3 ms |
| 2 | 0 | 0 | 381 | 0 | 3,441 tx/s | 116.5 ms |
| 3 | 0 | 0 | 430 | 0 | 3,386 tx/s | 125.7 ms |

- Consistent in **every run**, just like Mode 2.
- **Fastest correct mode so far:** ~30 % higher throughput and lower p99 than Mode 2.
  Each transfer sends 3 statements instead of 5 (no locking `SELECT`s), so locks are
  held for a shorter time and transactions wait less.

### Mode 4 — `SERIALIZABLE` isolation with retry

**Exactly the same code as Mode 1** (read → compute → write absolute value); the only
difference is that the transaction runs at `ISOLATION LEVEL SERIALIZABLE`. PostgreSQL
aborts conflicting transactions with `40001`, and the transfer is retried up to 5 times
with a random 1–10 ms back-off.

| Run | Money drift (cents) | Accounts not matching ledger | Committed | Failed (gave up) | 40001 errors | Retries | Throughput | p99 |
|-----|--------------------:|-----------------------------:|----------:|-----------------:|-------------:|--------:|-----------:|----:|
| 1 | 0 | 0 | 15,343 | 4,189 | 44,257 | 40,068 | 1,345 tx/s | 82.7 ms |
| 2 | 0 | 0 | 15,352 | 4,304 | 44,994 | 40,690 | 1,386 tx/s | 76.5 ms |
| 3 | 0 | 0 | 11,910 | 7,659 | 59,972 | 52,313 | 1,012 tx/s | 84.9 ms |

- The ledger is consistent in **every run**: the database alone turns the broken Mode 1
  code into correct code.
- The price under heavy contention is steep: **2–3 serialization failures per transfer**,
  and **21–38 % of the transfers still failed** after 5 retries.
- Lowest throughput of all modes (~1,000–1,400 tx/s).
- The p99 looks low only because failing transfers give up after 5 attempts;
  the tail is cut off, not improved.

## Tech
C# · .NET 11 · ASP.NET Core · PostgreSQL 17 · Npgsql · Chart.js