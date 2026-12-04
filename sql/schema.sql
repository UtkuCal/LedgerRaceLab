CREATE TABLE accounts (
  account_id INT PRIMARY KEY,
  balance    BIGINT NOT NULL          -- kuruş cinsinden; bilerek CHECK (balance >= 0) YOK
);

CREATE TABLE transfers (
  transfer_id BIGSERIAL PRIMARY KEY,
  from_id     INT      NOT NULL REFERENCES accounts(account_id),
  to_id       INT      NOT NULL REFERENCES accounts(account_id),
  amount      BIGINT   NOT NULL,
  mode        SMALLINT NOT NULL,
  created_at  TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE benchmark_runs (
  run_id                 SERIAL PRIMARY KEY,
  batch_id               UUID        NOT NULL,   -- "tümünü çalıştır" grubunu bağlar
  source                 VARCHAR(10) NOT NULL,   -- 'web' | 'cli'
  mode                   SMALLINT    NOT NULL,
  lock_order             VARCHAR(10),            -- yalnızca Mod 2: 'sorted' | 'naive'
  scenario               VARCHAR(10) NOT NULL,   -- 'hot' | 'cold'
  repeat_index           SMALLINT    NOT NULL,   -- 0 = ısınma, 1..N
  seed                   INT NOT NULL,
  account_count          INT NOT NULL,
  transfer_count         INT NOT NULL,
  concurrency            INT NOT NULL,
  committed              INT NOT NULL,           -- başarılı transfer
  rejected               INT NOT NULL,           -- yetersiz bakiye
  failed                 INT NOT NULL,           -- tekrar limiti aşıldı / beklenmeyen hata
  retries                INT NOT NULL,
  deadlocks              INT NOT NULL,           -- SQLSTATE 40P01
  serialization_failures INT NOT NULL,           -- SQLSTATE 40001
  money_drift            BIGINT NOT NULL,
  negative_accounts      INT NOT NULL,
  ledger_mismatches      INT NOT NULL,
  throughput_tps         DOUBLE PRECISION NOT NULL,
  p50_ms                 DOUBLE PRECISION NOT NULL,
  p95_ms                 DOUBLE PRECISION NOT NULL,
  p99_ms                 DOUBLE PRECISION NOT NULL,
  race_delay_ms          INT NOT NULL DEFAULT 0,
  executed_at            TIMESTAMPTZ NOT NULL DEFAULT NOW()
);