import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react'

const STORAGE = 'finsight.lang'

const dict = {
  en: {
    'nav.signin': 'Sign in', 'nav.create': 'Create account', 'nav.account': 'Account', 'nav.signout': 'Sign out',
    'nav.home': 'FinSight home', 'nav.main': 'Main', 'lang.label': 'Language',
    'status.checking': 'Checking API…', 'status.up': 'API is running', 'status.down': 'API is not reachable',
    'home.title': 'Personal finance analysis you can actually trust with a password.',
    'home.lead': 'FinSight will categorize your income and expenses, plan monthly budgets and show how your finances change over time. Accounts come first, and they are built carefully.',
    'home.facts': 'Account security facts',
    'home.f1t': 'Password length', 'home.f1d': '15 to 72 characters',
    'home.f2t': 'Session lifetime', 'home.f2d': '15 minutes per sign-in',
    'home.f3t': 'Verification tokens', 'home.f3d': 'Stored as SHA-256 hashes, single use',
    'home.f4t': 'Wrong email or password', 'home.f4d': 'Same answer, so nobody can probe for accounts',
    'home.road': 'What works today',
    'home.r1t': 'Accounts', 'home.r1d': 'Register, sign in and read your profile.', 'home.r1s': 'Live',
    'home.r2t': 'Transactions and categories', 'home.r2d': 'Income, expenses and your own categories.',
    'home.r3t': 'Budgets and analytics', 'home.r3d': 'Monthly limits and a view of your financial health.',
    'home.wip': 'Backend in progress',
    'home.footer': 'FinSight, a learning-driven portfolio project.',
    'reg.title': 'Create your account', 'reg.have': 'Already registered?',
    'reg.first': 'First name', 'reg.last': 'Last name (optional)', 'reg.email': 'Email', 'reg.password': 'Password',
    'reg.hint': '{n} of 15 to 72 characters. A short passphrase of unrelated words works well.',
    'reg.submit': 'Create account', 'reg.busy': 'Creating account…',
    'reg.exists': 'An account with this email already exists',
    'reg.shortpw': 'Password must be at least 15 characters',
    'reg.needfirst': 'First name is required',
    'login.title': 'Sign in', 'login.new': 'New here?', 'login.createlink': 'Create an account',
    'login.email': 'Email', 'login.password': 'Password', 'login.submit': 'Sign in', 'login.busy': 'Signing in…',
    'login.invalid': 'Invalid email or password.', 'login.missing': 'Enter your email and password.',
    'login.created': 'Account created. Sign in to continue.',
    'auth.expired': 'Your session expired. Please sign in again.',
    'api.unreachable': 'Cannot reach the FinSight API. Is the backend running?',
    'acc.loading': 'Loading your profile…', 'acc.signedas': 'Signed in as',
    'acc.verified': 'Email verified', 'acc.unverified': 'Email not verified',
    'acc.verifynote': 'Your email address is not verified yet. Verification is not available in the app until the backend exposes it.',
    'acc.email': 'Email', 'acc.phone': 'Phone', 'acc.birthday': 'Birthday', 'acc.since': 'Member since', 'acc.id': 'Account ID',
    'acc.notset': 'Not set', 'acc.gone': 'We could not find your account. It may have been deleted.',
    'acc.emptyt': 'No transactions yet',
    'acc.emptyd': 'Transactions, categories and budgets will appear here once the backend provides them.',
    'acc.session.one': 'This session ends in about 1 minute. Sign in again afterwards.',
    'acc.session.many': 'This session ends in about {n} minutes. Sign in again afterwards.',
  },
  tr: {
    'nav.signin': 'Giriş yap', 'nav.create': 'Hesap oluştur', 'nav.account': 'Hesabım', 'nav.signout': 'Çıkış yap',
    'nav.home': 'FinSight ana sayfa', 'nav.main': 'Ana menü', 'lang.label': 'Dil',
    'status.checking': 'API kontrol ediliyor…', 'status.up': 'API çalışıyor', 'status.down': 'API\'ye ulaşılamıyor',
    'home.title': 'Parolanızı gönül rahatlığıyla emanet edebileceğiniz kişisel finans analizi.',
    'home.lead': 'FinSight gelir ve giderlerinizi kategorilere ayıracak, aylık bütçe planlayacak ve finansal durumunuzun zaman içindeki değişimini gösterecek. Önce hesaplar geliyor ve özenle yapıldı.',
    'home.facts': 'Hesap güvenliği bilgileri',
    'home.f1t': 'Parola uzunluğu', 'home.f1d': '15 ile 72 karakter arası',
    'home.f2t': 'Oturum süresi', 'home.f2d': 'Her girişte 15 dakika',
    'home.f3t': 'Doğrulama token\'ları', 'home.f3d': 'SHA-256 özeti olarak saklanır, tek kullanımlık',
    'home.f4t': 'Yanlış e-posta veya parola', 'home.f4d': 'Aynı cevap verilir, kimse hesap varlığını yoklayamaz',
    'home.road': 'Bugün neler çalışıyor',
    'home.r1t': 'Hesaplar', 'home.r1d': 'Kayıt ol, giriş yap ve profilini gör.', 'home.r1s': 'Hazır',
    'home.r2t': 'İşlemler ve kategoriler', 'home.r2d': 'Gelir, gider ve kendi kategorilerin.',
    'home.r3t': 'Bütçeler ve analizler', 'home.r3d': 'Aylık limitler ve finansal sağlığına bakış.',
    'home.wip': 'Backend geliştiriliyor',
    'home.footer': 'FinSight, öğrenme odaklı bir portfolyo projesi.',
    'reg.title': 'Hesabını oluştur', 'reg.have': 'Zaten kayıtlı mısın?',
    'reg.first': 'Ad', 'reg.last': 'Soyad (isteğe bağlı)', 'reg.email': 'E-posta', 'reg.password': 'Parola',
    'reg.hint': '{n} karakter, 15 ile 72 arası olmalı. İlgisiz kelimelerden oluşan kısa bir parola cümlesi iyi çalışır.',
    'reg.submit': 'Hesap oluştur', 'reg.busy': 'Hesap oluşturuluyor…',
    'reg.exists': 'Bu e-posta ile zaten bir hesap var',
    'reg.shortpw': 'Parola en az 15 karakter olmalı',
    'reg.needfirst': 'Ad zorunlu',
    'login.title': 'Giriş yap', 'login.new': 'Yeni misin?', 'login.createlink': 'Hesap oluştur',
    'login.email': 'E-posta', 'login.password': 'Parola', 'login.submit': 'Giriş yap', 'login.busy': 'Giriş yapılıyor…',
    'login.invalid': 'E-posta veya parola hatalı.', 'login.missing': 'E-posta ve parolanı gir.',
    'login.created': 'Hesap oluşturuldu. Devam etmek için giriş yap.',
    'auth.expired': 'Oturumun sona erdi. Lütfen tekrar giriş yap.',
    'api.unreachable': 'FinSight API\'sine ulaşılamıyor. Backend çalışıyor mu?',
    'acc.loading': 'Profilin yükleniyor…', 'acc.signedas': 'Giriş yapan',
    'acc.verified': 'E-posta doğrulandı', 'acc.unverified': 'E-posta doğrulanmadı',
    'acc.verifynote': 'E-posta adresin henüz doğrulanmadı. Backend bu özelliği açana kadar uygulamada doğrulama yapılamıyor.',
    'acc.email': 'E-posta', 'acc.phone': 'Telefon', 'acc.birthday': 'Doğum tarihi', 'acc.since': 'Üyelik tarihi', 'acc.id': 'Hesap no',
    'acc.notset': 'Girilmemiş', 'acc.gone': 'Hesabın bulunamadı. Silinmiş olabilir.',
    'acc.emptyt': 'Henüz işlem yok',
    'acc.emptyd': 'İşlemler, kategoriler ve bütçeler backend bunları sağladığında burada görünecek.',
    'acc.session.one': 'Bu oturum yaklaşık 1 dakika içinde bitecek. Sonrasında tekrar giriş yap.',
    'acc.session.many': 'Bu oturum yaklaşık {n} dakika içinde bitecek. Sonrasında tekrar giriş yap.',
  },
}

// Backend validation messages are English; map the known ones.
const server = {
  'First name is required': 'Ad zorunlu',
  'First name must be at most 100 characters': 'Ad en fazla 100 karakter olabilir',
  'Last name must be between 1 and 100 characters': 'Soyad 1 ile 100 karakter arasında olmalı',
  'Email is required': 'E-posta zorunlu',
  'Email format is invalid': 'E-posta biçimi geçersiz',
  'Email must be at most 255 characters': 'E-posta en fazla 255 karakter olabilir',
  'Password is required': 'Parola zorunlu',
  'Password must be between 15 and 72 characters': 'Parola 15 ile 72 karakter arasında olmalı',
  'Password must be at most 72 bytes': 'Parola en fazla 72 bayt olabilir',
}

const I18nContext = createContext(null)

function initialLang() {
  const saved = localStorage.getItem(STORAGE)
  if (saved === 'tr' || saved === 'en') return saved
  return navigator.language?.toLowerCase().startsWith('tr') ? 'tr' : 'en'
}

export function I18nProvider({ children }) {
  const [lang, setLang] = useState(initialLang)
  useEffect(() => {
    document.documentElement.lang = lang
    localStorage.setItem(STORAGE, lang)
  }, [lang])

  const t = useCallback(
    (key, vars) => {
      let s = dict[lang][key] ?? dict.en[key] ?? key
      if (vars) for (const [k, v] of Object.entries(vars)) s = s.replace(`{${k}}`, v)
      return s
    },
    [lang],
  )
  const tServer = useCallback((msg) => (lang === 'tr' && server[msg]) || msg, [lang])
  const locale = lang === 'tr' ? 'tr-TR' : 'en-GB'

  const value = useMemo(() => ({ lang, setLang, t, tServer, locale }), [lang, t, tServer, locale])
  return <I18nContext.Provider value={value}>{children}</I18nContext.Provider>
}

export const useI18n = () => useContext(I18nContext)
