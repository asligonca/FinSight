# Finance veritabanı mimarisi

Bu belge 0006–0012 arasındaki finans, bütçe ve kart migration’larını kapsar.
Uygulama EF Core ve Npgsql üzerinden çalışır. MigrationRunner, API assembly'sine
gömülü SQL dosyalarını sırayla uygular. Her migration ve geçmiş kaydı aynı
PostgreSQL transaction'ında yürütülür. SchemaValidator kolon uyumluluğunu,
FinanceSchemaTests ise SQL kısıtlarını ve indeks tanımlarını doğrular.

## Veri modeli

| Tablo | Alanlar ve kurallar |
|---|---|
| categories | user_id zorunlu, name varchar(50), type varchar(10) INCOME veya EXPENSE, color varchar(7), icon varchar(30), archived_at nullable timestamptz |
| transactions | user_id, category_id, type varchar(10), amount numeric(14,2), occurred_on date, description nullable varchar(200), source varchar(10) varsayılan MANUAL, import_id nullable bigint, import_fingerprint nullable varchar(64) |
| transaction_imports | user_id, file_name varchar(255), row_count pozitif integer |
| cards | user_id, type varchar(10) DEBIT veya CREDIT, name ve bank_name varchar(50), last_four nullable varchar(4), color varchar(7), balance / credit_limit / available_limit nullable numeric(14,2), amounts_updated_at timestamptz |

Her tabloda bigint identity birincil anahtar ve varsayılanı now() olan
created_at / updated_at timestamptz alanları bulunur. Güncellemelerde mevcut
EF Core zaman yönetimi kullanılır. 0009 kolon veya zaman trigger'ı eklemez.
Kullanıcı gerçekten silinirse ona ait kayıtlar CASCADE ile silinir.

- Tüm kategoriler kullanıcıya aittir. fk_transactions_category birleşik anahtarı
  (category_id, user_id, type) ile sahibin ve türün eşleşmesini zorunlu tutar.
  Kategori kimliği sabitken yalnız kullanıcı veya tür değişikliği de bu kurala tabidir.
- finance_check_category_active() işlem eklerken ve kategori gerçekten değiştiğinde
  ilgili kullanıcıya ait satırı FOR SHARE ile kilitler. Arşivleme önce tamamlanırsa
  atama reddedilir. Atama önce tamamlanırsa işlem geçmişte kalır. Arşiv sonrasında
  tutar, açıklama ve tarih düzenlenebilir. Bulunamayan kategoriyi FK reddeder.
- MANUAL işlemlerde iki import alanı boş, IMPORT işlemlerde ikisi de doludur.
  finance_check_origin_immutable() kaynak, import bağlantısı ve özgün parmak izini
  güncellemeye kapatır. Kullanıcı bazlı parmak izi benzersizliği korunur.
- uk_transaction_imports_id_user ve fk_transactions_import, (import_id, user_id)
  çiftini (id, user_id) ile eşleştirir. CSV geri alma bağlı işlemleri, sonradan
  düzenlenmiş olsalar da siler. Manuel işlemler korunur.
- Tutar pozitif olmalıdır. NaN ayrıca reddedilir. btrim varsayılan olarak normal
  boşluk karakterini temizler. 0009 girdiyi otomatik düzeltmez.
- uk_categories_user_type_name yalnızca archived_at IS NULL satırlarında
  (user_id, type, lower(replace(name, 'İ', 'i'))) üzerinden çalışır. I için özel
  dönüşüm yoktur. lower davranışı veritabanının collation ayarına bağlıdır.
  Hedef ortamda İstanbul/istanbul ve MIGROS/Migros çiftlerini ayrıca doğrulayın.

## 0008'den geçiş öncesi

Önce schema_migrations içindeki sürüm, ad ve checksum değerlerini kontrol edin.
Beklenen son üç sürüm 0006_create_categories.sql (-1803203720),
0007_create_transactions.sql (-112111067) ve 0008_add_transaction_imports.sql
(119979310) olmalıdır. 0009 checksum değeri -1028050283. Eski finans dalının
0008_financial_integrity.sql geçmişi farklıdır. Böyle bir ortamda ilerlemeyin.

Aşağıdaki salt okunur sorguları 0008 şemasında çalıştırın. Sonuç varsa dağıtımı
durdurun ve kayıtları veri sahibiyle inceleyin. Kayıtları veya geçmişi otomatik
değiştirmeyin. Büyük tablolarda doğrulama taramaları, indeks yeniden oluşturma
ve DDL kilitleri için bakım süresi ayırın.

```sql
SELECT id FROM transactions WHERE amount = 'NaN'::numeric;
SELECT t.id FROM transactions t
LEFT JOIN transaction_imports i ON (i.id, i.user_id) = (t.import_id, t.user_id)
WHERE t.import_id IS NOT NULL AND i.id IS NULL;
SELECT id FROM categories WHERE name <> btrim(name);
SELECT id FROM transaction_imports WHERE btrim(file_name) = '';
SELECT user_id, type, array_agg(id ORDER BY id) AS conflicting_ids
FROM categories WHERE archived_at IS NULL
GROUP BY user_id, type, lower(replace(name, 'İ', 'i'))
HAVING count(*) > 1;
```

## Finance API hata sözleşmesi

Ekin, Npgsql PostgresException.SqlState ve ConstraintName değerlerini birlikte
eşlemelidir. İstemciye ham SQL veya başka kullanıcının kayıt bilgileri dönülmemelidir.

| SQLSTATE | Ad | Önerilen karşılık |
|---|---|---|
| 23514 | chk_transactions_amount_finite | Geçersiz tutar |
| 23514 | chk_categories_name_trimmed | Adın başında veya sonunda boşluk var |
| 23514 | chk_transaction_imports_file_name_not_blank | Dosya adı boş |
| 23514 | trg_transactions_category_active | Arşivlenmiş kategoriye atama yapılamaz |
| 23514 | trg_transactions_origin_immutable | Kaynak alanları düzenlenemez |
| 23503 | fk_transactions_import | Kullanıcıya ait geçerli bir aktarım gerekli |
| 23503 | fk_transactions_category | Kategori, sahibi veya türü uyuşmuyor |
| 23505 | uk_categories_user_type_name | Mevcut CATEGORY_NAME_TAKEN yanıtı |

uk_transaction_imports_id_user, benzersiz id üzerindeki birleşik FK hedefidir.
Bu adla gelen beklenmedik 23505 hatasını mükerrer CSV satırıyla karıştırmayın.
Kullanıcı doğrulama ve sahiplik filtreleri API'de devam eder. DB trigger'ları
isteği yapan kişiyi tanımaz. CSV başlığı ve satırları tek UnitOfWork içinde
kaydedilmelidir. Eşzamanlı çok satırlı yazmalarda tutarlı kilit sırası kullanın.

## Bütçe bütünlüğü

0010 ile gelen `budgets` tablosunda kullanıcı, ayın ilk günü ve kategori birlikte
benzersizdir. `fk_budgets_category` ve `chk_budgets_category_type` yalnızca
kullanıcının kendi EXPENSE kategorisine izin verir. Kullanıcı veya kategori
silinirse bağlı bütçeler ON DELETE CASCADE ile silinir. Arşivleme geçmişi korur.

0011_add_budget_integrity.sql (checksum `-1224970239`) öncesinde 0010 uygulanmış
veritabanında şu sorgu boş dönmelidir.

```sql
SELECT id FROM budgets WHERE amount = 'NaN'::numeric;
```

`chk_budgets_amount_finite` pozitif tutar kontrolünü tamamlar. Eski NaN kayıtları
varsa migration ve geçmiş kaydı geri alınır. Tutarları doğrulamadan değiştirmeyin.
Constraint doğrulaması tabloyu tarar ve yazma işlemlerini bekletebilir.

`trg_budgets_category_active` yeni bütçede ve kategori veya ay değiştiğinde
`budget_check_category_active()` ile hedef kategoriyi FOR SHARE kilidiyle okur.
Önce arşivleme tamamlanırsa yeni atama reddedilir. Önce bütçe kaydedilirse
arşivleme bekler ve bütçe geçmişte kalır. Arşivli kategoride tutar düzenlenebilir,
aynı kategoride başka aya geçilemez. Aktif kategoriye taşımaya izin verilir.
Tutar güncellemesi tek başına kategori kilidi almaz.

BudgetService kullanıcı yetkisini ve aktifliği denetlemeye devam etmelidir.
Oluşturma ve kopyalama sırasında eşzamanlı arşivleme için Npgsql SqlState
`23514` ve ConstraintName `trg_budgets_category_active` birlikte kontrol edilerek
mevcut CategoryArchivedException yanıtı kullanılmalıdır. Aynı SQLSTATE ile gelen
`chk_budgets_amount_finite` tutar doğrulama hatasıdır. SQL ayrıntıları API’ye dönülmemelidir.

## Kartlar (0012)

0012_create_cards.sql (checksum `562587321`) `cards` tablosunu ve `transactions.card_id`
kolonunu ekler. Mevcut işlemler `card_id` boş olarak kalır, veri dönüşümü yoktur.

- `chk_cards_type_amounts` banka kartında yalnız `balance`, kredi kartında yalnız
  `credit_limit` ve `available_limit` dolu olmasını zorunlu tutar. Bakiye 0 veya üstü,
  toplam limit 0'dan büyük, kullanılabilir limit 0 ile toplam limit arasındadır.
  Üç tutar için ayrı NaN kontrolü vardır, çünkü PostgreSQL'de NaN her sayıdan büyüktür.
- `last_four` boş ya da tam 4 rakamdır. Tam kart numarası, CVV ve PIN tutulmaz.
- `uk_cards_user_name` kart adını kullanıcı bazında `lower(replace(name, 'İ', 'i'))`
  ile benzersiz tutar.
- `fk_transactions_card`, `(card_id, user_id)` çiftini `uk_cards_id_user` ile eşler; işlem
  başka kullanıcının kartına bağlanamaz. `ON DELETE SET NULL (card_id)` kart silinirse
  işlemi silmez, yalnız kart bağlantısını boşaltır (API'de silme ucu yoktur).
- `card_id` kaynak alanı sayılmaz; `trg_transactions_origin_immutable` onu korumaz.
- `idx_transactions_user_card_occurred_on` yalnız kartlı işlemleri kapsayan kart filtresi indeksidir.

| SQLSTATE | Ad | API karşılığı |
|---|---|---|
| 23503 | fk_transactions_card | 400, alan `cardId`, `Card not found` |
| 23505 | uk_cards_user_name | 409 `CARD_NAME_TAKEN` |
