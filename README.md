# FinSight

Gelir ve giderleri takip etmek, harcamaları analiz etmek ve gelecek ayın bütçesini tahmin etmek için tasarlanan kişisel finans web uygulaması.

> **Durum:** Kimlik doğrulama, kullanıcı ve finans (işlem + kategori) modülleri hazır. Bütçe ve analiz henüz yok.

## Özellikler

**Hazır**

- E-posta ve parola ile kayıt/giriş, e-posta doğrulama (Türkçe doğrulama e-postaları)
- Google ile giriş ve hesap bağlama
- Kısa ömürlü JWT access token + httpOnly cookie'de dönen (rotation) refresh token
- Parola ve e-posta değiştirme, tüm cihazlardan çıkış
- Hesap silme isteği (bekleme süresi, geri alma) ve süresi dolan hesapların otomatik temizliği
- E-postasını 7 gün içinde doğrulamayan hesapların otomatik silinmesi (`ACCOUNT_UNVERIFIED_TTL`)
- Gelir ve gider kaydı: ekleme, düzenleme, silme; tarih, tür, kategori ve açıklamaya göre filtreleme
- Kategoriler: varsayılan set, renk ve ikonla özelleştirme, arşivleme
- Aylık özet: gelir, gider, kalan, kategori payları ve önceki ay karşılaştırması
- Bankadan ya da Excel'den CSV ile içe aktarma: önizleme, kategori önerisi, tekrarları atlama, geri alma
- Tamamen Türkçe React arayüzü

**Planlanan**

- Aylık bütçe oluşturma ve geçmiş verilere dayalı tahmin
- Grafiklerle analiz ve raporlama

## Mimari

**Modular Monolith + Layered Architecture:** Uygulama tek parça olarak deploy edilir, iş alanları ayrı modüllere (ayrı proje) bölünür. Her modül kendi içinde katmanlıdır ve ortak bir PostgreSQL veritabanını paylaşır. Modül sınırları ve katman kuralları mimari testlerle (ArchUnitNET) denetlenir.

```text
Modül
├── Controllers   → HTTP isteklerini karşılar
├── Services      → İş kurallarını yürütür
└── Repositories  → Veritabanı erişimini sağlar
```

İstek akışı: **Controller → Service → Repository → PostgreSQL**

| Modül | Durum | Sorumluluk |
|---|---|---|
| Auth | Hazır | Kimlik doğrulama, JWT, refresh token, Google ile giriş, e-posta doğrulama |
| User | Hazır | Profil ve hesap yönetimi |
| Finance | Hazır | Gelir ve gider işlemleri, kategori yönetimi, aylık özet |
| Budget | Planlanıyor | Bütçe yönetimi ve tahmini |
| Analytics | Planlanıyor | Finansal analiz ve raporlama |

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
│   └── FinSight.Modules.Finance/   # Kategoriler, işlemler, aylık özet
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
| `GET /api/transactions?from=&to=&type=&categoryId=&q=&page=&pageSize=` | `{ items, page, pageSize, totalCount }` |
| `GET /api/transactions/{id}` | Tek işlem |
| `POST /api/transactions` | `{ type, amount, occurredOn, categoryId, description? }` → `201` |
| `PATCH /api/transactions/{id}` | Sadece gönderilen alanlar değişir |
| `DELETE /api/transactions/{id}` | `204` |
| `GET /api/transactions/summary?month=YYYY-MM` | Aylık özet |
| `POST /api/transactions/imports/preview` | CSV dosyası (`multipart/form-data`, alan `file`) → önizleme, veritabanına yazmaz |
| `POST /api/transactions/imports` | Önizlemede seçilen satırları aktarır; daha önce aktarılanları atlar |
| `GET /api/transactions/imports` · `DELETE /api/transactions/imports/{id}` | İçe aktarma geçmişi ve geri alma |

İş kuralı hata kodları: `CATEGORY_NAME_TAKEN` (409), `CATEGORY_IN_USE` (409), `CATEGORY_TYPE_MISMATCH` (400), `CATEGORY_ARCHIVED` (400), `CATEGORY_NOT_FOUND` / `TRANSACTION_NOT_FOUND` / `IMPORT_NOT_FOUND` (404).

## Kurulum

Adım adım kurulum, tüm ayarlar ve testler için [SETUP.md](SETUP.md) dosyasına bak. Kısaca:

```bash
cp .env.example .env        # DB_PASSWORD ve JWT_SECRET (openssl rand -base64 48) değerlerini doldur
docker compose up -d postgres mailpit
dotnet run --project src/FinSight.Api
cd frontend && npm ci && npm run dev
```

## Güvenlik notları

- Hız sınırı (rate limit) ve HTTPS/HSTS uygulama içinde yoktur; bunlar dağıtım ortamında (ters vekil/ağ geçidi) yapılandırılmalıdır.
- `compose.yaml` portları yalnızca `127.0.0.1`'e açar; dışarıya açmak için TLS sonlandıran bir vekil kullanın.
