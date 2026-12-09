# FinSight

Gelir ve giderleri takip etmek, harcamaları analiz etmek ve gelecek ayın bütçesini tahmin etmek için tasarlanan kişisel finans web uygulaması.

> **Durum:** Kimlik doğrulama ve kullanıcı modülleri hazır. Finans modülleri (işlem, kategori, bütçe, analiz) henüz yok.

## Özellikler

**Hazır**

- E-posta ve parola ile kayıt/giriş, e-posta doğrulama (Türkçe doğrulama e-postaları)
- Google ile giriş ve hesap bağlama
- Kısa ömürlü JWT access token + httpOnly cookie'de dönen (rotation) refresh token
- Parola ve e-posta değiştirme, tüm cihazlardan çıkış
- Hesap silme isteği (bekleme süresi, geri alma) ve süresi dolan hesapların otomatik temizliği
- E-postasını 7 gün içinde doğrulamayan hesapların otomatik silinmesi (`ACCOUNT_UNVERIFIED_TTL`)
- Tamamen Türkçe React arayüzü

**Planlanan**

- Gelir ve gider yönetimi, harcama kategorileri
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
| Transaction | Planlanıyor | Gelir ve gider işlemleri |
| Category | Planlanıyor | Kategori yönetimi |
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
│   ├── FinSight.Api/               # Giriş noktası, güvenlik hattı, migration'lar (db/migration)
│   ├── FinSight.SharedKernel/      # Ortak altyapı: ayarlar, kalıcılık, hata biçimi, doğrulama
│   ├── FinSight.Modules.Auth/
│   └── FinSight.Modules.User/
├── tests/
│   ├── FinSight.UnitTests/
│   ├── FinSight.IntegrationTests/
│   └── FinSight.ArchitectureTests/
├── frontend/                       # React uygulaması, nginx.conf, Playwright testleri (e2e/)
├── compose.yaml                    # PostgreSQL, Mailpit, API (ve isteğe bağlı web)
└── .env.example                    # Ayar şablonu (gerçek değerler .env'de, commitlenmez)
```

## Çalıştırma

```bash
cp .env.example .env        # DB_PASSWORD ve JWT_SECRET (openssl rand -base64 48) değerlerini doldurun
docker compose up -d postgres mailpit
dotnet run --project src/FinSight.Api
```

Frontend (geliştirme): `cd frontend && npm ci && npm run dev` (API'ye `/api` yolunu vekiller).

Her şeyi konteynerde çalıştırmak için `docker compose --profile web up --build` (arayüz `http://localhost:3000`; bu durumda `.env` içinde `APP_BASE_URL=http://localhost:3000` ve yerel HTTP için `REFRESH_COOKIE_SECURE=false` olmalı). Gönderilen e-postalar Mailpit'te görünür: `http://localhost:8025`.

Google ile giriş için `GOOGLE_CLIENT_ID` tanımlanmalıdır; tanımsızsa `/api/auth/google` 503 döner, diğer her şey çalışır.

## Test

```bash
dotnet test                              # birim, entegrasyon (PostgreSQL gerekir) ve mimari testleri
cd frontend && npm run test:e2e          # Playwright; kendi API'sini, veritabanını ve mail yakalayıcısını başlatır
```

## Güvenlik notları

- Hız sınırı (rate limit) ve HTTPS/HSTS uygulama içinde yoktur; bunlar dağıtım ortamında (ters vekil/ağ geçidi) yapılandırılmalıdır.
- `compose.yaml` portları yalnızca `127.0.0.1`'e açar; dışarıya açmak için TLS sonlandıran bir vekil kullanın.
