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
}

const byStatus = { 0: UNREACHABLE, 401: SESSION_EXPIRED, 404: 'Kayıt bulunamadı', 429: 'Çok fazla deneme yapıldı. Biraz bekleyip tekrar dene.', 503: 'Servis şu anda kullanılamıyor' }

export const translateMessage = (msg) => byMessage[msg] ?? GENERIC

export function errorText(err) {
  return (err?.code && byCode[err.code]) || byMessage[err?.detail] || byStatus[err?.status] || GENERIC
}
