// Tarayıcıdan gerçek kullanıcı akışları: React arayüzü → Vite /api vekili → C# backend → PostgreSQL → SMTP.
import { expect, test } from '@playwright/test'
import { clearMail, verificationLink, waitForMail } from '../support/mail.mjs'
import { PASSWORD, field, loginViaUi, registerViaApi, registerViaUi, uniqueEmail } from './helpers.mjs'

test.beforeEach(async () => {
  await clearMail()
})

test("ana sayfa API'nin çalıştığını gösterir", async ({ page }) => {
  await page.goto('/')
  await expect(page.getByText('API çalışıyor')).toBeVisible()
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

  // GET sayfası hiçbir şeyi değiştirmez; doğrulama yalnızca düğmeyle (POST) olur.
  await page.goto(link)
  await expect(page.getByRole('heading', { name: 'Email adresinizi doğrulayın' })).toBeVisible()
  await page.getByRole('button', { name: 'Email adresimi doğrula' }).click()
  await expect(page.getByRole('heading', { name: 'Email adresiniz doğrulandı' })).toBeVisible()

  // Aynı link ikinci kez kullanılamaz.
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

  await page.getByRole('button', { name: 'Çıkış yap' }).first().click()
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
  await registerViaUi(page, { email: uniqueEmail('short'), password: 'too short' })
  await expect(page.locator('#password-err')).toHaveText('Parola 15 ile 72 karakter arasında olmalı')
  expect(registerCalls).toBe(0)
})

test('72 baytlık parola sınırı Türkçe gösterilir', async ({ page }) => {
  await page.goto('/register')
  await page.locator('#firstName').fill('Ada')
  await page.locator('#email').fill(uniqueEmail('bytes'))
  await page.locator('#password').fill('ş'.repeat(40))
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
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Gelir ve gider takibi için ücretsiz finans uygulaması')
  for (const [name, id] of [['Özellikler', 'ozellikler'], ['Nasıl çalışır', 'nasil-calisir'], ['Güvenlik', 'guvenlik'], ['SSS', 'sss']]) {
    await page.getByRole('navigation', { name: 'Ana menü' }).getByRole('link', { name }).click()
    await expect(page).toHaveURL(new RegExp(`#${id}$`))
    await expect(page.locator(`#${id}`)).toBeInViewport()
  }
  await expect(page.getByText('FinSight, öğrenme odaklı bir portföy projesidir.')).toBeVisible()
  await expect(page.getByText('Yakında').first()).toBeVisible()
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
  // Kayıt maili az önce gitti: tekrar gönderme bekleme süresine takılır (429 + Retry-After).
  await page.getByRole('button', { name: 'Doğrulama e-postası gönder' }).click()
  await expect(page.getByRole('alert')).toContainText('kısa süre önce gönderildi')
  await expect(page.getByRole('button', { name: /Tekrar göndermek için \d+ sn bekle/ })).toBeDisabled()

  await page.getByRole('button', { name: 'Doğruladım' }).click()
  await expect(page.getByText('henüz doğrulanmamış görünüyor')).toBeVisible()

  // Bağlantıyı yeni sekmede (gerçek backend sayfası) doğrula, sonra profili yenile.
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
  await page.getByRole('button', { name: 'Çıkış yap' }).first().click()
  expect((await logoutCall).status()).toBe(204)
  await expect(page.getByRole('link', { name: 'Giriş yap' }).first()).toBeVisible()
  expect((await context.cookies()).find((c) => c.name === 'refresh_token')).toBeUndefined()

  // Çalınmış/eski cookie ile yenileme denemesi reddedilir (oturum ailesi sunucuda iptal edildi)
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
  await page.clock.fastForward('04:50') // 5 dk'lık token'ın bitmesine 10 sn kala yenileme zamanı gelir
  expect((await refreshed).status()).toBe(200)

  await expect(page.getByRole('heading', { name: /Merhaba/ })).toBeVisible()
  await expect(page.getByText('Oturumun sona erdi')).toHaveCount(0)
})
