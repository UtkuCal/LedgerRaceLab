# LedgerRaceLab

Concurrency control benchmark for money transfers using C# and PostgreSQL —
lost updates, row locking, deadlocks and SERIALIZABLE retries.

> 🚧 Work in progress. See [docs](docs/) for the full project specification.

## Planned
- Mode 1: Unprotected read-modify-write (reproduces lost updates)
- Mode 2: Pessimistic locking (`SELECT ... FOR UPDATE`) + deadlock experiment
- Mode 3: Atomic conditional `UPDATE`
- Mode 4: `SERIALIZABLE` isolation with retry
- Web dashboard with live progress and charts

## Tech
C# · .NET 11 · ASP.NET Core · PostgreSQL 17 · Npgsql · Chart.js
