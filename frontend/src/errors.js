export const GENERIC = 'Bir şeyler ters gitti. Lütfen biraz sonra tekrar dene.'
export const UNREACHABLE = "FinSight API'sine ulaşılamıyor. Biraz sonra tekrar dene."
export const SESSION_EXPIRED = 'Oturumun sona erdi. Lütfen tekrar giriş yap.'

const byCode = {
  PHONE_ALREADY_EXISTS: 'Bu telefon numarası başka bir hesapta kayıtlı',
  INVALID_CURRENT_PASSWORD: 'Mevcut parola hatalı',
  EMAIL_NOT_VERIFIED: 'Bu işlem için önce e-posta adresini doğrulamalısın',
  ACCOUNT_PENDING_DELETION: 'Bu hesap silinmek üzere işaretlenmiş',
  REFRESH_TOKEN_INVALID: SESSION_EXPIRED,
  GOOGLE_TOKEN_INVALID: 'Google ile giriş yapılamadı',
  GOOGLE_SIGN_IN_UNAVAILABLE: 'Google ile giriş şu anda kullanılamıyor',
  CATEGORY_NAME_TAKEN: 'Bu isimde bir kategori zaten var',
  CATEGORY_IN_USE: 'Bu kategoriye bağlı işlemler var, silinemez. İstersen arşivleyebilirsin',
  CATEGORY_TYPE_MISMATCH: 'İşlem türü kategori türüyle aynı olmalı',
  CATEGORY_ARCHIVED: 'Bu kategori arşivde, başka bir kategori seç',
  CATEGORY_NOT_FOUND: 'Kategori bulunamadı',
  TRANSACTION_NOT_FOUND: 'İşlem bulunamadı',
}

const byMessage = {
  'First name is required': 'Ad zorunlu',
  'First name must be at most 100 characters': 'Ad en fazla 100 karakter olabilir',
  'Last name must be between 1 and 100 characters': 'Soyad 1 ile 100 karakter arasında olmalı',
  'Email is required': 'E-posta zorunlu',
  'Email format is invalid': 'E-posta biçimi geçersiz',
  'Email must be at most 255 characters': 'E-posta en fazla 255 karakter olabilir',
  'Password is required': 'Parola zorunlu',
  'Password must be between 15 and 72 characters': 'Parola 15 ile 72 karakter arasında olmalı',
  'Password must be at most 72 bytes': 'Parola en fazla 72 bayt olabilir',
  'Invalid email or password': 'E-posta veya parola hatalı.',
  'Account is scheduled for deletion': byCode.ACCOUNT_PENDING_DELETION,
  'Email address must be verified to perform this action': byCode.EMAIL_NOT_VERIFIED,
  'Current password is incorrect': byCode.INVALID_CURRENT_PASSWORD,
  'Phone already exists': byCode.PHONE_ALREADY_EXISTS,
  'User not found': 'Hesap bulunamadı. Silinmiş olabilir.',
  'Google sign-in failed': byCode.GOOGLE_TOKEN_INVALID,
  'Google sign-in is not available': byCode.GOOGLE_SIGN_IN_UNAVAILABLE,
  'Verification email was requested too recently, please try again later':
    'Doğrulama e-postası kısa süre önce gönderildi. Biraz bekleyip tekrar dene.',
  'Authentication required: token is missing, invalid or expired': SESSION_EXPIRED,
  'Refresh token is missing, invalid or expired': SESSION_EXPIRED,
  'Must be at most 100 characters': 'En fazla 100 karakter olabilir',
  'Phone must be in E.164 format, e.g. +905551234567': 'Telefonu ülke koduyla yaz, örneğin +905551234567',
  'Birthday must be a date in YYYY-MM-DD format': 'Geçerli bir tarih seç',
  'Birthday must be in the past': 'Doğum tarihi bugünden önce olmalı',
  'Birthday is too far in the past': 'Doğum tarihi 1900 yılından sonra olmalı',
  'Field is unknown or cannot be updated here': 'Bu alan buradan değiştirilemez',
  'Must be a string': 'Geçersiz değer',
  'Maximum upload size exceeded': 'Dosya boyutu sınırı aşıldı',
  'Name is required': 'Ad zorunlu',
  'Name must be at most 50 characters': 'Ad en fazla 50 karakter olabilir',
  'Type is required': 'Tür zorunlu',
  'Type must be INCOME or EXPENSE': 'Tür gelir ya da gider olmalı',
  'Color is required': 'Renk zorunlu',
  'Color must be in #RRGGBB format': 'Renk #RRGGBB biçiminde olmalı',
  'Icon is required': 'Simge zorunlu',
  'Icon is not supported': 'Bu simge desteklenmiyor',
  'Must be true or false': 'Geçersiz değer',
  'At least one field is required': 'En az bir alanı değiştirmelisin',
  'Amount is required': 'Tutar zorunlu',
  'Amount must be a number': 'Tutar sayı olmalı',
  'Amount must be greater than 0': "Tutar 0'dan büyük olmalı",
  'Amount can have at most 2 decimal places': 'Tutar en fazla 2 ondalık basamak içerebilir',
  'Amount is too large': 'Tutar çok büyük',
  'Date is required': 'Tarih zorunlu',
  'Date must be in YYYY-MM-DD format': 'Geçerli bir tarih seç',
  'Date must be on or after 1900-01-01': 'Tarih 1900 yılından sonra olmalı',
  'Date can be at most one year in the future': 'Tarih en fazla bir yıl sonrası olabilir',
  'Category is required': 'Kategori zorunlu',
  'Must be a positive integer': 'Geçersiz değer',
  'Category not found': 'Kategori bulunamadı',
  'Description must be at most 200 characters': 'Açıklama en fazla 200 karakter olabilir',
  "Must be on or before 'to'": 'Başlangıç tarihi bitişten sonra olamaz',
  'Search must be at most 100 characters': 'Arama en fazla 100 karakter olabilir',
  'Page must be a positive integer': 'Sayfa numarası geçersiz',
  'Page size must be between 1 and 100': 'Sayfa boyutu 1 ile 100 arasında olmalı',
  'Month is required': 'Ay zorunlu',
  'Month must be in YYYY-MM format': 'Geçerli bir ay seç',
  'A category with this name already exists': byCode.CATEGORY_NAME_TAKEN,
  'Category has transactions': byCode.CATEGORY_IN_USE,
  'Transaction type must match the category type': byCode.CATEGORY_TYPE_MISMATCH,
  'Category is archived': byCode.CATEGORY_ARCHIVED,
  'Transaction not found': byCode.TRANSACTION_NOT_FOUND,
}

const byStatus = { 0: UNREACHABLE, 401: SESSION_EXPIRED, 404: 'Kayıt bulunamadı', 429: 'Çok fazla deneme yapıldı. Biraz bekleyip tekrar dene.', 503: 'Servis şu anda kullanılamıyor' }

export const translateMessage = (msg) => byMessage[msg] ?? GENERIC

export function errorText(err) {
  return (err?.code && byCode[err.code]) || byMessage[err?.detail] || byStatus[err?.status] || GENERIC
}
