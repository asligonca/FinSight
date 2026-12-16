import { expect, test } from '@playwright/test'
import { clearMail, verificationLink, waitForMail } from '../support/mail.mjs'
import { PASSWORD, categoriesViaApi, createTransactionViaApi, dayIso, field, loginViaUi, openLoggedIn, registerViaApi, registerViaUi, setupUser, uniqueEmail } from './helpers.mjs'

test.beforeEach(async () => {
  await clearMail()
})

test('kayıt → gerçek maildeki bağlantıyla doğrulama → giriş → hesap → çıkış', async ({ page }) => {
  const email = uniqueEmail('journey')

  await registerViaUi(page, { email })
  await expect(page).toHaveURL(/\/login$/)
  await expect(page.getByText('Kayıt isteğin alındı. E-posta adresini kontrol et; doğrulama bağlantısı gelmediyse bu adresle zaten bir hesabın olabilir, giriş yapmayı dene.')).toBeVisible()
  await expect(field(page, 'E-posta')).toHaveValue(email)

  const [mail] = await waitForMail(email)
  expect(mail.subject).toBe('FinSight: E-posta adresini doğrula')
  expect(mail.from).toContain('no-reply@finsight.local')
  const link = verificationLink(mail)
  expect(link.startsWith(page.url().replace(/\/login$/, ''))).toBe(true)

  await page.goto(link)
  await expect(page.getByRole('heading', { name: 'Email adresinizi doğrulayın' })).toBeVisible()
  await page.getByRole('button', { name: 'Email adresimi doğrula' }).click()
  await expect(page.getByRole('heading', { name: 'Email adresiniz doğrulandı' })).toBeVisible()

  await page.goto(link)
  await page.getByRole('button', { name: 'Email adresimi doğrula' }).click()
  await expect(page.getByRole('heading', { name: 'Doğrulama başarısız' })).toBeVisible()

  await page.goto('/login')
  await loginViaUi(page, email)
  await expect(page).toHaveURL(/\/account$/)
  await expect(page.getByRole('heading', { name: 'Merhaba, Ada' })).toBeVisible()
  await expect(page.getByRole('img', { name: 'E-posta doğrulandı' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'E-posta adresini doğrula' })).toHaveCount(0)
  await expect(page.locator('dl.profile')).toContainText(email)

  await page.reload()
  await expect(page.getByRole('heading', { name: 'Merhaba, Ada' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Oturum' })).toHaveCount(0)
  await expect(page.getByText('Sırada ne var')).toHaveCount(0)
  await expect(page.getByRole('main').getByRole('button', { name: 'Çıkış yap' })).toHaveCount(0)

  await page.getByRole('button', { name: /Ada/ }).click()
  await page.getByRole('menuitem', { name: 'Çıkış yap' }).click()
  await page.goto('/account')
  await expect(page).toHaveURL(/\/login$/)
})

test('doğrulanmamış hesap giriş yapar ve doğrulama uyarısını görür', async ({ page, request }) => {
  const email = uniqueEmail('unverified')
  await registerViaApi(request, { firstName: 'Grace', lastName: null, email, password: PASSWORD })

  await page.goto('/login')
  await loginViaUi(page, email)
  await expect(page.getByRole('heading', { name: 'Merhaba, Grace' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'E-posta adresini doğrula' })).toBeVisible()
  await expect(page.locator('dl.profile')).toContainText('Girilmemiş')
})

test('korumalı sayfa girişe yönlendirir ve girişten sonra geri döner', async ({ page, request }) => {
  const email = uniqueEmail('redirect')
  await registerViaApi(request, { firstName: 'Alan', lastName: 'Turing', email, password: PASSWORD })

  await page.goto('/account')
  await expect(page).toHaveURL(/\/login$/)
  await loginViaUi(page, email)
  await expect(page).toHaveURL(/\/account$/)
  await expect(page.getByRole('heading', { name: 'Merhaba, Alan' })).toBeVisible()
})

test('yanlış parola ve bilinmeyen e-posta aynı mesajı alır', async ({ page, request }) => {
  const email = uniqueEmail('wrongpw')
  await registerViaApi(request, { firstName: 'Ada', lastName: null, email, password: PASSWORD })

  await page.goto('/login')
  await loginViaUi(page, email, 'this is not the right password')
  await expect(page.getByRole('alert')).toHaveText('E-posta veya parola hatalı.')

  await loginViaUi(page, uniqueEmail('nobody'), PASSWORD)
  await expect(page.getByRole('alert')).toHaveText('E-posta veya parola hatalı.')
  await expect(page).toHaveURL(/\/login$/)
})

test('kayıt, sunucu doğrulama hatalarını Türkçe gösterir; tekrar eden e-posta varlığı söylemeden aynı bilgiyi gösterir', async ({ page, request }) => {
  await registerViaUi(page, { email: 'not-an-email' })
  await expect(page.locator('#email-err')).toHaveText('E-posta biçimi geçersiz')
  await expect(page).toHaveURL(/\/register$/)

  const taken = uniqueEmail('taken')
  await registerViaApi(request, { firstName: 'Ada', lastName: null, email: taken, password: PASSWORD })
  await registerViaUi(page, { email: taken })
  await expect(page).toHaveURL(/\/login$/)
  await expect(page.getByText('Kayıt isteğin alındı. E-posta adresini kontrol et; doğrulama bağlantısı gelmediyse bu adresle zaten bir hesabın olabilir, giriş yapmayı dene.')).toBeVisible()
  await expect(page.getByText('Bu e-posta ile zaten bir hesap var')).toHaveCount(0)
})

test('kısa parola istek gönderilmeden yakalanır', async ({ page }) => {
  let registerCalls = 0
  page.on('request', (r) => { if (r.url().endsWith('/api/auth/register')) registerCalls++ })
  await registerViaUi(page, { email: uniqueEmail('short'), password: 'kisa1' })
  await expect(page.locator('#password-err')).toHaveText('Parola 8 ile 72 karakter arasında olmalı')
  await page.locator('#password').fill('Rakamsiz parola')
  await page.getByRole('button', { name: 'Hesap oluştur', exact: true }).click()
  await expect(page.locator('#password-err')).toHaveText('Parolada büyük harf, küçük harf ve rakam olmalı')
  expect(registerCalls).toBe(0)
})

test('72 baytlık parola sınırı Türkçe gösterilir', async ({ page }) => {
  await page.goto('/register')
  await page.locator('#firstName').fill('Ada')
  await page.locator('#email').fill(uniqueEmail('bytes'))
  await page.locator('#password').fill('1' + 'ş'.repeat(40))
  await page.getByRole('button', { name: 'Hesap oluştur', exact: true }).click()
  await expect(page.getByText('Parola en fazla 72 bayt olabilir')).toBeVisible()
})

test('arayüz Türkçe: html lang=tr ve dil anahtarı yok', async ({ page }) => {
  await page.goto('/login')
  await expect(page.locator('html')).toHaveAttribute('lang', 'tr')
  await expect(page.getByRole('button', { name: 'EN' })).toHaveCount(0)
  await expect(page.getByRole('heading', { name: 'Giriş yap' })).toBeVisible()
  await expect(page.getByText('Şifreni mi unuttun')).toHaveCount(0)
})

test('ana sayfa: hero, bölümler ve menü bağlantıları', async ({ page }) => {
  await page.goto('/')
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Paranın nereye gittiğini gör, gelecek ayı bugünden planla')
  for (const [name, id] of [['Özellikler', 'ozellikler'], ['Nasıl çalışır', 'nasil-calisir'], ['SSS', 'sss']]) {
    await page.getByRole('navigation', { name: 'Ana menü' }).getByRole('link', { name }).click()
    await expect(page).toHaveURL(new RegExp(`#${id}$`))
    await expect(page.locator(`#${id}`)).toBeInViewport()
  }
  await expect(page.getByRole('contentinfo').getByText('© 2026 FinSight')).toBeVisible()
  await expect(page.getByText('API çalışıyor')).toHaveCount(0)
  await expect(page.getByText('kaynak kod')).toHaveCount(0)
  await expect(page.getByRole('heading', { name: 'Hesabını aç' })).toBeVisible()
  await expect(page.getByRole('link', { name: 'İşlemlerime git' })).toHaveCount(0)
  await page.getByRole('main').getByRole('link', { name: 'Ücretsiz hesap aç' }).first().click()
  await expect(page).toHaveURL(/\/register$/)
})

test('giriş yapmış kullanıcı ana sayfada kayıt ve giriş çağrıları yerine uygulamaya yönlendirilir', async ({ page, request }) => {
  const email = uniqueEmail('home-in')
  await registerViaApi(request, { firstName: 'Ada', lastName: null, email, password: PASSWORD })
  await page.goto('/login')
  await loginViaUi(page, email)
  await expect(page).toHaveURL(/\/account$/)

  await page.goto('/')
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Ücretsiz hesap aç' })).toHaveCount(0)
  await expect(page.getByRole('main').getByRole('link', { name: 'Giriş yap' })).toHaveCount(0)
  await expect(page.getByRole('banner').getByRole('link', { name: 'Giriş yap' })).toHaveCount(0)
  await expect(page.getByRole('heading', { name: 'Hesabın hazır' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Hesabını aç' })).toHaveCount(0)
  await expect(page.getByText('Şimdi kaydolursan')).toHaveCount(0)
  await expect(page.getByRole('main').getByRole('link', { name: 'Hesabım' })).toBeVisible()

  const nav = page.getByRole('navigation', { name: 'Ana menü' })
  await expect(nav.getByRole('link')).toHaveText(['İşlemler', 'Bütçeler', 'Analiz'])
  await expect(page.getByRole('contentinfo').getByRole('link', { name: 'Özellikler' })).toHaveCount(0)
  await expect(page.getByRole('contentinfo').getByRole('link', { name: 'Bütçeler' })).toBeVisible()

  await page.getByRole('main').getByRole('link', { name: 'İşlemlerime git' }).first().click()
  await expect(page).toHaveURL(/\/transactions$/)
})

test('girişli ana sayfa örnek değil kullanıcının kendi verilerini gösterir', async ({ page, request }) => {
  const { email, auth } = await setupUser(request, 'own')
  const categories = await categoriesViaApi(request, auth)
  const market = categories.find((c) => c.name === 'Market')
  const salary = categories.find((c) => c.name === 'Maaş')
  await createTransactionViaApi(request, auth, { type: 'EXPENSE', amount: '321.00', occurredOn: dayIso(0), categoryId: market.id, description: 'Kendi alışverişim' })
  await createTransactionViaApi(request, auth, { type: 'INCOME', amount: '1000.00', occurredOn: dayIso(0), categoryId: salary.id, description: 'Kendi maaşım' })
  await openLoggedIn(page, email, '/')

  await expect(page.getByText('Kendi alışverişim')).toBeVisible()
  await expect(page.getByText('Kendi maaşım')).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Bu ay, senin rakamlarınla' })).toBeVisible()
  await expect(page.getByText('Elektrik faturası')).toHaveCount(0)
  await expect(page.getByText('₺42.500')).toHaveCount(0)
  await expect(page.getByRole('heading', { name: 'Üç adımda kontrol sende' })).toBeVisible()
})

test('işlemi olmayan kullanıcı ana sayfada boş durum görür', async ({ page, request }) => {
  const { email } = await setupUser(request, 'ownempty')
  await openLoggedIn(page, email, '/')

  await expect(page.getByText('Bu ay henüz işlem yok')).toBeVisible()
  await expect(page.getByText('₺42.500')).toHaveCount(0)
})

test('tanımsız rota 404 sayfası gösterir', async ({ page }) => {
  await page.goto('/yok-boyle-bir-sayfa')
  await expect(page.getByRole('heading', { name: 'Sayfa bulunamadı' })).toBeVisible()
  await page.getByRole('link', { name: 'Ana sayfaya dön' }).click()
  await expect(page).toHaveURL(/\/$/)
})

test('parola göster/gizle düğmesi çalışır', async ({ page }) => {
  await page.goto('/login')
  const pw = field(page, 'Parola')
  await pw.fill('gizli parola')
  await expect(pw).toHaveAttribute('type', 'password')
  await page.getByRole('button', { name: 'Parolayı göster' }).click()
  await expect(pw).toHaveAttribute('type', 'text')
  await page.getByRole('button', { name: 'Parolayı gizle' }).click()
  await expect(pw).toHaveAttribute('type', 'password')
})

test('Google düğmesi (client id yok) görünür ve kullanılamıyor mesajı verir', async ({ page }) => {
  for (const path of ['/login', '/register']) {
    await page.goto(path)
    await page.getByRole('button', { name: 'Google ile devam et' }).click()
    await expect(page.getByRole('alert')).toHaveText('Google ile giriş şu an kullanılamıyor.')
  }
})

test('backend hata kodları ve bilinmeyen mesajlar Türkçe gösterilir', async ({ page }) => {
  await page.route('**/api/auth/login', (route) => route.fulfill({ status: 403, contentType: 'application/problem+json',
    body: JSON.stringify({ status: 403, title: 'Account Pending Deletion', detail: 'Account is scheduled for deletion', code: 'ACCOUNT_PENDING_DELETION' }) }))
  await page.goto('/login')
  await loginViaUi(page, uniqueEmail('del'))
  await expect(page.getByRole('alert')).toHaveText('Bu hesap silinmek üzere işaretlenmiş')

  await page.unroute('**/api/auth/login')
  await page.route('**/api/auth/login', (route) => route.fulfill({ status: 500, contentType: 'application/json', body: JSON.stringify({ detail: 'Some English internal error' }) }))
  await loginViaUi(page, uniqueEmail('x'))
  await expect(page.getByRole('alert')).toHaveText('Bir şeyler ters gitti. Lütfen biraz sonra tekrar dene.')
})

test('girişli kullanıcı menüsü: avatar, ad, Hesabım ve Çıkış yap', async ({ page, request }) => {
  const email = uniqueEmail('menu')
  await registerViaApi(request, { firstName: 'İlkay', lastName: 'Yılmaz', email, password: PASSWORD })
  await page.goto('/login')
  await loginViaUi(page, email)
  const trigger = page.getByRole('button', { name: /İlkay/ })
  await expect(trigger).toContainText('İY')
  await trigger.click()
  await expect(page.getByRole('menuitem', { name: 'Hesabım' })).toBeVisible()
  await expect(page.getByRole('menu')).toContainText(email)
  await page.getByRole('menuitem', { name: 'Çıkış yap' }).click()
  await expect(page.getByRole('link', { name: 'Giriş yap' }).first()).toBeVisible()
  await expect(page.getByRole('button', { name: /İlkay/ })).toHaveCount(0)
})

test('doğrulama kartı: tekrar gönder 429 geri sayımı, Doğruladım ve gerçek doğrulama', async ({ page, request }) => {
  const email = uniqueEmail('resend')
  await registerViaApi(request, { firstName: 'Grace', lastName: null, email, password: PASSWORD })
  const [mail] = await waitForMail(email)

  await page.goto('/login')
  await loginViaUi(page, email)
  await page.getByRole('button', { name: 'Doğrulama e-postası gönder' }).click()
  await expect(page.getByRole('alert')).toContainText('kısa süre önce gönderildi')
  await expect(page.getByRole('button', { name: /Tekrar göndermek için \d+ sn bekle/ })).toBeDisabled()

  await page.getByRole('button', { name: 'Doğruladım' }).click()
  await expect(page.getByText('henüz doğrulanmamış görünüyor')).toBeVisible()

  const tab = await page.context().newPage()
  await tab.goto(verificationLink(mail))
  await tab.getByRole('button', { name: 'Email adresimi doğrula' }).click()
  await expect(tab.getByRole('heading', { name: 'Email adresiniz doğrulandı' })).toBeVisible()
  await tab.close()

  await page.getByRole('button', { name: 'Doğruladım' }).click()
  await expect(page.getByRole('heading', { name: 'E-posta adresini doğrula' })).toHaveCount(0)
  await expect(page.getByRole('img', { name: 'E-posta doğrulandı' })).toBeVisible()
})

test('hesap sayfası: yükleme iskeleti, ağ hatasında Türkçe hata ve Tekrar dene', async ({ page, request }) => {
  const email = uniqueEmail('err')
  await registerViaApi(request, { firstName: 'Alan', lastName: null, email, password: PASSWORD })
  await page.goto('/login')
  await loginViaUi(page, email)
  await expect(page.getByRole('heading', { name: 'Merhaba, Alan' })).toBeVisible()

  await page.route('**/api/users/me', async (route) => { await new Promise((r) => setTimeout(r, 600)); await route.abort('failed') })
  await page.reload()
  await expect(page.getByRole('status', { name: 'Hesabın yükleniyor' })).toBeVisible()
  await expect(page.getByRole('alert')).toHaveText("FinSight API'sine ulaşılamıyor. Biraz sonra tekrar dene.")

  await page.unroute('**/api/users/me')
  await page.getByRole('button', { name: 'Tekrar dene' }).click()
  await expect(page.getByRole('heading', { name: 'Merhaba, Alan' })).toBeVisible()
})

test('mobil genişlikte menü hamburgerle açılır', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await page.goto('/')
  await expect(page.getByRole('navigation', { name: 'Ana menü' })).toBeHidden()
  await page.getByRole('button', { name: 'Menüyü aç' }).click()
  const menu = page.getByRole('navigation', { name: 'Mobil menü' })
  await expect(menu.getByRole('link', { name: 'SSS' })).toBeVisible()
  await menu.getByRole('link', { name: 'Giriş yap' }).click()
  await expect(page).toHaveURL(/\/login$/)
})

test('çıkış yap: sunucudaki oturum da kapanır, eski refresh cookie artık işe yaramaz', async ({ page, request, context }) => {
  const email = uniqueEmail('logout')
  await registerViaApi(request, { firstName: 'Ada', lastName: 'Lovelace', email, password: PASSWORD })
  await page.goto('/login')
  await loginViaUi(page, email)
  await expect(page).toHaveURL(/\/account/)

  const before = (await context.cookies()).find((c) => c.name === 'refresh_token')
  expect(before?.value).toBeTruthy()

  const logoutCall = page.waitForResponse((r) => r.url().endsWith('/api/auth/logout') && r.request().method() === 'POST')
  await page.getByRole('button', { name: /Ada/ }).click()
  await page.getByRole('menuitem', { name: 'Çıkış yap' }).click()
  expect((await logoutCall).status()).toBe(204)
  await expect(page.getByRole('link', { name: 'Giriş yap' }).first()).toBeVisible()
  expect((await context.cookies()).find((c) => c.name === 'refresh_token')).toBeUndefined()

  const stale = await request.post('/api/auth/refresh', { headers: { Cookie: `refresh_token=${before.value}`, 'X-Requested-With': 'e2e' } })
  expect(stale.status()).toBe(401)
  expect((await stale.json()).code).toBe('REFRESH_TOKEN_INVALID')
})

test('access token süresi dolmadan sessizce yenilenir ve oturum açık kalır', async ({ page, request }) => {
  const email = uniqueEmail('silent')
  await registerViaApi(request, { firstName: 'Ada', lastName: 'Lovelace', email, password: PASSWORD })
  await page.clock.install()
  await page.goto('/login')
  await loginViaUi(page, email)
  await expect(page).toHaveURL(/\/account/)

  const refreshed = page.waitForResponse((r) => r.url().endsWith('/api/auth/refresh') && r.request().method() === 'POST')
  await page.clock.fastForward('04:50')
  expect((await refreshed).status()).toBe(200)

  await expect(page.getByRole('heading', { name: /Merhaba/ })).toBeVisible()
  await expect(page.getByText('Oturumun sona erdi')).toHaveCount(0)
})

test('profil düzenleme: değişiklikleri kaydeder, Türkçe hata gösterir ve vazgeçince eski hali korur', async ({ page, request }) => {
  const email = uniqueEmail('profile')
  const otherEmail = uniqueEmail('profile-other')
  const digits = String(Math.floor(1e8 + Math.random() * 9e8))
  const takenPhone = `+905${digits}`
  await registerViaApi(request, { firstName: 'Grace', lastName: null, email, password: PASSWORD })
  await registerViaApi(request, { firstName: 'Linus', lastName: null, email: otherEmail, password: PASSWORD })
  const login = await request.post('/api/auth/login', { data: { email: otherEmail, password: PASSWORD } })
  const { accessToken } = await login.json()
  const taken = await request.patch('/api/users/me', { headers: { Authorization: `Bearer ${accessToken}` }, data: { phone: takenPhone } })
  expect(taken.status()).toBe(200)

  await page.goto('/login')
  await loginViaUi(page, email)
  await expect(page.getByRole('heading', { name: 'Merhaba, Grace' })).toBeVisible()
  await expect(page.getByText('Profil düzenleme yakında geliyor.')).toHaveCount(0)

  await page.getByRole('button', { name: 'Düzenle' }).click()
  await expect(page.getByRole('heading', { name: 'Bilgilerini düzenle' })).toBeVisible()
  await expect(field(page, 'Ad')).toBeFocused()
  await field(page, 'Ad').fill('')
  await field(page, 'Telefon').fill('12')
  await page.getByRole('button', { name: 'Kaydet' }).click()
  await expect(page.getByText('Ad zorunlu')).toBeVisible()
  await expect(page.getByText('Telefonu ülke koduyla yaz, örneğin +905551234567')).toBeVisible()

  await field(page, 'Ad').fill('Grace')
  await field(page, 'Telefon').fill(`0${takenPhone.slice(3)}`)
  await page.getByRole('button', { name: 'Kaydet' }).click()
  await expect(page.getByText('Bu telefon numarası başka bir hesapta kayıtlı')).toBeVisible()

  await page.getByRole('button', { name: 'Vazgeç' }).click()
  await expect(page.getByRole('heading', { name: 'Hesap bilgileri' })).toBeVisible()
  await expect(page.locator('dl.profile')).not.toContainText(takenPhone)
  await expect(page.getByRole('button', { name: 'Düzenle' })).toBeFocused()

  await page.getByRole('button', { name: 'Düzenle' }).click()
  await field(page, 'Soyad').fill('Hopper')
  await field(page, 'Telefon').fill('0532 000 00 00'.replace('000 00 00', `${digits.slice(0, 3)} ${digits.slice(3, 5)} ${digits.slice(5, 7)}`))
  await field(page, 'Doğum tarihi').fill('1990-05-17')
  await page.getByRole('button', { name: 'Kaydet' }).click()
  await expect(page.getByText('Bilgilerin güncellendi.')).toBeVisible()
  const info = page.locator('dl.profile')
  await expect(info).toContainText('Grace Hopper')
  await expect(info).toContainText(`+90532${digits.slice(0, 7)}`)
  await expect(info).toContainText('17 Mayıs 1990')

  await page.reload()
  await expect(page.locator('dl.profile')).toContainText('Grace Hopper')
  await expect(page.locator('dl.profile')).toContainText('17 Mayıs 1990')

  await page.getByRole('button', { name: 'Düzenle' }).click()
  await field(page, 'Soyad').fill('')
  await field(page, 'Telefon').fill('')
  await page.getByRole('button', { name: 'Kaydet' }).click()
  await expect(page.getByText('Bilgilerin güncellendi.')).toBeVisible()
  await expect(page.locator('dl.profile')).not.toContainText('Hopper')
  await expect(page.locator('dl.profile div').filter({ hasText: 'Telefon' })).toContainText('Girilmemiş')
})

test('hesap bilgilerinde hesap numarası gösterilmez', async ({ page, request }) => {
  const { email } = await setupUser(request, 'noid')
  await openLoggedIn(page, email, '/account')

  const info = page.locator('dl.profile')
  await expect(page.getByRole('heading', { name: 'Hesap bilgileri' })).toBeVisible()
  await expect(info).toContainText('Ada Lovelace')
  await expect(info.locator('dt')).toHaveText(['Ad soyad', 'E-posta', 'Telefon', 'Doğum tarihi', 'Üyelik tarihi'])
  await expect(page.getByText('Hesap no')).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Hesap numarasını kopyala' })).toHaveCount(0)
})
