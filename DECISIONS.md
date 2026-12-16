# FinSight: Tasarım ve Mimari Kararlar

Bu belge FinSight'ın üst seviye tasarımını, mantıksal ve fiziksel mimarisini ve geliştirme sırasında alınan kararları gerekçeleriyle anlatır. Kurulum için [SETUP.md](SETUP.md), veritabanı ayrıntıları için [docs/database/architecture.md](docs/database/architecture.md) dosyasına bakın.

## 1. Üst Seviye Tasarım

### 1.1 Amaç

FinSight, bireysel kullanıcıların gelir ve giderlerini kaydettiği, harcamalarını kategorilere göre izlediği, aylık bütçe koyduğu ve geçmiş verisinden gelecek ayı tahmin ettiği bir kişisel finans web uygulamasıdır. Banka bağlantısı istemez; veri elle ya da CSV ile girilir.

### 1.2 Kapsam

| Alan | Kullanıcının yapabildikleri |
|---|---|
| Kimlik doğrulama | E-posta ve parola ile kayıt, e-posta doğrulama, giriş, Google ile giriş ve hesap bağlama, oturum yenileme, tüm cihazlardan çıkış |
| Hesap | Profil düzenleme, parola ve e-posta değiştirme, hesap silme isteği ve geri alma |
| İşlemler | Gelir ve gider ekleme, düzenleme, silme; aya, türe, kategoriye ve açıklamaya göre filtreleme |
| Kategoriler | Varsayılan set, renk ve ikonla özelleştirme, arşivleme |
| İçe aktarma | CSV önizleme, kategori önerisi, tekrar eden satırları atlama, içe aktarmayı geri alma |
| Bütçe | Kategori bazında aylık limit, uyarı ve aşım durumu, önceki aydan kopyalama, tahmine dayalı bütçe önerisi |
| Analiz | 1-24 aylık gelir/gider grafiği, kategori dağılımı, birikim oranı, öne çıkan değişimler, finansal sağlık puanı |

### 1.3 Bileşenler

| Bileşen | Teknoloji | Sorumluluk |
|---|---|---|
| Web arayüzü | React 19, Vite 7, React Router | Türkçe tek sayfa uygulama; API'yi `/api` altından çağırır |
| API | ASP.NET Core (.NET 10) | Tüm iş kuralları; modüllere bölünmüş tek uygulama |
| Veritabanı | PostgreSQL 16 | Tüm kalıcı veri; bütünlük kuralları kısıt ve trigger'larla |
| E-posta | SMTP (geliştirmede Mailpit) | Doğrulama ve e-posta değişikliği bildirimleri |
| Google | OpenID Connect | İsteğe bağlı Google ile giriş (ID token doğrulama) |

### 1.4 Temel akışlar

**Kayıt ve doğrulama:** Kullanıcı kaydolur → `users` satırı ve tek kullanımlık doğrulama anahtarı aynı transaction'da yazılır → transaction commit olduktan sonra domain event ile doğrulama e-postası gönderilir → kullanıcı bağlantıyı açıp onaylar.

**Oturum:** Giriş başarılıysa API 5 dakikalık bir JWT access token döner ve httpOnly bir cookie'de refresh token bırakır. Arayüz access token'ı süresi dolmadan sessizce yeniler; her yenilemede refresh token döner (rotation). Kullanılmış bir refresh token tekrar gelirse o oturum ailesinin tamamı iptal edilir.

**İşlem ekleme:** Arayüz `POST /api/transactions` çağırır → Finance servisi kategori sahipliğini, türünü ve arşiv durumunu doğrular → veritabanı aynı kuralları kısıt ve trigger'la ikinci kez uygular → bütçe ve analiz ekranları bu veriyi bir sonraki okumada görür.

**CSV içe aktarma:** Dosya önce `preview` ucuna gider ve hiçbir şey yazılmaz. Kullanıcı satırları ve kategorileri onaylar, `imports` ucu seçilen satırları tek transaction'da yazar. Her satırın parmak izi saklandığı için aynı dosya tekrar yüklenince daha önce aktarılanlar atlanır. Geri alma o içe aktarmanın bütün işlemlerini siler.

## 2. Mantıksal Tasarım Diyagramı

Uygulama, tek parça çalışan ama iş alanlarına göre ayrı projelere bölünmüş bir **modular monolith**'tir. Her modül kendi içinde katmanlıdır: Controller → Service → Repository.

```mermaid
flowchart TB
    subgraph Client["Tarayıcı"]
        UI["React arayüzü<br/>sayfalar, auth bağlamı, api.js"]
    end

    subgraph Api["FinSight.Api (tek süreç)"]
        direction TB
        Pipeline["İstek hattı<br/>yol filtresi, güvenlik başlıkları,<br/>ProblemDetails, JWT doğrulama"]

        subgraph Modules["Modüller"]
            direction LR
            Auth["Auth<br/>giriş, JWT, refresh token,<br/>Google, e-posta doğrulama"]
            User["User<br/>profil, hesap silme"]
            Finance["Finance<br/>kategoriler, işlemler,<br/>aylık özet, CSV içe aktarma"]
            Budget["Budget<br/>bütçeler, tahmin"]
            Analytics["Analytics<br/>dönem analizi,<br/>sağlık puanı"]
        end

        Kernel["SharedKernel<br/>ayarlar, DbContext, UnitOfWork,<br/>domain event'ler, migration, cron, hata biçimi"]
    end

    DB[("PostgreSQL")]
    SMTP["SMTP sunucusu"]
    Google["Google OIDC"]

    UI -- "HTTPS /api (JSON)" --> Pipeline
    Pipeline --> Auth & User & Finance & Budget & Analytics
    Auth -- "servis arayüzü" --> User
    Budget -- "servis arayüzü" --> Finance
    Analytics -- "servis arayüzü" --> Finance
    Auth & User & Finance & Budget --> Kernel
    Analytics --> Kernel
    Kernel --> DB
    Auth -. "doğrulama e-postası" .-> SMTP
    Auth -. "ID token anahtarları" .-> Google
```

### 2.1 Modül içi katmanlar

```mermaid
flowchart LR
    C["Controllers<br/>HTTP, istek ayrıştırma"] --> S["Services<br/>iş kuralları, transaction"]
    S --> R["Repositories<br/>EF Core sorguları"]
    R --> E["Entities<br/>internal, public setter yok"]
    C -. "yalnızca" .-> D["Dtos"]
    S --> D
```

### 2.2 Modüller arası kurallar

Bu kurallar `FinSight.ArchitectureTests` içinde ArchUnitNET ile denetlenir; ihlal eden kod derlenir ama test kırılır.

| Kural | Neden |
|---|---|
| Her modülün dışarıya açık tek girişi `ModuleRegistration` ve servis arayüzleridir | Modülün iç yapısı değişince diğerleri etkilenmez |
| Entity ve repository'ler `internal` | Başka modül başkasının tablosuna doğrudan erişemez |
| Controller'lar DbContext'e ve repository'lere dokunmaz | İş kuralı servis katmanında toplanır |
| Budget ve Analytics, Finance'e yalnızca Dtos, Services ve Exceptions üzerinden bağlanır | Finance'in tablo yapısı bu modüllerden gizli kalır |
| Budget ve Analytics birbirine bağlı değildir; Finance ikisini de bilmez | Bağımlılık tek yönlü kalır, döngü oluşmaz |
| User modülü Auth'u bilmez | Kimlik doğrulama değişse de profil modülü etkilenmez |
| SharedKernel hiçbir modüle bağlı değildir | Ortak altyapı modüllere sızmaz |

### 2.3 Veri modeli

```mermaid
erDiagram
    users ||--o{ user_identities : "Google bağlantısı"
    users ||--o{ email_verification_tokens : ""
    users ||--o{ refresh_tokens : "oturum ailesi"
    users ||--o{ categories : ""
    users ||--o{ transactions : ""
    users ||--o{ transaction_imports : ""
    users ||--o{ budgets : ""
    categories ||--o{ transactions : "aynı kullanıcı ve tür"
    categories ||--o{ budgets : "yalnızca gider"
    transaction_imports ||--o{ transactions : "IMPORT kaynaklı"

    users {
        bigint id PK
        varchar email
        varchar password_hash
        boolean email_verified
        timestamptz deleted_at
    }
    categories {
        bigint id PK
        bigint user_id FK
        varchar name
        varchar type
        varchar color
        varchar icon
        timestamptz archived_at
    }
    transactions {
        bigint id PK
        bigint user_id FK
        bigint category_id FK
        varchar type
        numeric amount
        date occurred_on
        varchar source
        bigint import_id FK
        varchar import_fingerprint
    }
    transaction_imports {
        bigint id PK
        bigint user_id FK
        varchar file_name
        int row_count
    }
    budgets {
        bigint id PK
        bigint user_id FK
        bigint category_id FK
        date month
        numeric amount
    }
    refresh_tokens {
        bigint id PK
        bigint user_id FK
        uuid family_id
        varchar token_hash
        timestamptz expires_at
        timestamptz revoked_at
    }
```

Analytics modülünün kendi tablosu yoktur; her şeyi Finance servislerinden okuyup hesaplar.

## 3. Fiziksel Deployment Diyagramı

`compose.yaml` ile dört konteyner ayağa kalkar. Portlar yalnızca `127.0.0.1`'e açılır; dışarıya açmak için önüne TLS sonlandıran bir ters vekil konmalıdır.

```mermaid
flowchart LR
    Browser["Kullanıcının tarayıcısı"]

    subgraph Host["Sunucu / geliştirici makinesi (Docker)"]
        direction LR
        Proxy["Ters vekil (TLS, HSTS, rate limit)<br/>üretimde eklenir"]
        Web["finsight-web<br/>nginx-unprivileged<br/>React build + /api yönlendirme<br/>127.0.0.1:3000 → 8080"]
        ApiC["finsight-api<br/>ASP.NET Core, .NET 10<br/>127.0.0.1:8080"]
        Pg[("finsight-postgres<br/>PostgreSQL 16<br/>127.0.0.1:5432<br/>pgdata volume")]
        Mail["finsight-mailpit<br/>SMTP 1025, arayüz 8025<br/>(yalnızca geliştirme)"]
    end

    Google["Google OIDC<br/>accounts.google.com"]
    RealSmtp["Gerçek SMTP<br/>(üretimde, ör. Gmail)"]

    Browser -- HTTPS --> Proxy
    Proxy -- HTTP --> Web
    Web -- "/api/*" --> ApiC
    ApiC -- "TCP 5432, Npgsql" --> Pg
    ApiC -- "SMTP" --> Mail
    ApiC -. "üretimde" .-> RealSmtp
    ApiC -. "imza anahtarları" .-> Google
```

| Ortam | Nasıl çalışır |
|---|---|
| Yerel geliştirme | PostgreSQL ve Mailpit Docker'da; API `dotnet run`, arayüz `npm run dev` (Vite, 5173) ve `/api` isteklerini 8080'e iletir |
| Tam Docker | `docker compose --profile web up --build`; arayüz nginx'te (3000), API ve veritabanı konteynerde |
| Üretim önerisi | Aynı imajlar, önde TLS sonlandıran vekil, gerçek SMTP, `REFRESH_COOKIE_SECURE=true`, gizli değerler ortam değişkeni ya da secret store ile |
| Testler | Entegrasyon testleri her test için ayrı bir PostgreSQL veritabanı açar; Playwright kendi API'sini, SMTP yakalayıcısını ve arayüzünü `finsight_e2e` veritabanıyla başlatır |

API konteyneri root olmayan kullanıcıyla (`$APP_UID`), arayüz ise `nginx-unprivileged` imajıyla çalışır. Açılışta bekleyen SQL migration'ları otomatik uygulanır (`FINSIGHT_MIGRATE=true`).

## 4. Çözüm Mimarisi ve Kararlar

Her karar için seçilen yol, gerekçesi ve değerlendirilen alternatif verilmiştir.

### 4.1 Modular monolith

- **Karar:** Tek deploy edilen bir API; Auth, User, Finance, Budget ve Analytics ayrı .NET projeleri.
- **Gerekçe:** Tek kişilik ya da küçük ekip için mikroservislerin ağ, dağıtık transaction ve operasyon yükü gereksiz. Modül sınırları yine de ayrı projeler ve mimari testlerle korunduğu için ileride bir modül ayrı servise çıkarılabilir.
- **Alternatif:** Mikroservisler (fazla operasyon yükü); tek projede klasörlerle ayrım (sınırlar derleyici ve testlerle korunamaz).

### 4.2 Modül başına katmanlı yapı ve sınırların testle korunması

- **Karar:** Her modül Controllers / Services / Repositories / Entities / Dtos / Exceptions katmanlarına ayrılır. Sınırlar ArchUnitNET testleriyle denetlenir.
- **Gerekçe:** Kural yazılı bir dokümanda kalırsa zamanla aşınır; test olarak durduğunda ihlal CI'da yakalanır. Testlerden biri bilerek ihlal üreterek kuralların gerçekten çalıştığını kanıtlar (`NegativeControl_ruleDetectsRealViolation`).

### 4.3 Modüller arası iletişim: servis arayüzleri

- **Karar:** Budget ve Analytics, Finance verisini `ITransactionService` gibi public arayüzlerden okur; Finance tablolarına SQL yazmaz. Analytics'in kendi tablosu yoktur.
- **Gerekçe:** Finance'in şeması değişse de bağımlı modüller yalnızca sözleşmeye bağlıdır. Analiz sonuçları her istekte hesaplanır; ayrı bir özet tablosu tutmak senkronizasyon hatası riski getirirdi ve veri hacmi kişisel kullanım için küçük.
- **Bedel:** Analiz isteği seçilen ay sayısı kadar aylık özet okur. 24 aya kadar sınırlandırıldı.

### 4.4 Tek PostgreSQL veritabanı

- **Karar:** Tüm modüller tek veritabanını ve tek `DbContext`'i paylaşır; her modül kendi entity yapılandırmasını kaydeder (`ModelAssemblyRegistry`).
- **Gerekçe:** Kategori silinince bütçenin de silinmesi gibi modüller arası tutarlılık tek transaction'da sağlanabiliyor. Tablo erişimi yine modülün repository'leriyle sınırlı.
- **Neden PostgreSQL:** `numeric` para tipi, kısmi benzersiz indeksler (yalnızca arşivlenmemiş kategoriler), trigger'lar ve güçlü transaction desteği.

### 4.5 Elle yazılmış SQL migration'ları

- **Karar:** EF Core migration'ları yerine `Database/Migrations` altında sıralı SQL dosyaları. `MigrationRunner` her dosyayı ve geçmiş kaydını aynı transaction'da uygular, checksum saklar.
- **Gerekçe:** Bütünlük kurallarının bir kısmı (birleşik yabancı anahtarlar, trigger'lar, kısmi indeksler) EF modeliyle ifade edilemiyor. SQL dosyası gözden geçirmesi kolay ve veritabanında ne olacağı açık. Checksum, uygulanmış bir dosyanın sonradan değiştirilmesini yakalar.
- **Güvence:** `SchemaValidator` açılışta EF modelinin kolonlarla uyumunu kontrol edebilir; `FinanceSchemaTests` kısıtları gerçek PostgreSQL'de dener.

### 4.6 Veri bütünlüğü hem uygulamada hem veritabanında

- **Karar:** "İşlemin kategorisi aynı kullanıcıya ve aynı türe ait olmalı", "arşivlenmiş kategoriye yeni işlem eklenemez", "içe aktarılmış işlemin kaynağı değiştirilemez" gibi kurallar hem servis katmanında hem veritabanında uygulanır.
- **Gerekçe:** Servis katmanı kullanıcıya anlaşılır hata kodu döner (`CATEGORY_ARCHIVED` gibi). Veritabanı kuralı ise eşzamanlı isteklerde ya da servis atlanırsa son savunma hattıdır. Veritabanından gelen ihlaller de aynı API hata koduna çevrilir.

### 4.7 Para ve tarih temsili

- **Karar:** Tutarlar `numeric(14,2)` ve her zaman pozitif; gelir mi gider mi olduğunu `type` alanı söyler. Günler `date`, aylar `YYYY-MM` (`YearMonth` değer tipi).
- **Gerekçe:** Kayan noktalı sayılarla kuruş hatası olmaz. İşaretli tutar yerine ayrı tür alanı, "gider ama artı tutar" gibi tutarsız durumları imkânsız kılar ve filtrelemeyi kolaylaştırır.

### 4.8 Kimlik doğrulama: kısa ömürlü JWT + dönen refresh token

- **Karar:** 5 dakikalık HS256 access token; httpOnly, `SameSite=Strict`, `/api/auth` yoluna kısıtlı cookie'de refresh token. Her yenilemede refresh token değişir; bir aileye mutlak 30 gün üst sınır. Parolalar BCrypt ile saklanır, refresh token'ların yalnızca özeti tutulur.
- **Gerekçe:** Access token çalınsa bile kısa sürede geçersizleşir. Refresh token JavaScript'ten okunamaz. Kullanılmış bir refresh token'ın tekrar gelmesi çalınma belirtisi sayılır ve tüm oturum ailesi iptal edilir.
- **Alternatif:** Sunucu tarafı oturum (her istekte veritabanı okuması); uzun ömürlü tek JWT (iptal edilemez).

### 4.9 Google ile giriş

- **Karar:** Arayüz Google'dan ID token alır, API imzayı Google'ın açık anahtarlarıyla doğrular. `GOOGLE_CLIENT_ID` tanımlı değilse yalnızca bu uç `503` döner; uygulamanın geri kalanı çalışır.
- **Gerekçe:** Google'a bağımlılık isteğe bağlı kalır; yerel geliştirme Google hesabı gerektirmez.

### 4.10 E-posta: domain event ve commit sonrası gönderim

- **Karar:** Servisler `VerificationEmailRequested` gibi olayları yükseltir; `UnitOfWork` bunları kuyruğa alır ve yalnızca transaction commit olduktan sonra dağıtır. E-postalar Razor şablonlarıyla HTML olarak üretilir, MailKit ile gönderilir.
- **Gerekçe:** Geri alınan bir kayıt için e-posta gitmez. Şablonlar kodla birlikte derlenir, Türkçe metin ve düzen tek yerde durur.
- **Bedel:** SMTP o anda erişilemezse e-posta kaybolur (kalıcı outbox yok); kullanıcı "yeniden gönder" ile tekrar ister. Kişisel ölçekte kabul edilebilir bulundu.

### 4.11 Zamanlanmış işler

- **Karar:** Süresi dolan refresh token'ların ve süresi dolan/doğrulanmamış hesapların temizliği uygulama içindeki cron tabanlı arka plan servisleriyle (`CronBackgroundService`) yapılır; zamanlamalar ortam değişkeniyle değiştirilebilir ya da `-` ile kapatılabilir.
- **Gerekçe:** Ayrı bir zamanlayıcı servisi (Hangfire, Quartz, harici cron) gerektirmez.

### 4.12 Tek tip hata biçimi

- **Karar:** Tüm hatalar RFC 7807 ProblemDetails olarak döner; iş kuralı ihlallerinde makine tarafından okunabilir bir `code` (`BUDGET_ALREADY_EXISTS` gibi), doğrulama hatalarında alan bazlı mesajlar bulunur. Modüller kendi exception'larını `AddExceptionProblem` ile kaydeder.
- **Gerekçe:** Arayüz hata koduna göre Türkçe mesaj seçer (`frontend/src/errors.js`); API metni değişse de arayüz bozulmaz.

### 4.13 CSV içe aktarma: önizle, onayla, geri al

- **Karar:** İki adımlı akış (önizleme veritabanına yazmaz), satır parmak iziyle tekrar tespiti, içe aktarma kaydıyla toplu geri alma.
- **Gerekçe:** Banka ekstreleri hatalı ya da tekrarlı olabilir; kullanıcı neyin yazılacağını görmeden veri değişmemeli. Yanlış dosya yüklenirse tek tıkla geri alınabilmeli.
- **Alternatif:** PDF ekstre okuma (bankaya göre değişen düzen, kırılgan) ve açık bankacılık (lisans gerektirir, "banka şifresi istemez" ilkesine aykırı) bu aşamada kapsam dışı bırakıldı.

### 4.14 Bütçe tahmini: ağırlıklı ortalama

- **Karar:** Kategori bazında, işlem girilmiş son 6 tamamlanmış ayın ağırlıklı ortalaması; en eski ayın ağırlığı 1, sonrakiler birer artar. İçinde bulunulan ay yarım olduğu için dışarıda kalır. Önerilen bütçe tahminin 10 TL'ye yukarı yuvarlanmış hali.
- **Gerekçe:** Açıklanabilir, deterministik ve test edilebilir. Yakın aylar daha çok etkiler ama tek bir sıra dışı ay tahmini bozmaz.

### 4.15 Finansal sağlık puanı: kural tabanlı hesap

- **Karar:** 0-100 arası puan dört etkenden ağırlıklı olarak hesaplanır: birikim oranı (%40), harcama istikrarı (%20, aylık giderlerin değişim katsayısı), gider eğilimi (%20, bu ay ile önceki ayların ortalaması) ve kategori dengesi (%20, en büyük kategorinin payı). Ölçülemeyen etken (ör. ilk ay) hesaba katılmaz, ağırlıklar yeniden dağıtılır. Seviyeler: 80+ Çok iyi, 60+ İyi, 40+ Orta, altı Dikkat gerekiyor.
- **Gerekçe:** Bir dil modeli (ör. Gemini) değerlendirildi. Kural tabanlı hesap seçildi çünkü aynı veriye her zaman aynı puanı verir, birim testle doğrulanabilir, API anahtarı ve maliyet gerektirmez ve kullanıcının finansal verisi üçüncü bir servise gönderilmez. Her etkenin puanı ve açıklaması arayüzde ayrı gösterildiği için sonuç açıklanabilir.

### 4.16 Arayüz

- **Karar:** React 19 ve Vite; UI kütüphanesi yok, tasarım sistemi `styles.css` içindeki CSS değişkenleriyle (renk, köşe yarıçapı, gölge). Tek yazı tipi (Bricolage Grotesque) projeyle birlikte paketlenir, harici font sunucusuna istek atılmaz. Tüm metinler Türkçe.
- **Gerekçe:** Bağımlılık az, paket küçük ve görünüm tamamen kontrol altında. Ana sayfa giriş yapmamış ziyaretçiye tanıtım ve örnek veri gösterir; giriş yapmış kullanıcıya yalnızca kendi verisini gösterir.
- **Erişilebilirlik:** Form alanları etiketli, diyaloglar odak tuzağı ve Escape ile kapanma destekli, animasyonlar `prefers-reduced-motion` ile kapanır, durum mesajları `aria-live` ile duyurulur.
- **Token saklama:** Access token `sessionStorage`'da tutulur; sekme kapanınca silinir, oturum refresh cookie ile sessizce geri gelir.

### 4.17 Yapılandırma ve gizli değerler

- **Karar:** Tüm ayarlar ortam değişkenleriyle; yerelde `.env` dosyasından okunur ve dosya commitlenmez. Zorunlu değerler (`DB_PASSWORD`, `JWT_SECRET`) yoksa uygulama açılmaz; `JWT_SECRET` en az 32 bayt olmalı.
- **Gerekçe:** On iki faktörlü uygulama yaklaşımı; aynı imaj her ortamda çalışır, gizli değer kodda durmaz.

### 4.18 Test stratejisi

| Katman | Araç | Ne doğrular |
|---|---|---|
| Birim | xUnit | Servis kuralları, tahmin ve sağlık puanı hesapları, ayrıştırıcılar |
| Entegrasyon | xUnit + gerçek PostgreSQL | API uçları, yetkilendirme, SQL kısıtları ve trigger'lar, migration'lar |
| Mimari | ArchUnitNET | Modül ve katman sınırları |
| Uçtan uca | Playwright | Kayıttan e-posta doğrulamaya, işlem, içe aktarma, bütçe ve analiz ekranlarına kadar kullanıcı akışları |

- **Gerekçe:** Veritabanı kuralları önemli bir güvence katmanı olduğu için entegrasyon testleri bellek içi sahte veritabanı yerine gerçek PostgreSQL kullanır. Uçtan uca testler gerçek SMTP yakalayıcısıyla doğrulama e-postasını okur.

### 4.19 Bilinçli olarak kapsam dışı bırakılanlar

| Konu | Neden |
|---|---|
| Rate limit, HTTPS/HSTS | Uygulama yerine önündeki ters vekilde yapılandırılması daha doğru |
| Kalıcı e-posta kuyruğu (outbox) | Kişisel ölçekte "yeniden gönder" yeterli |
| Çoklu para birimi | Hedef kullanıcı Türkiye'de, tutarlar TL |
| Banka bağlantısı | Lisans gerektirir; ürün ilkesi banka şifresi istememek |
