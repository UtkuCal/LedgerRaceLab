Median of the measured runs (warm-up excluded). Throughput counts every finished transfer;
committed/s (goodput) counts only the transfers that were committed.

### Scenario `hot`

| Mode | Consistent runs | Median \|drift\| (cents) | Committed | Failed | Retries | Deadlocks | Throughput (tx/s) | Committed/s | p99 (ms) |
|------|----------------:|----------------------:|----------:|-------:|--------:|----------:|------------------:|------------:|---------:|
| 1 · Unprotected | 0 / 3 | 83,285 | 19,920 | 0 | 0 | 0 | 2,308 | 2,299 | 178.0 |
| 2 · FOR UPDATE | 3 / 3 | 0 | 19,609 | 0 | 0 | 0 | 1,822 | 1,787 | 222.6 |
| 3 · Conditional UPDATE | 3 / 3 | 0 | 19,618 | 0 | 0 | 0 | 2,563 | 2,514 | 171.9 |
| 4 · SERIALIZABLE + retry | 3 / 3 | 0 | 15,426 | 4,268 | 40,070 | 0 | 1,364 | 1,052 | 79.2 |

### Scenario `cold`

| Mode | Consistent runs | Median \|drift\| (cents) | Committed | Failed | Retries | Deadlocks | Throughput (tx/s) | Committed/s | p99 (ms) |
|------|----------------:|----------------------:|----------:|-------:|--------:|----------:|------------------:|------------:|---------:|
| 1 · Unprotected | 0 / 3 | 59,524 | 20,000 | 0 | 0 | 0 | 9,358 | 9,358 | 8.8 |
| 2 · FOR UPDATE | 3 / 3 | 0 | 20,000 | 0 | 0 | 0 | 9,410 | 9,410 | 7.8 |
| 3 · Conditional UPDATE | 3 / 3 | 0 | 20,000 | 0 | 0 | 0 | 12,027 | 12,027 | 7.5 |
| 4 · SERIALIZABLE + retry | 3 / 3 | 0 | 20,000 | 0 | 1,669 | 0 | 8,066 | 8,066 | 24.2 |

