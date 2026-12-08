// Tarayıcıdan gerçek kullanıcı akışları: React arayüzü → Vite /api vekili → C# backend → PostgreSQL → SMTP.
import { expect, test } from '@playwright/test'
import { clearMail, verificationLink, waitForMail } from '../support/mail.mjs'
import { PASSWORD, loginViaUi, registerViaApi, registerViaUi, uniqueEmail, useEnglish } from './helpers.mjs'

test.beforeEach(async ({ page }) => {
  await useEnglish(page)
  await clearMail()
})

test('home page reports the API as running', async ({ page }) => {
  await page.goto('/')
  await expect(page.getByText('API is running')).toBeVisible()
})

test('register → verify email from the real mail → sign in → account → sign out', async ({ page }) => {
  const email = uniqueEmail('journey')

  await registerViaUi(page, { email })
  await expect(page).toHaveURL(/\/login$/)
  await expect(page.getByText('Account created. Sign in to continue.')).toBeVisible()
  await expect(page.getByLabel('Email')).toHaveValue(email)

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
  await expect(page.getByRole('heading', { name: 'Ada Lovelace' })).toBeVisible()
  await expect(page.getByText('Email verified', { exact: true })).toBeVisible()
  await expect(page.locator('dl.profile')).toContainText(email)

  await page.reload()
  await expect(page.getByRole('heading', { name: 'Ada Lovelace' })).toBeVisible()

  await page.getByRole('button', { name: 'Sign out' }).click()
  await page.goto('/account')
  await expect(page).toHaveURL(/\/login$/)
})

test('an unverified account can sign in and sees the not-verified badge', async ({ page, request }) => {
  const email = uniqueEmail('unverified')
  await registerViaApi(request, { firstName: 'Grace', lastName: null, email, password: PASSWORD })

  await page.goto('/login')
  await loginViaUi(page, email)
  await expect(page.getByRole('heading', { name: 'Grace', exact: true })).toBeVisible()
  await expect(page.getByText('Email not verified', { exact: true })).toBeVisible()
  await expect(page.locator('dl.profile')).toContainText('Not set')
})

test('protected page redirects to sign in and returns afterwards', async ({ page, request }) => {
  const email = uniqueEmail('redirect')
  await registerViaApi(request, { firstName: 'Alan', lastName: 'Turing', email, password: PASSWORD })

  await page.goto('/account')
  await expect(page).toHaveURL(/\/login$/)
  await loginViaUi(page, email)
  await expect(page).toHaveURL(/\/account$/)
  await expect(page.getByRole('heading', { name: 'Alan Turing' })).toBeVisible()
})

test('wrong password and unknown email get the same message', async ({ page, request }) => {
  const email = uniqueEmail('wrongpw')
  await registerViaApi(request, { firstName: 'Ada', lastName: null, email, password: PASSWORD })

  await page.goto('/login')
  await loginViaUi(page, email, 'this is not the right password')
  await expect(page.getByRole('alert')).toHaveText('Invalid email or password.')

  await loginViaUi(page, uniqueEmail('nobody'), PASSWORD)
  await expect(page.getByRole('alert')).toHaveText('Invalid email or password.')
  await expect(page).toHaveURL(/\/login$/)
})

test('registration shows server validation and duplicate email errors', async ({ page, request }) => {
  await registerViaUi(page, { email: 'not-an-email' })
  await expect(page.locator('#email-err')).toHaveText('Email format is invalid')
  await expect(page).toHaveURL(/\/register$/)

  const taken = uniqueEmail('taken')
  await registerViaApi(request, { firstName: 'Ada', lastName: null, email: taken, password: PASSWORD })
  await registerViaUi(page, { email: taken })
  await expect(page.locator('#email-err')).toHaveText('An account with this email already exists')
})

test('short password is caught before the request is sent', async ({ page }) => {
  let registerCalls = 0
  page.on('request', (r) => { if (r.url().endsWith('/api/auth/register')) registerCalls++ })
  await registerViaUi(page, { email: uniqueEmail('short'), password: 'too short' })
  await expect(page.locator('#password-err')).toHaveText('Password must be at least 15 characters')
  expect(registerCalls).toBe(0)
})

test('Turkish interface translates labels and errors', async ({ page }) => {
  await page.goto('/login')
  await page.getByRole('button', { name: 'TR' }).click()
  await expect(page.getByRole('heading', { name: 'Giriş yap' })).toBeVisible()
  await page.getByLabel('E-posta').fill(uniqueEmail('tr'))
  await page.getByLabel('Parola').fill(PASSWORD)
  await page.getByRole('main').getByRole('button', { name: 'Giriş yap' }).click()
  await expect(page.getByRole('alert')).toHaveText('E-posta veya parola hatalı.')
  await expect(page.locator('html')).toHaveAttribute('lang', 'tr')
})

test('72-byte password limit message is shown in Turkish when the UI language is Turkish', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('finsight.lang', 'tr'))
  await page.goto('/register')
  await page.locator('#firstName').fill('Ada')
  await page.locator('#email').fill(uniqueEmail('bytes'))
  await page.locator('#password').fill('ş'.repeat(40))
  await page.getByRole('button', { name: 'Hesap oluştur' }).click()
  await expect(page.getByText('Parola en fazla 72 bayt olabilir')).toBeVisible()
})
