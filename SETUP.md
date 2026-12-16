# FinSight Kurulum Rehberi

Bu rehber FinSight'ı kendi bilgisayarında sıfırdan çalıştırmak için gereken her adımı anlatır: API (ASP.NET Core), veritabanı (PostgreSQL), e-posta yakalayıcı (Mailpit) ve React arayüzü.

Aksi belirtilmedikçe bütün komutlar deponun kök dizininden (`FinSight/`) çalıştırılır.

## Hızlı başlangıç

Docker ve .NET SDK kuruluysa beş komutla açılır:

```bash
cp .env.example .env        # DB_PASSWORD ve JWT_SECRET değerlerini doldur
docker compose up -d postgres mailpit
dotnet run --project src/FinSight.Api
cd frontend && npm ci && npm run dev
```

Ardından http://localhost:5173 adresini aç. Ayrıntılar aşağıda.

## 1. Gereksinimler

| Araç | Sürüm | Not |
|---|---|---|
| .NET SDK | 10.0.100 veya üstü | `global.json` sürümü sabitler |
| Node.js | 20 veya üstü | Arayüz ve uçtan uca testler için |
| Docker + Docker Compose | Güncel | PostgreSQL ve Mailpit için (isteğe bağlı ama önerilir) |
| PostgreSQL | 16 | Docker kullanmayacaksan yerel kurulum |

Kontrol:

```bash
dotnet --version
node --version
docker compose version
```

## 2. Depoyu al

```bash
git clone https://github.com/asligonca/FinSight.git
cd FinSight
```

## 3. Ortam değişkenleri (.env)

```bash
cp .env.example .env
```

`.env` dosyasında en az şu iki değeri doldur:

- `DB_PASSWORD`: PostgreSQL parolası (Docker kullanıyorsan istediğin bir değer; aynı değer veritabanı konteynerine de verilir).
- `JWT_SECRET`: Base64 kodlu, çözüldüğünde en az 32 bayt olan gizli anahtar. Üretmek için:

```bash
openssl rand -base64 48
```

`.env` dosyası commitlenmez. Hem `docker compose` hem de API aynı dosyayı okur; aynı adlı ortam değişkenleri `.env` içindeki değerleri ezer.

### Tüm ayarlar

| Değişken | Varsayılan | Açıklama |
|---|---|---|
| `DB_URL` | `postgresql://localhost:5432/finsight` | `postgresql://kullanici:parola@host:port/veritabani?sslmode=require` biçiminde adres ya da Npgsql bağlantı dizesi |
| `DB_USERNAME` | `postgres` | Veritabanı kullanıcısı (adresteki kullanıcıyı ezer) |
| `DB_PASSWORD` | zorunlu | Veritabanı parolası |
| `JWT_SECRET` | zorunlu | Base64, en az 32 bayt |
| `JWT_ACCESS_TOKEN_TTL` | `5m` | Erişim anahtarının ömrü |
| `REFRESH_TOKEN_TTL` | `14d` | Yenileme anahtarının (kayan) ömrü |
| `REFRESH_TOKEN_ABSOLUTE_TTL` | `30d` | Bir oturum ailesinin mutlak üst sınırı |
| `REFRESH_TOKEN_CLEANUP_CRON` | `0 30 3 * * *` | Süresi dolan anahtarların temizliği (6 alanlı cron, `-` kapatır) |
| `REFRESH_COOKIE_SECURE` | `true` | HTTPS dışında (ör. Safari ile http://localhost) `false` yap |
| `REFRESH_COOKIE_SAME_SITE` | `Strict` | Arayüz ve API farklı sitedeyse `None` |
| `APP_BASE_URL` | `http://localhost:8080` | E-postalardaki doğrulama bağlantıları bu adresle kurulur |
| `SERVER_PORT` | `8080` | API portu |
| `EMAIL_VERIFICATION_TOKEN_TTL` | `24h` | Doğrulama bağlantısının ömrü |
| `EMAIL_VERIFICATION_RESEND_COOLDOWN` | `60s` | Yeniden gönderme bekleme süresi |
| `ACCOUNT_UNVERIFIED_TTL` | `7d` | E-postasını hiç doğrulamayan hesaplar bu süre sonunda silinir |
| `ACCOUNT_DELETION_GRACE` | `30d` | Silme isteğinden sonra geri alma süresi |
| `ACCOUNT_PURGE_CRON` | `0 0 3 * * *` | Hesap temizliği zamanlaması (`-` kapatır) |
| `MAIL_HOST` / `MAIL_PORT` | `localhost` / `1025` | SMTP sunucusu (varsayılan Mailpit) |
| `MAIL_USERNAME` / `MAIL_PASSWORD` | boş | SMTP kimlik bilgileri |
| `MAIL_SMTP_AUTH` / `MAIL_SMTP_STARTTLS` | `false` | Yalnızca `true` yazılırsa açılır |
| `MAIL_FROM` / `MAIL_FROM_NAME` | `no-reply@finsight.local` / `FinSight` | Gönderen adres ve ad |
| `GOOGLE_CLIENT_ID` | boş | Google ile giriş; boşsa `/api/auth/google` 503 döner, diğer her şey çalışır |
| `FINSIGHT_MIGRATE` | `true` | Açılışta veritabanı migration'larını uygula |
| `FINSIGHT_SCHEMA_VALIDATE` | `false` | Açılışta şemayı EF modeliyle karşılaştır |

Gmail ile gerçek e-posta göndermek için örnek:

```dotenv
MAIL_HOST=smtp.gmail.com
MAIL_PORT=587
MAIL_USERNAME=adresin@gmail.com
MAIL_PASSWORD=uygulama_sifresi
MAIL_SMTP_AUTH=true
MAIL_SMTP_STARTTLS=true
MAIL_FROM=adresin@gmail.com
```

## 4. Veritabanı ve e-posta yakalayıcıyı başlat

```bash
docker compose up -d postgres mailpit
```

- PostgreSQL: `localhost:5432`, veritabanı `finsight`
- Mailpit arayüzü: http://localhost:8025 (gönderilen tüm e-postalar burada görünür)

Docker kullanmıyorsan yerel PostgreSQL'de `finsight` adlı bir veritabanı oluştur ve `.env` içindeki `DB_URL`, `DB_USERNAME`, `DB_PASSWORD` değerlerini ona göre düzenle.

## 5. API'yi çalıştır

```bash
dotnet run --project src/FinSight.Api
```

İlk açılışta SQL dosyaları 0011_add_budget_integrity.sql dahil sırayla uygulanır ve sonuçlar `schema_migrations` tablosuna yazılır. Mevcut Finance veritabanlarında önce [0008 geçiş kontrollerini](docs/database/architecture.md) çalıştırın. 0010 uygulandıysa [bütçe geçiş kontrolünü](docs/database/architecture.md#bütçe-bütünlüğü) de yapın. Başlangıcı doğrulamak için aşağıdaki komutu kullanın.

```bash
curl http://localhost:8080/api/health
```

## 6. Arayüzü çalıştır

```bash
cd frontend
npm ci
npm run dev
```

Arayüz http://localhost:5173 adresinde açılır ve `/api` isteklerini `http://localhost:8080`'e yönlendirir. API başka bir adresteyse `VITE_API_TARGET` ile değiştir. Google ile giriş düğmesi için arayüze de aynı istemci kimliğini ver:

```bash
VITE_GOOGLE_CLIENT_ID=1234567890-abc.apps.googleusercontent.com npm run dev
```

## 7. Her şeyi Docker ile çalıştırmak

```bash
docker compose --profile web up --build
```

- Arayüz: http://localhost:3000 (nginx, `/api` isteklerini API konteynerine iletir)
- Bu durumda `.env` içinde `APP_BASE_URL=http://localhost:3000` olmalı.
- HTTPS olmadan yerelde deniyorsan `REFRESH_COOKIE_SECURE=false` yap.

## 8. Testler

Birim, entegrasyon ve mimari testleri:

```bash
dotnet test
```

Entegrasyon testleri gerçek bir PostgreSQL ister. Varsayılan bağlantı `Host=localhost;Username=postgres;Password=postgres`; farklıysa:

```bash
FINSIGHT_TEST_PG="Host=localhost;Username=postgres;Password=parolan" dotnet test
```

Uçtan uca (Playwright) testler kendi API'sini, mail yakalayıcısını ve arayüz sunucusunu başlatır:

```bash
cd frontend
npx playwright install chromium
npm run test:e2e
```

Bu testler `finsight_e2e` adlı ayrı bir veritabanı kullanır; bağlantı `E2E_PG_HOST`, `E2E_PG_PORT`, `E2E_PG_USER`, `E2E_PG_PASSWORD` değişkenleriyle değiştirilebilir.

## 9. İlk kullanım

1. http://localhost:5173 adresinde **Ücretsiz hesap aç** ile kaydol.
2. Doğrulama e-postasını Mailpit'te (http://localhost:8025) aç ve bağlantıya tıkla.
3. Giriş yap. Varsayılan kategoriler (Market, Kira, Maaş, Ek gelir...) ilk kullanımda otomatik oluşturulur.
4. **İşlemler** sayfasından işlem ekle ya da **İçe aktar** ile CSV yükle. Örnek dosyayı içe aktarma penceresinden indirebilirsin.
5. **Bütçeler** sayfasında kategori limitleri koy, **Analiz** sayfasında aylık grafikleri ve finansal sağlık puanını gör.

## 10. Sık karşılaşılan sorunlar

| Belirti | Çözüm |
|---|---|
| API açılmıyor, `JWT_SECRET` hatası | Değer Base64 olmalı ve çözüldüğünde en az 32 bayt vermeli (`openssl rand -base64 48`) |
| `Required setting DB_PASSWORD is not set` | `.env` dosyası proje kökünde mi, `DB_PASSWORD` dolu mu kontrol et |
| Giriş sonrası oturum hemen düşüyor | HTTP üzerinde çalışıyorsan `REFRESH_COOKIE_SECURE=false` yap |
| Doğrulama e-postası gelmiyor | Mailpit'i (http://localhost:8025) kontrol et; gerçek SMTP için `MAIL_*` ayarlarını doldur |
| Google düğmesi "kullanılamıyor" diyor | API'de `GOOGLE_CLIENT_ID`, arayüzde `VITE_GOOGLE_CLIENT_ID` tanımlı olmalı |
| `relation "users" already exists` ya da migration checksum hatası | Geçişi durdurun. Bağlantı hedefi ile `schema_migrations` geçmişini kontrol edin. Verileri ve geçmişi koruyarak [şema sürümlerini karşılaştırın](docs/database/architecture.md). |
