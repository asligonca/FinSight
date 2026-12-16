# FinSight

[![Architecture diagram](https://gitdiagram.com/diagram-badge.svg)](https://gitdiagram.com/asligonca/finsight?utm_source=readme&utm_medium=badge)

Gelir ve giderleri takip etmek, harcamaları analiz etmek ve gelecek ayın bütçesini tahmin etmek için tasarlanan kişisel finans web uygulaması.

| Belge | İçerik |
|---|---|
| [SETUP.md](SETUP.md) | Kurulum, ortam değişkenleri, Docker, testler, ilk kullanım |
| [DECISIONS.md](DECISIONS.md) | Üst seviye tasarım, mantıksal ve fiziksel diyagramlar, mimari kararlar ve gerekçeleri |
| [docs/database/architecture.md](docs/database/architecture.md) | Veri modeli, kısıtlar ve migration'lar |

## Ekran görüntüleri

Görüntüler örnek veri girilmiş bir hesapla alınmıştır.

| | |
|---|---|
| ![Ana sayfa](docs/screenshots/01-ana-sayfa.png) **Ana sayfa (ziyaretçi)** | ![Giriş](docs/screenshots/02-giris.png) **Giriş** |
| ![Kendi verilerim](docs/screenshots/11-ana-sayfa-girisli.png) **Ana sayfa (giriş yapmış)** | ![Ana sayfa özet](docs/screenshots/12-ana-sayfa-verilerim.png) **Ana sayfada kendi bütçe ve harcamaların** |
| ![İşlemler](docs/screenshots/03-islemler.png) **İşlemler** | ![İşlem ekle](docs/screenshots/04-islem-ekle.png) **İşlem ekleme** |
| ![İçe aktar](docs/screenshots/05-ice-aktar.png) **CSV içe aktarma** | ![Önizleme](docs/screenshots/06-ice-aktar-onizleme.png) **İçe aktarma önizlemesi** |
| ![Kategoriler](docs/screenshots/09-kategoriler.png) **Kategoriler** | ![Hesabım](docs/screenshots/10-hesabim.png) **Hesabım** |

**Bütçeler**

![Bütçeler](docs/screenshots/07-butceler.png)

**Analiz ve finansal sağlık puanı**

![Analiz](docs/screenshots/08-analiz.png)

## Özellikler

**Hesap ve güvenlik**

- E-posta ve parola ile kayıt, Türkçe doğrulama e-postası
- Google ile giriş ve mevcut hesaba Google bağlama
- Kısa ömürlü JWT ve httpOnly cookie'de her kullanımda yenilenen refresh token
- Parola ve e-posta değiştirme, tüm cihazlardan çıkış
- Bekleme süreli, geri alınabilir hesap silme; 7 gün içinde doğrulanmayan hesapların otomatik temizlenmesi

**Gelir ve gider takibi**

- İşlem ekleme, düzenleme ve silme; tarih, tür, kategori ve açıklamaya göre filtreleme
- Varsayılan kategoriler; renk ve ikonla özelleştirme, arşivleme
- Aylık özet: gelir, gider, kalan, kategori payları ve önceki ayla karşılaştırma
- Banka ya da Excel'den CSV, .xlsx ve .xls içe aktarma: önizleme, kategori önerisi, tekrar eden satırları atlama ve tek tıkla geri alma
- Banka ekstresini PDF olarak doğrudan içe aktarma: Akbank Axess tam tanınır, diğer bankalar tarih ve tutar içeren satırlardan okunur; kart borcu ödemeleri ve toplamlar atlanır, ekstredeki kart numarasıyla kart otomatik seçilir

**Bütçe ve analiz**

- Kategori bazında aylık bütçe, %80'de uyarı ve aşım bildirimi, önceki aydan kopyalama
- Son 6 ayın ağırlıklı ortalamasıyla gider tahmini ve önerilen bütçe
- 1-24 aylık gelir/gider grafiği, kategori dağılımı, birikim oranı ve öne çıkan değişimler
- 0-100 arası finansal sağlık puanı; her etkenin katkısı ayrı ayrı açıklanır
- Giriş yapan kullanıcının ana sayfasında kendi aylık özeti, son işlemleri ve bütçe durumu

**Arayüz**

- Tamamen Türkçe, masaüstü ve mobil uyumlu React arayüzü
- Klavye ve ekran okuyucu desteği, hareket azaltma tercihine uyum

## Mimari

**Modular Monolith + Layered Architecture:** Uygulama tek parça olarak deploy edilir, iş alanları ayrı modüllere (ayrı proje) bölünür. Her modül kendi içinde katmanlıdır ve ortak bir PostgreSQL veritabanını paylaşır. Modül sınırları ve katman kuralları mimari testlerle (ArchUnitNET) denetlenir.

```text
Modül
├── Controllers   → HTTP isteklerini karşılar
├── Services      → İş kurallarını yürütür
└── Repositories  → Veritabanı erişimini sağlar
```

İstek akışı: **Controller → Service → Repository → PostgreSQL**

| Modül | Sorumluluk |
|---|---|
| Auth | Kimlik doğrulama, JWT, refresh token, Google ile giriş, e-posta doğrulama |
| User | Profil ve hesap yönetimi |
| Finance | Gelir ve gider işlemleri, kategoriler, aylık özet, CSV içe aktarma |
| Budget | Bütçeler ve gider tahmini |
| Analytics | Dönem analizi ve finansal sağlık puanı |

Tasarım diyagramları ve kararların gerekçeleri için [DECISIONS.md](DECISIONS.md) dosyasına bak.

## Teknolojiler

| Alan | Teknoloji |
|---|---|
| Backend | C#, .NET 10, ASP.NET Core Web API, Entity Framework Core |
| Frontend | React 19, Vite (JavaScript) |
| Veritabanı | PostgreSQL 16 (açılışta otomatik uygulanan SQL migration'lar) |
| Kimlik doğrulama | JWT (HS256), Google OAuth 2.0 / OpenID Connect |
| Test | xUnit, gerçek PostgreSQL ile entegrasyon testleri, ArchUnitNET, Playwright (uçtan uca) |

## Proje Yapısı

```text
FinSight/
├── src/
│   ├── FinSight.Api/               # Giriş noktası, güvenlik hattı, migration'lar (Database/Migrations)
│   ├── FinSight.SharedKernel/      # Ortak altyapı: ayarlar, kalıcılık, hata biçimi, doğrulama
│   ├── FinSight.Modules.Auth/
│   ├── FinSight.Modules.User/
│   ├── FinSight.Modules.Finance/   # Kategoriler, işlemler, aylık özet
│   ├── FinSight.Modules.Budget/    # Bütçeler ve tahmin
│   └── FinSight.Modules.Analytics/ # Dönem analizi (kendi tablosu yok)
├── tests/
│   ├── FinSight.UnitTests/
│   ├── FinSight.IntegrationTests/
│   └── FinSight.ArchitectureTests/
├── frontend/                       # React uygulaması, nginx.conf, Playwright testleri (e2e/)
├── compose.yaml                    # PostgreSQL, Mailpit, API (ve isteğe bağlı web)
└── .env.example                    # Ayar şablonu (gerçek değerler .env'de, commitlenmez)
```

## Finans API'si

Bütün uçlar oturum ister ve yalnızca oturumdaki kullanıcının verisine erişir. Başka bir kullanıcının kaydı `404` döner. Tutarlar her zaman pozitiftir; gelir mi gider mi olduğunu `type` (`INCOME` / `EXPENSE`) söyler. Tarihler `YYYY-MM-DD`.

| Uç | Açıklama |
|---|---|
| `GET /api/categories?type=&includeArchived=` | Kategoriler (ilk çağrıda varsayılan set oluşturulur) |
| `POST /api/categories` | `{ name, type, color, icon }` → `201` |
| `PATCH /api/categories/{id}` | `{ name?, color?, icon? }` (tür değişmez) |
| `POST /api/categories/{id}/archive` · `/unarchive` | `204` |
| `DELETE /api/categories/{id}` | `204`; işlemi varsa `409 CATEGORY_IN_USE` |
| `GET /api/transactions?from=&to=&type=&categoryId=&cardId=&q=&page=&pageSize=` | `{ items, page, pageSize, totalCount }` |
| `GET /api/transactions/{id}` | Tek işlem |
| `POST /api/transactions` | `{ type, amount, occurredOn, categoryId, description?, cardId? }` → `201` |
| `PATCH /api/transactions/{id}` | Sadece gönderilen alanlar değişir; `"cardId": null` kartı kaldırır |
| `DELETE /api/transactions/{id}` | `204` |
| `GET /api/transactions/summary?month=YYYY-MM` | Aylık özet |
| `POST /api/transactions/imports/preview` | CSV dosyası (en fazla 1 MB), Excel .xlsx/.xls (en fazla 5 MB) ya da PDF kredi kartı ekstresi (en fazla 5 MB) (`multipart/form-data`, alan `file`, isteğe bağlı `cardId`) → önizleme, veritabanına yazmaz. PDF'ler ilk baytlarından tanınır; desteklenen bankalar `Services/Import/Statements` altındaki `IBankStatementReader` sınıflarıdır |
| `POST /api/transactions/imports` | `{ fileName, rows, cardId? }`; önizlemede seçilen satırları aktarır, daha önce aktarılanları atlar |
| `GET /api/cards` · `GET /api/cards/{id}` | Kartlarım: kullanıcının kartları; güncel bakiye/limit karta bağlı işlemlerden hesaplanır |
| `POST /api/cards` | `{ type: DEBIT\|CREDIT, name, bankName, lastFour?, color, balance?, creditLimit?, availableLimit? }` → `201` |
| `PATCH /api/cards/{id}` | Sadece gönderilen alanlar değişir; silme ucu yoktur |
| `GET /api/transactions/imports` · `DELETE /api/transactions/imports/{id}` | İçe aktarma geçmişi ve geri alma |

İş kuralı hata kodları: `CATEGORY_NAME_TAKEN` / `CARD_NAME_TAKEN` (409), `CATEGORY_IN_USE` (409), `CATEGORY_TYPE_MISMATCH` (400), `CATEGORY_ARCHIVED` (400), `CATEGORY_NOT_FOUND` / `TRANSACTION_NOT_FOUND` / `IMPORT_NOT_FOUND` / `CARD_NOT_FOUND` (404).

Kart bakiyesi ve limitleri bankadan çekilmez; kullanıcı bir başlangıç değeri girer (`amountsUpdatedAt`). Bu andan sonra eklenen ve tarihi o günden eski olmayan, karta bağlı işlemler `currentBalance` / `currentAvailableLimit` değerine yansır (gider düşer, gelir ve iade ekler); `usedAmount` ve `usagePercent` güncel değerden hesaplanır. Yanıtta ayrıca `changeSinceUpdate`, `transactionsSinceUpdate` ve `spentThisMonth` (bu ay karta bağlı giderler, UTC) bulunur. Başlangıç değeri değiştirilince sayaç sıfırlanır. Tam kart numarası, CVV ve PIN saklanmaz; yalnızca isteğe bağlı son 4 hane tutulur. Kart seçilerek yapılan CSV aktarımında parmak izine kart kimliği eklenir, böylece iki farklı karttaki aynı satır mükerrer sayılmaz. Kartsız aktarımın parmak izi değişmemiştir.

## Bütçe ve analiz API'si

Bu iki modül gelir-gider verisini yalnızca Finance modülünün servislerinden okur; Finance tablolarına kendi SQL'leri yoktur. Aylar `YYYY-MM`.

| Uç | Açıklama |
|---|---|
| `GET /api/budgets?month=` | Ayın bütçeleri, harcanan/kalan tutarlar ve bütçesiz harcamalar |
| `GET /api/budgets/{id}` | Tek bütçe |
| `POST /api/budgets` | `{ month, categoryId, amount }` → `201` |
| `PATCH /api/budgets/{id}` | `{ amount }` |
| `DELETE /api/budgets/{id}` | `204` |
| `POST /api/budgets/copy` | `{ from, to }` → `{ copied, skipped }`; var olan bütçeleri ve arşivdeki kategorileri atlar |
| `GET /api/budgets/forecast?month=` | Kategori bazında gider tahmini ve önerilen bütçe |
| `GET /api/analytics/overview?to=&months=` | `to` ayında biten 1-24 aylık (varsayılan 6) analiz |
| `GET /api/analytics/health?month=` | Ayın finansal sağlık puanı, seviyesi ve etken bazında açıklaması |

- **Bütçe durumu:** `OK` (%80'in altı), `WARNING` (%80-100), `EXCEEDED` (limit aşıldı).
- **Tahmin:** Önceki 6 tamamlanmış aydan işlem girilmiş olanların ağırlıklı ortalaması. En eski ayın ağırlığı 1, sonraki her ayınki 1 fazladır. İçinde bulunulan ay yarım olduğu için hesaba katılmaz. Önerilen bütçe, tahminin 10 TL'ye yukarı yuvarlanmış halidir.
- **Sağlık puanı:** Son 4 aydan hesaplanır. Birikim oranı %40, harcama istikrarı, gider eğilimi ve kategori dengesi %20'şer ağırlıktadır; ölçülemeyen etkenin ağırlığı diğerlerine dağıtılır. Ayda işlem ya da gelir yoksa puan verilmez. Ayrıntı: [DECISIONS.md](DECISIONS.md#415-finansal-sağlık-puanı-kural-tabanlı-hesap).
- **Artış uyarısı:** Kategorinin son aydaki harcaması, dönemdeki önceki ayların ortalamasından en az %25 ve 100 TL fazlaysa çıkar; en az iki önceki ay gerekir.

İş kuralı hata kodları: `BUDGET_NOT_FOUND` (404), `BUDGET_ALREADY_EXISTS` (409), `BUDGET_CATEGORY_NOT_EXPENSE` (400), `CATEGORY_ARCHIVED` (400).

## Kurulum

Gereksinimler: .NET 10 SDK, Node.js 20+, Docker. Adım adım kurulum, tüm ayarlar ve sorun giderme için [SETUP.md](SETUP.md) dosyasına bak. Kısaca:

```bash
cp .env.example .env        # DB_PASSWORD ve JWT_SECRET (openssl rand -base64 48) değerlerini doldur
docker compose up -d postgres mailpit
dotnet run --project src/FinSight.Api
cd frontend && npm ci && npm run dev
```

Arayüz http://localhost:5173, doğrulama e-postaları Mailpit'te (http://localhost:8025) açılır.

## Testler

```bash
dotnet test
cd frontend && npm run test:e2e
```

| Katman | Ne doğrular |
|---|---|
| Birim | Servis kuralları, tahmin ve sağlık puanı hesapları, CSV ayrıştırma |
| Entegrasyon | API uçları, yetkilendirme, veritabanı kısıtları ve migration'lar (gerçek PostgreSQL) |
| Mimari | Modül ve katman sınırları (ArchUnitNET) |
| Uçtan uca | Kayıt, doğrulama, işlem, içe aktarma, bütçe ve analiz akışları (Playwright) |

## Güvenlik notları

- Hız sınırı (rate limit) ve HTTPS/HSTS uygulama içinde yoktur; bunlar dağıtım ortamında (ters vekil/ağ geçidi) yapılandırılmalıdır.
- `compose.yaml` portları yalnızca `127.0.0.1`'e açar; dışarıya açmak için TLS sonlandıran bir vekil kullanın.
