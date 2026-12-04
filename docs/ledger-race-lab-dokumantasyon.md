---
title: "LEDGER RACE LAB"
subtitle: "Eşzamanlı Para Transferlerinde Tutarlılık Problemleri ve Çözüm Yöntemlerinin Deneysel Karşılaştırılması · Proje Tanım Belgesi · Aralık 2026"
---

| Bilgi | Açıklama |
|---|---|
| **Proje adı** | Ledger Race Lab |
| **Proje türü** | Bireysel yazılım projesi |
| **Hazırlayan** | Oğulcan Utku Çal |
| **Teknolojiler** | C# · .NET 10 · ASP.NET Core · PostgreSQL 17 · Npgsql · Chart.js |
| **Platform** | Windows 10/11 (Docker ve WSL gerekmez) |
| **Tahmini süre** | 3 hafta |
| **Teslim biçimi** | Herkese açık GitHub deposu (adım adım commit geçmişiyle) |

# 1. Giriş ve Problem Tanımı

Bankacılık ve ödeme sistemlerinde aynı hesap üzerinde aynı anda birden fazla işlem yapılması olağan bir durumdur. Bu işlemler veritabanı düzeyinde doğru biçimde eşzamanlı hale getirilmezse iki temel tutarlılık hatası ortaya çıkar:

1. **Kayıp güncelleme (lost update):** İki işlem aynı hesabın bakiyesini aynı anda okur. Her biri yeni bakiyeyi kendi okuduğu değer üzerinden hesaplayıp yazar ve biri diğerinin etkisini siler. Sonuçta sistemdeki toplam para kendiliğinden azalır veya artar.
2. **Eksi bakiye (overdraft):** İki para çekme işlemi aynı anda "bakiye yeterli" sonucuna ulaşır, ikisi de onaylanır ve hesap eksiye düşer.

Bu hatalar düşük trafikte nadiren görülür, yük arttıkça sıklaşır. Bu nedenle doğruluk testleri tek kullanıcıyla yapıldığında gözden kaçar.

Bu projede söz konusu hatalar **kontrollü bir deney ortamında bilerek oluşturulacak**, ardından üç farklı çözüm yöntemi aynı iş yükü altında **doğruluk ve performans açısından ölçülerek** karşılaştırılacaktır.

# 2. Projenin Amacı

Projenin amacı, eşzamanlı para transferlerinde kullanılan tutarlılık yöntemlerini deneysel olarak karşılaştıran bir test platformu geliştirmektir. Platform:

- Aynı transfer iş yükünü dört farklı yöntemle (Bölüm 6) çalıştırır,
- Her çalıştırmadan sonra sistemin tutarlılığını otomatik olarak doğrular (Bölüm 5),
- Throughput, gecikme, tekrar deneme ve deadlock sayılarını ölçer,
- Sonuçları web arayüzünde grafiklerle ve tekrarlanabilir biçimde sunar.

**Temel iddia:** *"Sistemdeki toplam para hiçbir koşulda değişmemelidir. Korumasız uygulamada değişir; önerilen üç yöntemde değişmez. Her yöntemin bu doğruluğu sağlamak için ödediği bedel ölçülerek gösterilecektir."*

# 3. Öğrenme Kazanımları

Proje tamamlandığında aşağıdaki konularda uygulamalı deneyim kazanılmış olacaktır:

1. Veritabanı transaction'ları ve izolasyon seviyeleri (READ COMMITTED, SERIALIZABLE)
2. Satır kilitleme (`SELECT ... FOR UPDATE`) ve deadlock'un oluşma koşulları ile önlenmesi
3. Atomik koşullu güncelleme ile kilitsiz kontrol-ve-güncelle deseni
4. Serileştirme hatalarında tekrar deneme (retry) stratejileri
5. .NET'te `async`/`await` ile eşzamanlı yük üretimi ve bağlantı havuzu yönetimi
6. Performans ölçüm metodolojisi: yüzdelik gecikmeler (p50/p95/p99), tekrarlanabilirlik, medyan raporlama
7. ASP.NET Core ile REST API, Server-Sent Events (SSE) ve basit bir izleme paneli geliştirme
8. Git ile aşamalı geliştirme ve teknik sonuçların README üzerinden raporlanması

# 4. Gereksinimler

## 4.1 Fonksiyonel Gereksinimler

| Kod | Gereksinim |
|-----|------------|
| FG-1 | Sistem, seçilen senaryoya göre hesapları başlangıç bakiyeleriyle oluşturabilmeli ve tüm transfer kayıtlarını silerek sıfırlayabilmelidir (reset). |
| FG-2 | Sistem, sabit bir tohum değeri (seed) ile belirlenmiş bir transfer listesi üretebilmelidir. Aynı seed her zaman aynı listeyi üretmelidir. |
| FG-3 | Sistem, transfer listesini seçilen modda (1–4) ve belirtilen eşzamanlılık düzeyinde çalıştırabilmelidir. |
| FG-4 | Her çalıştırmadan sonra Bölüm 5'teki üç doğrulama kontrolü otomatik olarak yapılmalıdır. |
| FG-5 | Her çalıştırmanın parametreleri ve sonuçları `benchmark_runs` tablosuna kaydedilmelidir. |
| FG-6 | Web arayüzünden tek bir mod veya dört modun tamamı (tekrar sayısıyla birlikte) başlatılabilmelidir. |
| FG-7 | Çalışan testin ilerlemesi (tamamlanan transfer sayısı, anlık işlem/sn) web arayüzünde canlı olarak gösterilmelidir. |
| FG-8 | Hesap bakiyeleri ve sistemdeki toplam para web arayüzünde görüntülenebilmelidir. |
| FG-9 | Geçmiş sonuçlar senaryoya göre süzülerek tablo ve grafiklerle gösterilmelidir. |
| FG-10 | Aynı testler komut satırı aracıyla (CLI) da çalıştırılabilmeli ve sonuçlar CSV/Markdown olarak dışa aktarılabilmelidir. |

## 4.2 Fonksiyonel Olmayan Gereksinimler

| Kod | Gereksinim |
|-----|------------|
| FOG-1 | **Platform:** Sistem yalnızca Windows, .NET 10 SDK ve PostgreSQL 17 ile çalışmalıdır; Docker veya WSL gerektirmemelidir. |
| FOG-2 | **Kurulum:** Depo klonlandıktan sonra en fazla 4 komutla çalışır hale gelmelidir. |
| FOG-3 | **Tekrarlanabilirlik:** Aynı parametreler ve aynı seed ile yapılan çalıştırmalar aynı iş yükünü üretmeli; tüm ortam parametreleri kayda yazılmalıdır. |
| FOG-4 | **Ölçüm doğruluğu:** Bağlantı havuzu boyutu eşzamanlılıktan küçük olmamalı; ölçümler Release derlemesinde yapılmalıdır. |
| FOG-5 | **Güvenlik:** Veritabanı parolası depoya commit'lenmemelidir (ortam değişkeni veya `dotnet user-secrets`). |
| FOG-6 | **Eşzamanlı kullanım:** Aynı anda yalnızca bir test çalışabilmeli; çakışan istekler `409 Conflict` ile reddedilmelidir. |
| FOG-7 | **Kod kalitesi:** Her mod ortak bir arayüzü (`ITransferStrategy`) uygulamalı; doğruluk testleri otomatik olarak çalıştırılabilmelidir. |

# 5. Doğrulama Yöntemi

Her çalıştırmanın ardından aşağıdaki üç kontrol yapılır. Doğru çalışan bir yöntemde üç değer de sıfırdır.

| Kontrol | Tanım | Beklenen |
|---------|-------|----------|
| **Para korunumu** | `SUM(balance)` − başlangıçtaki toplam bakiye | `money_drift = 0` |
| **Eksi bakiye** | Bakiyesi sıfırın altında olan hesap sayısı | `negative_accounts = 0` |
| **Defter tutarlılığı** | Bakiyesi "başlangıç + gelen − giden" değerine eşit olmayan hesap sayısı | `ledger_mismatches = 0` |

Defter tutarlılığı sorgusu:

```sql
SELECT COUNT(*) FROM accounts a
LEFT JOIN (SELECT to_id   AS id, SUM(amount) AS s FROM transfers GROUP BY to_id)   i ON i.id = a.account_id
LEFT JOIN (SELECT from_id AS id, SUM(amount) AS s FROM transfers GROUP BY from_id) o ON o.id = a.account_id
WHERE a.balance <> @initial_balance + COALESCE(i.s, 0) - COALESCE(o.s, 0);
```

Üçüncü kontrol en hassas olanıdır: kayıp güncellemeler bazen birbirini dengeleyerek toplam bakiyeyi tesadüfen doğru bırakabilir, ancak defter karşılaştırması bu durumu da yakalar.

# 6. Karşılaştırılacak Yöntemler (Modlar)

Tüm modlarda bir transfer şu adımlardan oluşur: gönderen hesaptan tutarın düşülmesi, alıcı hesaba eklenmesi ve `transfers` tablosuna kayıt yazılması. Bakiye yetersizse transfer **reddedilir**. Bu bir hata değil, beklenen bir iş sonucudur.

## 6.1 Mod 1 — Korumasız Uygulama (kontrol grubu)

```sql
BEGIN;  -- READ COMMITTED (varsayılan)
SELECT balance FROM accounts WHERE account_id = @from;   -- değer uygulamaya okunur
SELECT balance FROM accounts WHERE account_id = @to;
-- uygulama: fromBal < amount ise ROLLBACK (reddedildi)
-- (isteğe bağlı) await Task.Delay(race_delay_ms)
UPDATE accounts SET balance = @fromBal - @amount WHERE account_id = @from;  -- mutlak değer
UPDATE accounts SET balance = @toBal   + @amount WHERE account_id = @to;
INSERT INTO transfers (...) VALUES (...);
COMMIT;
```

Hatanın kaynağı, uygulamada hesaplanan **mutlak değerin** yazılmasıdır: okuma ile yazma arasında gerçekleşen başka bir transferin etkisi ezilir.

## 6.2 Mod 2 — Kötümser Kilitleme (`SELECT ... FOR UPDATE`)

```sql
BEGIN;
SELECT balance FROM accounts WHERE account_id = ANY(@ids)
 ORDER BY account_id FOR UPDATE;          -- iki hesap küçük id'den büyüğe kilitlenir
-- bakiye yetersizse ROLLBACK (reddedildi)
UPDATE accounts SET balance = balance - @amount WHERE account_id = @from;
UPDATE accounts SET balance = balance + @amount WHERE account_id = @to;
INSERT INTO transfers (...) VALUES (...);
COMMIT;
```

**Deadlock deneyi:** `lock_order = naive` seçildiğinde hesaplar `gönderen → alıcı` sırasıyla kilitlenir. A→B ve B→A transferleri eşzamanlı geldiğinde deadlock oluşur ve PostgreSQL işlemlerden birini `40P01` hatasıyla sonlandırır. Varsayılan `sorted` sıralamasıyla deadlock sayısının sıfıra indiği gösterilecektir.

## 6.3 Mod 3 — Atomik Koşullu Güncelleme

```sql
BEGIN;
UPDATE accounts SET balance = balance - @amount
 WHERE account_id = @from AND balance >= @amount;     -- 0 satır → ROLLBACK (reddedildi)
UPDATE accounts SET balance = balance + @amount WHERE account_id = @to;
INSERT INTO transfers (...) VALUES (...);
COMMIT;
```

Kontrol ve düşüm tek bir SQL ifadesinde yapılır; ayrı bir okuma adımı yoktur.

> **Not:** Bu modda da iki hesabın farklı sırayla güncellenmesi deadlock'a yol açabilir. Bu nedenle güncellemeler her zaman **küçük `account_id`'den başlanarak** yapılmalıdır. Küçük id alıcı hesaba aitse önce ekleme, sonra koşullu düşüm yapılır; düşüm 0 satır döndürürse transaction'ın tamamı geri alınır.

## 6.4 Mod 4 — SERIALIZABLE İzolasyon + Tekrar Deneme

Mod 1 ile **aynı kod**, tek farkla: transaction `ISOLATION LEVEL SERIALIZABLE` ile başlatılır. PostgreSQL çakışmayı tespit ettiğinde işlemlerden birini `40001` hatasıyla sonlandırır. Uygulama işlemi yeni bir transaction ile **en fazla 5 kez**, 1–10 ms arası rastgele beklemelerle yeniden dener.

Bu mod, kod değiştirilmeden yalnızca izolasyon seviyesinin yükseltilmesiyle doğruluğun sağlanabildiğini ve bunun bedelinin tekrar deneme sayısı ile gecikme olduğunu gösterir.

## 6.5 Araştırma Hipotezleri

| Mod | Doğruluk | Throughput | Tekrar deneme / deadlock |
|-----|----------|------------|--------------------------|
| 1 Korumasız | Bozuk (`money_drift ≠ 0`) | Yüksek | Yok |
| 2 FOR UPDATE | Doğru | Orta; yoğun çakışmada düşük | `naive` sırada deadlock, `sorted` sırada 0 |
| 3 Koşullu UPDATE | Doğru | Doğru modlar arasında en yüksek | Sıralı güncellemeyle 0 |
| 4 SERIALIZABLE | Doğru | Yoğun çakışmada en düşük | Yoğun çakışmada çok sayıda tekrar |

Bu tablo bir tahmindir. Raporda gerçek ölçümlerle karşılaştırılacak ve sapmalar yorumlanacaktır.

# 7. Sistem Mimarisi

```mermaid
flowchart TB
  subgraph UI["Sunum Katmanı"]
    WEB["Web Paneli<br/>(HTML + Chart.js)"]
    CLI["ledger-bench CLI"]
  end
  subgraph APP["Uygulama Katmanı · ASP.NET Core"]
    API["REST API + SSE"]
    GUARD["Run Guard<br/>(tek test kuralı)"]
    RUN["Benchmark Runner<br/>(arka plan görevi)"]
    STR["Transfer Stratejileri<br/>Mod 1 · 2 · 3 · 4"]
    VER["Doğrulayıcı"]
  end
  DB[("PostgreSQL 17<br/>accounts · transfers · benchmark_runs")]
  WEB -- "HTTP / SSE" --> API
  API --> GUARD --> RUN
  CLI --> RUN
  RUN --> STR --> DB
  RUN --> VER --> DB
```

*Şekil 1. Web paneli ve CLI aynı test motorunu (Ledger.Core) kullanır; yük doğrudan veritabanına uygulanır.*

**Önemli tasarım kararı:** Web arayüzü testi yalnızca **başlatır ve izler**. Transferler HTTP üzerinden değil, sunucu içindeki test motoru tarafından doğrudan veritabanına gönderilir. Böylece ölçülen süre HTTP katmanını değil, yalnızca veritabanı yöntemlerinin maliyetini yansıtır.

## 7.1 Bileşenler

| Bileşen | Sorumluluk |
|---------|------------|
| **Web paneli** | Parametre formu, test başlatma, canlı ilerleme, hesap bakiyeleri, grafikler, geçmiş sonuçlar |
| **REST API + SSE** | Paneldeki işlemleri test motoruna iletir; ilerlemeyi SSE ile yayınlar |
| **Run Guard** | Aynı anda yalnızca bir testin çalışmasını sağlar (`SemaphoreSlim(1)`) |
| **Benchmark Runner** | Reset → iş yükü üretimi → çalıştırma → doğrulama → kayıt akışını yönetir; `BackgroundService` olarak çalışır |
| **Transfer stratejileri** | Her mod `ITransferStrategy` arayüzünü uygular |
| **Doğrulayıcı** | Bölüm 5'teki üç kontrolü yapar |
| **CLI** | Aynı motoru komut satırından çalıştırır; README ölçümleri ve CSV dışa aktarımı için kullanılır |

## 7.2 REST API Uç Noktaları

| Metot | Yol | Açıklama |
|-------|-----|----------|
| POST | `/api/reset` | Hesapları seçilen senaryoya göre sıfırlar |
| POST | `/api/runs` | Test başlatır (mod veya "tümü", senaryo, tekrar sayısı, eşzamanlılık, `race_delay_ms`, `lock_order`). Başka test çalışıyorsa `409` |
| GET | `/api/runs/live` | SSE: tamamlanan transfer sayısı, anlık işlem/sn, aktif mod |
| GET | `/api/runs?scenario=` | Geçmiş sonuçlar |
| GET | `/api/accounts` | Hesap bakiyeleri ve toplam para |
| GET | `/api/health` | Veritabanı bağlantısı ve test durumu |
| GET | `/` | Web paneli (`wwwroot/index.html`) |

## 7.3 Web Paneli

Tek sayfalık arayüz (`wwwroot/index.html`, Chart.js CDN üzerinden) aşağıdaki bölümlerden oluşur:

1. **Kontrol formu:** Mod (1–4 veya "Tümü"), senaryo (`hot`/`cold`), tekrar sayısı, eşzamanlılık, `race_delay_ms`, `lock_order`. "Çalıştır" ve "Sıfırla" düğmeleri.
2. **Canlı ilerleme:** İlerleme çubuğu, anlık işlem/sn ve aktif mod (SSE).
3. **Toplam para göstergesi:** Başlangıç toplamı ile güncel toplam yan yana gösterilir; fark varsa kırmızı vurgulanır. Mod 1'in hatası bu göstergede doğrudan görülür.
4. **Hesap bakiyeleri (bar grafik):** `hot` senaryosundaki 10 hesabın bakiyeleri; eksi bakiyeler kırmızı.
5. **Karşılaştırma grafikleri:** Mod başına `money_drift` ve `ledger_mismatches`, throughput (işlem/sn), p50/p95/p99 gecikme (logaritmik eksen seçeneğiyle), tekrar deneme ve deadlock sayıları.
6. **Sonuç tablosu:** Tüm çalıştırmalar; doğrulama kontrollerinden biri sıfır değilse satır kırmızı vurgulanır.

# 8. Veritabanı Tasarımı

```sql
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
```

**Tasarım notları:**

- `balance >= 0` kısıtı bilinçli olarak eklenmemiştir. Eklenseydi Mod 1'deki eksi bakiye hatası veritabanı tarafından engellenir ve gözlemlenemezdi.
- Para birimi **kuruş cinsinden `BIGINT`** olarak tutulur; ondalık yuvarlama problemleri kapsam dışında bırakılmıştır.

# 9. Proje Yapısı

```text
ledger-race-lab/
├── README.md
├── .gitignore                        # bin/, obj/, results/
├── LedgerRaceLab.sln
├── sql/
│   └── schema.sql
├── src/
│   ├── Ledger.Core/                  # test motoru (Web ve CLI ortak kullanır)
│   │   ├── ITransferStrategy.cs
│   │   ├── Strategies/               # Unsafe, Pessimistic, Atomic, Serializable
│   │   ├── WorkloadGenerator.cs      # seed'li transfer listesi
│   │   ├── BenchmarkRunner.cs        # reset → çalıştır → doğrula → kaydet
│   │   ├── Verifier.cs
│   │   └── Stats.cs                  # yüzdelik hesapları
│   ├── Ledger.Web/                   # ASP.NET Core
│   │   ├── Program.cs                # minimal API uç noktaları, SSE, run guard
│   │   ├── RunnerService.cs          # BackgroundService
│   │   └── wwwroot/index.html        # panel + Chart.js
│   └── Ledger.Bench/                 # CLI: reset | run | report
│       └── Program.cs
├── tests/
│   └── Ledger.Tests/                 # doğruluk testleri (ayrı test veritabanına karşı)
├── results/                          # CSV ve Markdown çıktıları
└── docs/
    ├── ledger-race-lab-dokumantasyon.md
    └── screenshots/
```

# 10. Deney Tasarımı ve Ölçüm Yöntemi

## 10.1 Senaryolar

| Senaryo | Hesap sayısı | Transfer | Eşzamanlılık | Başlangıç bakiyesi | Amaç |
|---------|--------------|----------|--------------|--------------------|------|
| `hot` | 10 | 20.000 | 32 | 100.000 kuruş | Yoğun çakışma: aynı hesaplar sürekli çarpışır |
| `cold` | 10.000 | 20.000 | 32 | 100.000 kuruş | Düşük çakışma: yöntemlerin temel maliyeti |

Transfer tutarları 1–5.000 kuruş aralığında rastgele seçilir; gönderen ve alıcı hesap farklı olmalıdır.

## 10.2 Ölçüm Kuralları

1. **Aynı iş yükü:** Transfer listesi sabit bir seed ile bir kez üretilir ve her mod aynı listeyi çalıştırır.
2. **Sıfırlama:** Her çalıştırmadan önce `transfers` tablosu boşaltılır ve bakiyeler başlangıç değerine getirilir.
3. **Tekrar:** Her mod × senaryo için 1 ısınma çalıştırması (`repeat_index = 0`, istatistiğe katılmaz) ve 3 ölçüm çalıştırması yapılır. Raporlarda medyan değer kullanılır.
4. **Gecikme ölçümü:** Her transferin süresi tekrar denemeler dahil baştan sona `Stopwatch.GetTimestamp()` ile ölçülür.
5. **Derleme:** Ölçümler Release derlemesinde, debugger bağlı olmadan yapılır.
6. **Raporlama kaynağı:** README'deki sonuç tablosu CLI ile alınan (`source = 'cli'`) çalıştırmalardan üretilir. Web paneli gösterim amaçlıdır.
7. **Mod 1 için dürüstlük kuralı:** İlk ölçüm `race_delay_ms = 0` ile yapılır ve sonucu her durumda raporlanır. Hata gözlenmezse gecikme 1 → 5 ms aralığında artırılır ve kullanılan değer açıkça belirtilir.

## 10.3 Uygulama Notları

- **Eşzamanlılık modeli:** `concurrency` kadar worker `Task` başlatılır; worker'lar ortak bir kuyruktan (`Channel<T>` veya `ConcurrentQueue<T>`) transfer çeker. `Parallel.ForEach` ile `async` metotlar birlikte kullanılmamalıdır.
- **Bağlantı havuzu:** Npgsql bağlantı dizesinde `Maximum Pool Size`, `concurrency` değerinden küçük olmamalıdır.
- **Hata sınıflandırması:** `PostgresException.SqlState` değeri `40P01` ise deadlock, `40001` ise serileştirme hatası olarak sayılır. Diğer hatalar `failed` olarak kaydedilir.
- **Tekrar deneme:** Sonlandırılan transaction yeniden kullanılmaz; yeni bir transaction ile tüm adımlar tekrarlanır.
- **Canlı ilerleme:** Runner, tamamlanan transfer sayısını `Interlocked.Increment` ile tutar; SSE uç noktası bu değeri saniyede birkaç kez yayınlar.

# 11. Teslim Edilecekler

1. **GitHub deposu:** Herkese açık, aşamalı commit geçmişine sahip, Bölüm 9'daki yapıda.
2. **Çalışan uygulama:** Web paneli ve CLI; Bölüm 4'teki tüm fonksiyonel gereksinimleri karşılamalıdır.
3. **Otomatik testler:** Mod 2, 3 ve 4 için doğruluk testleri; iş yükü üreticisinin deterministik olduğunu doğrulayan test.
4. **README (proje raporu):**
   - Problem ve amaç (bir paragraf)
   - Kurulum adımları (en fazla 4 komut)
   - Sonuç tablosu: 4 mod × 2 senaryo, donanım ve yazılım sürüm bilgisiyle
   - Hipotezlerle (Bölüm 6.5) karşılaştırma ve yorum
   - Mod 1 kanıtı ve deadlock deneyi sonuçları
   - Bilinen sınırlılıklar (tek makine, ölçüm ortamı)
5. **Görsel materyal:** Web panelinden en az 3 ekran görüntüsü ve tüm modların çalıştırıldığı kısa bir GIF veya video.

# 12. Zaman Planı ve Aşamalar

Her aşamanın sonunda "tamamlanma kriteri" kontrol edilir, değişiklikler commit'lenir ve GitHub'a gönderilir (push). Her aşama birkaç küçük commit'ten oluşmalı ve bir sürüm etiketiyle (`v0.1`, `v0.2` …) kapatılmalıdır. Commit mesajlarında [Conventional Commits](https://www.conventionalcommits.org) biçimi önerilir.

| Hafta | # | Aşama | Tamamlanma kriteri | Örnek commit'ler |
|-------|---|-------|--------------------|------------------|
| 1 | 1 | Depo ve şema | Depo oluşturuldu; `schema.sql` pgAdmin veya `psql` ile hatasız çalışıyor | `chore: init repo` · `feat(db): add schema` |
| 1 | 2 | Çözüm iskeleti + reset | Core, Web, Bench, Tests projeleri derleniyor; CLI `reset` komutu hesapları oluşturuyor; bağlantı dizesi ortam değişkeninden okunuyor | `chore: add solution structure` · `feat(bench): add reset command` |
| 1 | 3 | İş yükü, runner, doğrulayıcı | Aynı seed aynı listeyi üretiyor (test); runner N worker ile çalışıyor; doğrulayıcı üç kontrolü yapıyor | `feat(core): add seeded workload generator` · `feat(core): add runner` · `feat(core): add verifier` |
| 1 | 4 | **Mod 1 (kritik kanıt)** | `hot` senaryosunda 3 çalıştırmanın 3'ünde `money_drift ≠ 0` veya `ledger_mismatches > 0` | `feat(core): add unsafe strategy` · `docs: record mode 1 results` |
| 2 | 5 | Mod 2 + deadlock deneyi | `sorted` sırada tüm kontroller 0; `naive` sırada deadlock > 0 | `feat(core): add pessimistic strategy` · `feat(core): add naive lock order option` |
| 2 | 6 | Mod 3 | Tüm kontroller 0; deadlock 0 | `feat(core): add atomic conditional update strategy` |
| 2 | 7 | Mod 4 | Tüm kontroller 0; tekrar deneme ve `40001` sayıları kaydediliyor | `feat(core): add serializable strategy with retry` |
| 2 | 8 | Sonuç kaydı + CLI raporu | `run --all` 4 mod × 2 senaryo × (1+3) çalıştırmayı tek komutla yapıyor; `report` Markdown/CSV üretiyor | `feat(bench): persist runs` · `feat(bench): add report command` |
| 3 | 9 | Web API | Tüm uç noktalar çalışıyor; eşzamanlı ikinci istek `409` alıyor; SSE ilerleme gönderiyor | `feat(web): add run and reset endpoints` · `feat(web): add SSE progress stream` |
| 3 | 10 | Web paneli | Bölüm 7.3'teki altı bölümün tamamı gerçek verilerle çalışıyor | `feat(web): add control form and live progress` · `feat(web): add charts and results table` |
| 3 | 11 | Testler | Mod 2–4 doğruluk testleri ve determinizm testi geçiyor | `test: add correctness tests for safe strategies` |
| 3 | 12 | README ve teslim | Bölüm 11'deki tüm teslimler hazır | `docs: add results, analysis and screenshots` |

# 13. Değerlendirme Ölçütleri

Proje aşağıdaki ölçütlere göre değerlendirilir (öz değerlendirme için de kullanılabilir):

| Ölçüt | Açıklama | Puan |
|-------|----------|------|
| Mod 1 problem kanıtı | Tutarlılık hatası tekrarlanabilir biçimde gösterildi ve dürüstçe raporlandı | 15 |
| Doğru modlar (2, 3, 4) | Üç modda da tüm doğrulama kontrolleri sıfır; deadlock deneyi yapıldı | 20 |
| Ölçüm metodolojisi | Aynı iş yükü, ısınma, tekrar, medyan; ortam parametreleri kayıtlı | 15 |
| Web paneli | Canlı ilerleme, grafikler, sonuç tablosu ve tek test kuralı çalışıyor | 15 |
| Kod kalitesi ve testler | Ortak arayüz, okunabilir yapı, otomatik testler | 10 |
| README / rapor | Sonuçlar, hipotez karşılaştırması, yorum ve sınırlılıklar | 15 |
| Git kullanımı | Aşamalı, anlamlı commit geçmişi; sürüm etiketleri | 10 |
| **Toplam** | | **100** |

# 14. Kapsam Dışı Konular ve Olası Genişletmeler

Aşağıdaki konular bu projenin kapsamı dışındadır; zaman kalırsa eklenebilir:

- **Mod 5 — İyimser kilitleme:** `version` kolonu; `UPDATE ... WHERE account_id = @id AND version = @v`, 0 satır dönerse tekrar deneme.
- **Idempotency:** Her transfere `request_id` (UUID) ve `UNIQUE` kısıtı eklenerek aynı isteğin iki kez işlenmediğinin gösterilmesi.
- **Sürekli entegrasyon:** GitHub Actions üzerinde PostgreSQL kurulup testlerin her push'ta çalıştırılması.
- **Gerçek dağıtık senaryo:** Birden fazla uygulama örneğinin aynı veritabanına yük uygulaması.

# 15. Kaynaklar

1. PostgreSQL 17 Documentation — Chapter 13: Concurrency Control (Transaction Isolation, Explicit Locking). https://www.postgresql.org/docs/17/mvcc.html
2. PostgreSQL 17 Documentation — Appendix A: PostgreSQL Error Codes. https://www.postgresql.org/docs/17/errcodes-appendix.html
3. Npgsql Documentation. https://www.npgsql.org/doc/
4. Microsoft Learn — ASP.NET Core Minimal APIs. https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis
5. Kleppmann, M. *Designing Data-Intensive Applications*, O'Reilly, 2017 — Bölüm 7: Transactions.
