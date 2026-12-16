# FinSight finans veritabanı sözleşmesi · 0010

Kapsam PostgreSQL 16, FinSight MigrationRunner ve Finance modülünün uyarlamasıdır.
Veritabanı ekibi SQL, kısıtlar, ortak altyapı ve veritabanı testlerini yönetir.
Ekin'in aşağıdaki uyarlamaları Finance dalında ayrıca yapılacaktır.

## Sürüm ve geçiş

| Sürüm | Dosya | Beklenen checksum |
|---|---|---:|
| 0006 | 0006_create_categories.sql | 2107506925 |
| 0007 | 0007_create_transactions.sql | 2132119986 |
| 0008 | 0008_financial_integrity.sql | -2123053629 |
| 0009 | 0009_extend_categories.sql | -341444374 |
| 0010 | 0010_add_transaction_imports.sql | 170487267 |

Boş veritabanında 0001'den başlayın. Mevcut ortamda önce schema_migrations
geçmişini kontrol edin. Özellikle 0008_add_transaction_imports.sql içeren alternatif
geçmişte durun. Geçmiş satırlarını, uygulanmış dosyaları ve checksum değerlerini
değiştirmeyin. Bu ortamlar ayrı veri taşıma planı gerektirir. Finance dalındaki
0006–0008 dosyalarını ortak migration dizinine eklemeyin.

0009 eski kategorilerin updated_at değerini created_at üzerinden doldurur.
0010 mevcut işlemleri MANUAL kabul eder. Önceden başka kanaldan aktarılmış
satırlar varsa dağıtımdan önce kaynağı değerlendirin. ALTER TABLE kilitleri,
kategori güncellemesi, kısıt doğrulaması ve indeks oluşturma için büyük tablolarda
bakım süresi planlayın. Her dosya kendi transaction'ında çalışır.

## Tablolar

Üç tabloda da id BIGINT GENERATED ALWAYS AS IDENTITY birincil anahtardır.
created_at ve updated_at TIMESTAMPTZ NOT NULL DEFAULT now() kullanır.
user_id BIGINT alanı users(id) tablosuna ON DELETE CASCADE ile bağlıdır.
Yalnızca categories.user_id NULL olabilir. Aşağıda NULL olarak belirtilmeyen
alanlar zorunludur. Varsayılanı belirtilmeyen zorunlu iş alanlarını çağıran sağlar.

### categories

| Alan | PostgreSQL | Kural |
|---|---|---|
| user_id | BIGINT NULL | NULL ortak, dolu kullanıcıya özel |
| category_type | VARCHAR(10) | INCOME veya EXPENSE |
| name | VARCHAR(80) | Uç boşluklar temizlenir, boş değer reddedilir |
| color | VARCHAR(7) | Varsayılan #757575, #RRGGBB biçimi, küçük harfler büyütülür |
| icon | VARCHAR(30) | Varsayılan tag, en az bir boşluk dışı karakter |
| is_active | BOOLEAN | Varsayılan TRUE |
| has_been_used | BOOLEAN | Varsayılan FALSE, uygulama yazmaz |

Ortak ve özel adlar ayrı kapsamlarda lower(name) ve tür bazında benzersizdir.
Özel adlarda kullanıcı da anahtarın parçasıdır. Pasif isimler rezerve kalır.
Bir ortak kategoriyle kişisel kategori aynı adı taşıyabilir. Eşleme için id kullanın.
İlk işlem kullanımı kategori türünü ve sahibini kalıcı olarak kilitler.
Yalnızca kullanım işaretinin değişmesi updated_at değerini değiştirmez.

### transactions

| Alan | PostgreSQL | Kural |
|---|---|---|
| user_id | BIGINT | İşlemin sahibi |
| category_id | BIGINT | categories(id), DEFERRABLE INITIALLY DEFERRED |
| amount | NUMERIC(14,2) | Pozitif ve sonlu, NaN reddedilir |
| transaction_date | DATE | Saat diliminden bağımsız gün |
| description | VARCHAR(500) NULL | İsteğe bağlı |
| source | VARCHAR(10) | Varsayılan MANUAL, diğer değer IMPORT |
| import_id | BIGINT NULL | IMPORT için zorunlu |
| import_fingerprint | VARCHAR(64) NULL | IMPORT için 64 küçük harfli hexadecimal karakter |

MANUAL satırında iki import alanı da NULL olmalıdır. INSERT sonrasında üç kaynak
alanı değiştirilemez. Tutar, tarih, kategori ve açıklama değiştiğinde özgün CSV
parmak izi korunur. Tamamen silinen satırın parmak izi rezerve kalmaz.
İşlem türü categories.category_type üzerinden okunur. Yeni atamada kategori
aktif ve ortak veya aynı kullanıcıya ait olmalıdır. İşlem sahibi ve kategori
değişmedikçe pasif kategoriye ait geçmiş satır düzenlenebilir.
0008 ilk kullanımda yazma, sonraki atamalarda FOR SHARE kilidi alır.

### transaction_imports

| Alan | PostgreSQL | Kural |
|---|---|---|
| user_id | BIGINT | Aktarımı yapan kullanıcı |
| file_name | VARCHAR(255) | Boş veya yalnızca boşluk olamaz |
| row_count | INTEGER | İlk başarılı aktarımda eklenen satır sayısı, sıfırdan büyük |

UNIQUE (id, user_id) ve transactions(import_id, user_id) üzerinden birleşik
yabancı anahtar farklı sahipleri engeller. **Geçici silme politikası** kapsamında
ON DELETE NO ACTION kullanılır. Bağlı satır varsa başlık silinemez. Bu kural
düzenlenmiş ve düzenlenmemiş işlemleri birlikte korur. Boş başlık silinebilir.
Fiziksel kullanıcı silme zinciri geçerlidir. Soft delete için yeni politika yoktur.
row_count canlı sayaç değildir. Başlık ve satır sayısı tutarlılığını servis sağlar.

### İndeksler ve güncellemeler

- Mevcut kullanıcı/tarih ve kategori indeksleri korunur.
- idx_transaction_imports_user_created kullanıcı bazında created_at DESC, id DESC sıralamasını destekler.
- idx_transactions_import_id dolu import_id ve user_id çiftlerini indeksler.
- uk_transactions_user_import_fingerprint dolu parmak izlerini kullanıcı başına benzersiz kılar.
- PostgreSQL düzenlemelerde statement_timestamp() kullanır. EF interceptor ile
  uygulama zamanı farklı olabilir. Son değeri RETURNING veya yeniden okumayla alın.

## Ekin için Finance backend uyarlamaları

### Entity

- Category.UserId nullable long? olmalı. Type korunabilir. ArchivedAt yerine
  IsActive kullanın. IsArchived değerini !IsActive olarak üretin. HasBeenUsed
  salt okunur olmalı veya EF modelinde dışarıda bırakılmalı.
- Transaction.Type kalıcı alanını kaldırın. Create, CreateImported ve MoveTo
  kategori kimliğini kullansın. Türü bağlı kategoriden alın. OccurredOn DateOnly
  kalabilir. Source, ImportId ve ImportFingerprint yalnızca oluşturulurken atanmalı.
- TransactionImport başlığında kullanıcı, dosya adı, ilk eklenen satır sayısı
  ve iki zaman damgası bulunur. Kullanıcı kimliği oturumdan gelir.

### EF Core mapping

- CategoryConfiguration içinde Type → category_type, IsActive → is_active,
  Name → name (80), Color → color (7), Icon → icon (30) eşleştirin.
  archived_at ve uk_categories_id_user_type beklemeyin. Aktiflik varsayılanının
  açıkça gönderilen false değerini ezmediğini test edin.
- TransactionConfiguration içinde OccurredOn → transaction_date, Description →
  description (500), Amount → numeric(14,2). type ve occurred_on kolonlarını
  kaldırın. Kategori ilişkisi yalnız category_id üzerinden kurulmalı. Kategori
  silindiğinde işlemleri istemci tarafında zincirleme silmeyin.
- TransactionImportConfiguration için (Id, UserId) alternatif anahtarını ve
  (ImportId, UserId) yabancı anahtarını aynı sırada eşleyin. DeleteBehavior.NoAction
  kullanın. Zaman damgalarının veritabanından dönen değerlerini izleyin.
  İndeks, filtre, CHECK ve constraint adlarını migration dosyalarıyla eşleştirin.

### Repository

- CategoryRepository okuma sorgularında ortak veya oturum sahibinin özel
  kategorilerini getirin. **Yazma sorgularında yalnızca user_id = @currentUserId
  kabul edin.** Ortak satırlar için güncelleme, silme, pasifleştirme ve yeniden
  aktifleştirme normal kullanıcıya kapalıdır. Okuma için genişletilen FindAsync
  metodunu değişiklik izni olarak kullanmayın.
- TransactionRepository detay, liste ve aylık özetlerde t.user_id filtresini
  her zaman koruyun. Kategori JOIN koşulu ortak kategorileri de kapsamalı.
  Tür filtresi, projection, kategori toplamları ve önceki ay toplamlarında
  c.category_type kullanın. Tarihi raporlardan pasif kategorileri çıkarmayın.
- TransactionImportRepository içinde manuel anahtarları ve açıklama önerilerini
  kategoriye JOIN ederek türü okuyun. Önerilerde aktif ortak ve aktif kişisel
  kategorileri kullanın. Import listesi, ayrıntısı ve fingerprint sorguları kullanıcı
  kapsamında kalmalı. LINQ ve parametreli sorguları koruyun.

### DTO, parser ve Controller

- Dış API type, occurredOn ve archived alanlarını koruyabilir. Type kategoriden,
  archived ise !IsActive üzerinden üretilir. Ortak kategorileri ayırt etmek için
  isShared veya canEdit bilgisini yanıt sözleşmesinde değerlendirin.
- FinanceLimits, kategori ve işlem parser'ları, CSV satır validasyonu ve API
  testlerinde ad sınırını 80, açıklama sınırını 500 yapın. Renk için iki harf
  biçimini kabul edip büyük harfe dönüştürün. İkon listesini uygulamada doğrulayın.
- İstek gövdesinden user_id, has_been_used, zaman damgaları veya kaynak alanlarını
  bağlamayın. CSV doğrulamasında en fazla iki ondalık basamak ve mevcut limitleri koruyun.

### Service, CSV ve hata yönetimi

- CategoryService ortak kayıtları normal kullanıcıya salt okunur sunmalı.
  Varsayılan kategorileri kullanıcı başına otomatik çoğaltmayın. Bu sürümde seed
  yoktur. Ortak kategori yönetim yetkisi ayrı olmalıdır. Veritabanı trigger'ı
  API çağrısını yapan kişiyi doğrulamaz.
- TransactionService yeni atamada sahiplik, aktiflik ve gönderildiyse tür
  eşleşmesini kontrol etmeli. Tür tek başına değiştirilemez. Geçmiş düzeltmesinde
  aynı pasif kategori korunabilir. İşlem sahibi oturumdan belirlenir.
- TransactionImportService önizleme ve onayda aynı normalizasyonu uygulamalı.
  SHA-256 girdisi mevcut ImportValues sırasıyla tarih, tür, iki basamaklı tutar,
  normalize açıklama ve dosyadaki tekrar sırasıdır. Hash sunucuda üretilir.
  Satırları yeniden sıralamadan önce tekrar sırasını hesaplayın. Başlık ve tüm
  satırlar tek UnitOfWork içinde olmalı. Tamamı mükerrerse başlık oluşturmayın.
  Çakışan yazmada rollback sonrası mevcut fingerprint'leri tekrar okuyun.
- Bağlı import için DeleteAsync işlemi çocuk satırları silmemeli. Başlık silme
  çatışmasını kontrollü şekilde bildirin. Düzenlenmiş işlemleri de kapsayan
  toplu geri alma kararı ekip onayı bekliyor.
- SaveChanges ve commit sınırında SQLSTATE ile constraint adını birlikte kontrol
  edin. 23505 için uk_categories_user_name_type, uk_categories_system_name_type
  ve uk_transactions_user_import_fingerprint ayrılmalı. 23503 için
  fk_transactions_category ve fk_transactions_import ayrılmalı. 23514 kaynak
  değişiminde immutable_transaction_origin döndürür. 0008 bazı ihlallerde
  constraint adı vermediğinden işlem bağlamını da kullanın. SQL hata metnini
  istemciye taşımayın. 40P01 ve 40001 yeniden denemeleri tüm transaction'ı kapsamalı.

## Kabul testleri

MigrationRunnerTests, FinancialIntegrityTests ve TransactionImportIntegrityTests
PostgreSQL üzerinde çalışır. Finance entegrasyonunda ayrıca kullanıcılar arası
erişim, ortak kategoride yazma yasağı, pasif geçmiş, aylık özet, CSV tekrar
yükleme ve bağlı import silme API senaryolarını doğrulayın.
