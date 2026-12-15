# FinSight veritabanı mimarisi

```mermaid
erDiagram
    USERS ||--o{ USER_IDENTITIES : kimlik
    USERS ||--o{ EMAIL_VERIFICATION_TOKENS : dogrulama
    USERS ||--o{ REFRESH_TOKENS : oturum
    USERS |o--o{ CATEGORIES : sahiplik
    USERS ||--o{ TRANSACTIONS : sahiplik
    CATEGORIES ||--o{ TRANSACTIONS : siniflandirma
```

## Migration yönetimi

FinSight.Api, Database/Migrations/*.sql dosyalarını gömülü kaynak olarak yükler.
MigrationRunner her dosyayı kendi veritabanı işlemi içinde uygular ve checksum değerini
schema_migrations tablosunda tutar. 0001–0005 User/Auth kapsamındadır.
0006 ve 0007 korunur. 0008_financial_integrity.sql bağımsız bir sürümdür.

0008 geçişi sırasında transactions ve categories tablolarına erişim kilitlenir.
Büyük tablolarda bakım zamanı planlayın. Geçmiş işlemlerde başka bir kullanıcıya
ait kategori varsa veya adların kırpılması boş ya da mükerrer ad üretiyorsa geçiş
geri alınır. İlgili kayıtları veri sahibiyle inceleyin. Otomatik birleştirme yapılmaz.
Pasif kategorilere bağlı eski işlemler geçerlidir.

## Kategoriler ve işlemler

- categories.user_id NULL ise kategori ortaktır. Diğer kategoriler tek kullanıcıya aittir.
  Adların iki ucundaki PostgreSQL [[:space:]] karakterleri yazılırken temizlenir.
  0006 kısmi benzersiz indeksleri lower(name) ve kategori türüne göre ortak alanda
  veya kullanıcı başına çalışır. Harf dönüşümü veritabanının dil ayarına bağlıdır.
- Tutar pozitif ve sonlu NUMERIC(14,2), işlem tarihi DATE, kayıt zamanları TIMESTAMPTZ türündedir.
  Gelir veya gider bilgisi kategorinin INCOME veya EXPENSE türünden gelir.
- 0008, mevcut işlemlerden has_been_used alanını doldurur. İşlem olmadan bu alan doğrudan SQL ile etkinleştirilemez. Geçişten önce silinmiş
  işlemlerden kullanım geçmişi çıkarılamaz. İlk kullanım kategoriyi aynı veritabanı
  işleminde işaretler. Son işlem silinse bile işaret geri alınamaz, tür ve sahip değişemez.
  Kategori adı ve aktifliği değişebilir.
- İşlem eklenince veya kullanıcı ya da kategori değişince AFTER tetikleyicisi aktiflik
  ve sahipliği denetler. İlk kullanımda yazma kilidi, sonraki kullanımlarda FOR SHARE
  kilidi eşzamanlı kategori güncellemelerini seri hale getirir. Hatalı atama 23514
  ile geri alınır. Kategori işlemden önce oluşturulmalıdır. Pasif kategoride bağlantı
  değişmiyorsa açıklama ve tutar düzeltilebilir. Tarihsel raporlar pasifleri de içerir.
- Fiziksel kullanıcı silme işlemi kullanıcının işlemlerini ve özel kategorilerini
  CASCADE ile siler. Ortak kategoriler kalır. Kullanılan kategori doğrudan silinirse
  ertelenmiş yabancı anahtar, kalan bağlantıları commit sırasında reddeder.
- TimestampSaveChangesInterceptor EF Core kayıtlarında UTC zamanı atar.
  Doğrudan SQL yazımlarını da kapsamak için transactions güncellemesinde son değeri
  BEFORE UPDATE ile statement_timestamp() belirler. Aynı komuttaki satırlar aynı anı
  paylaşır. EF tarafında güncel değeri RETURNING veya yeniden okuma ile alın.

Birden fazla kategoriye yazan toplu işlemler kilitleri aynı kategori kimliği
sırasıyla almalıdır. Ters sıra veya paylaşımlı kilitten yazmaya geçiş deadlock
oluşturabilir. İlk kullanım denetimi transactions(category_id) indeksinden yararlanır.
0008 mevcut tutarları tarar. NaN bulunan eski kayıtlar geçişten önce incelenmelidir.

## C# servislerinde yetkilendirme

1. Kullanıcı kimliğini doğrulanmış oturumdan alın. İstek gövdesinden user_id,
   has_been_used veya sistem zamanlarını bağlamayın. Tetikleyici API çağrısını
   yapan kişiyi tanımaz.
2. Okuma, raporlama, güncelleme ve silme sorgularında işlem sahibini oturumla
   sınırlandırın. Özel kategori yönetiminde sahipliği doğrulayın. Ortak kategori
   yönetimini ayrı bir yetkiye bağlayın.
3. Yeni atamada aktif ve ortak veya oturum sahibine ait kategori arayın.
   Başkasının kaydını ifşa etmeyen hata döndürün. Geçmiş düzeltmelerinde aynı
   kategori için aktiflik şartı koymayın. Yarış durumlarında veritabanı hatalarını
   da işleyin. 23505 ad çakışmasını bildirir. 40001 ve 40P01 için tüm veritabanı
   işlemini sınırlı sayıda yeniden denemeyi değerlendirin.

## Analiz ve ekip kararları

- Aylık raporda kullanıcı ve [ay başı, sonraki ay başı) aralığıyla filtreleyin.
  Gelir ve gideri ayrı toplayın. Net tutar gelir eksi giderdir.
- users.deleted_at değişikliği fiziksel silme zincirini başlatmaz. Finansal kayıtların
  görünürlüğü ve saklama süresi ile para birimi ve dönüşüm politikası ekip kararı bekliyor.
- Ortak kategori başlangıç verileri henüz yoktur. Category, Transaction, Budget ve
  salt okunur Analytics modülleri planlanmaktadır.
- monthly_budgets henüz oluşturulmadı. Taslakta kullanıcı, gider kategorisi ve ay başı
  için tek pozitif limit öngörülür. Harcamasız bütçeler LEFT JOIN ile gösterilebilir.
