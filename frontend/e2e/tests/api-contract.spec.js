// HTTP sözleşmesi, gerçek sunucuya karşı: Java sürümüyle aynı gövde, başlık ve cookie davranışı.
import { expect, test } from '@playwright/test'
import { apiUrl } from '../support/env.mjs'
import { clearMail, verificationLink, waitForMail } from '../support/mail.mjs'
import { PASSWORD, registerViaApi, uniqueEmail } from './helpers.mjs'

test.use({ baseURL: apiUrl })

const CSRF = { 'X-Requested-With': 'XMLHttpRequest' }

function refreshCookieFrom(res) {
  const header = res.headersArray().filter((h) => h.name.toLowerCase() === 'set-cookie').map((h) => h.value)
  return header.find((v) => v.startsWith('refresh_token='))
}

async function login(request, email, password = PASSWORD) {
  const res = await request.post('/api/auth/login', { data: { email, password } })
  expect(res.status(), await res.text()).toBe(200)
  return { res, body: await res.json(), cookie: refreshCookieFrom(res) }
}

test('health endpoint answers in plain text', async ({ request }) => {
  const res = await request.get('/api/health')
  expect(res.status()).toBe(200)
  expect(res.headers()['content-type']).toBe('text/plain;charset=UTF-8')
  expect(await res.text()).toBe('Finsight API is running')
})

test('missing token yields the Spring-shaped 401 problem', async ({ request }) => {
  const res = await request.get('/api/users/me')
  expect(res.status()).toBe(401)
  expect(res.headers()['www-authenticate']).toBe('Bearer')
  expect(res.headers()['content-type']).toBe('application/problem+json')
  expect(await res.text()).toBe('{"detail":"Authentication required: token is missing, invalid or expired","status":401,"title":"Unauthorized"}')
  expect(res.headers()['x-content-type-options']).toBe('nosniff')
  expect(res.headers()['x-frame-options']).toBe('DENY')
})

test('validation errors carry an errors map', async ({ request }) => {
  const res = await request.post('/api/auth/register', { data: { firstName: ' ', email: 'x', password: 'short' } })
  expect(res.status()).toBe(400)
  const body = await res.json()
  expect(body).toMatchObject({ status: 400, title: 'Validation failed', detail: 'One or more fields are invalid.' })
  expect(body.errors.firstName).toEqual(['First name is required'])
  expect(body.errors.email).toEqual(['Email format is invalid'])
  expect(body.errors.password).toEqual(['Password must be between 15 and 72 characters'])
})

test('a password within 72 characters but over 72 UTF-8 bytes gets the bytes message', async ({ request }) => {
  const res = await request.post('/api/auth/register', { data: { firstName: 'Ada', email: uniqueEmail('bytes'), password: 'ş'.repeat(40) } })
  expect(res.status()).toBe(400)
  expect((await res.json()).errors.password).toEqual(['Password must be at most 72 bytes'])
})

test('register returns 201; a duplicate gets the identical 201 body and no second mail (no email enumeration)', async ({ request }) => {
  await clearMail()
  const email = uniqueEmail('dup')
  const first = await request.post('/api/auth/register', { data: { firstName: 'Ada', lastName: null, email, password: PASSWORD } })
  expect(first.status()).toBe(201)
  const created = await first.json()
  expect(created).toEqual({ email })
  await waitForMail(email)

  const res = await request.post('/api/auth/register', { data: { firstName: 'Mallory', email: email.toUpperCase(), password: 'another-long-password-123' } })
  expect(res.status()).toBe(201)
  // Gövde yeni kayıtla aynı şekilde; e-posta normalize edilmiş yansıtılır, id (ve başka hiçbir kullanıcı verisi) yok
  expect(await res.json()).toEqual(created)

  // Sessizlik kanıtı: sonradan gönderilen bir kanarya kaydın maili gelince, yinelenen için ikinci mailin gelmediği görülür
  const canary = uniqueEmail('canary')
  await registerViaApi(request, { firstName: 'Ada', lastName: null, email: canary, password: PASSWORD })
  await waitForMail(canary)
  expect(await waitForMail(email)).toHaveLength(1)

  // Mevcut hesap değişmedi: eski parola hâlâ geçerli, yinelenen isteğin parolası geçersiz
  await login(request, email)
  const bad = await request.post('/api/auth/login', { data: { email, password: 'another-long-password-123' } })
  expect(bad.status()).toBe(401)
})

test('login sets the refresh cookie with the expected attributes', async ({ request }) => {
  const email = uniqueEmail('cookie')
  await registerViaApi(request, { firstName: 'Ada', lastName: null, email, password: PASSWORD })
  const { body, cookie } = await login(request, email)
  expect(body).toMatchObject({ tokenType: 'Bearer', expiresIn: 300 })
  expect(cookie).toMatch(/^refresh_token=[A-Za-z0-9_-]{43}; Path=\/api\/auth; Max-Age=(\d+); Expires=[A-Z][a-z]{2}, \d{2} [A-Z][a-z]{2} \d{4} \d{2}:\d{2}:\d{2} GMT; HttpOnly; SameSite=Strict$/)
  // Java gibi: Max-Age = token'ın kalan süresi (14 gün, saniye kesirleri yüzünden 1 eksik olabilir)
  const maxAge = Number(cookie.match(/Max-Age=(\d+)/)[1])
  expect(maxAge).toBeGreaterThanOrEqual(14 * 24 * 3600 - 5)
  expect(maxAge).toBeLessThanOrEqual(14 * 24 * 3600)
})

test('refresh needs X-Requested-With, rotates, and reuse revokes the family', async ({ playwright }) => {
  const email = uniqueEmail('rotate')
  const ctx = await playwright.request.newContext({ baseURL: apiUrl })
  await registerViaApi(ctx, { firstName: 'Ada', lastName: null, email, password: PASSWORD })
  const { cookie: first } = await login(ctx, email)
  const firstValue = first.split(';')[0]

  const noHeader = await ctx.post('/api/auth/refresh')
  expect(noHeader.status()).toBe(403)

  const rotated = await ctx.post('/api/auth/refresh', { headers: CSRF })
  expect(rotated.status()).toBe(200)
  expect((await rotated.json()).accessToken).toBeTruthy()
  const second = refreshCookieFrom(rotated)
  expect(second.split(';')[0]).not.toBe(firstValue)

  // Eski cookie'yi elle tekrar göndermek = çalıntı token: aile topluca iptal edilir.
  const thief = await playwright.request.newContext({ baseURL: apiUrl, extraHTTPHeaders: { Cookie: firstValue, ...CSRF } })
  const reuse = await thief.post('/api/auth/refresh')
  expect(reuse.status()).toBe(401)
  expect(await reuse.json()).toMatchObject({ code: 'REFRESH_TOKEN_INVALID' })
  expect(refreshCookieFrom(reuse)).toContain('Max-Age=0')

  const victim = await ctx.post('/api/auth/refresh', { headers: CSRF })
  expect(victim.status()).toBe(401)
  await thief.dispose()
  await ctx.dispose()
})

test('logout clears the cookie and ends the session', async ({ playwright }) => {
  const email = uniqueEmail('logout')
  const ctx = await playwright.request.newContext({ baseURL: apiUrl })
  await registerViaApi(ctx, { firstName: 'Ada', lastName: null, email, password: PASSWORD })
  await login(ctx, email)
  const out = await ctx.post('/api/auth/logout', { headers: CSRF })
  expect(out.status()).toBe(204)
  expect(refreshCookieFrom(out)).toBe('refresh_token=; Path=/api/auth; Max-Age=0; Expires=Thu, 01 Jan 1970 00:00:00 GMT; HttpOnly; SameSite=Strict')
  expect((await ctx.post('/api/auth/refresh', { headers: CSRF })).status()).toBe(401)
  await ctx.dispose()
})

test('verify-email pages are not cached and leak no referrer; resend has a cooldown', async ({ request }) => {
  await clearMail()
  const email = uniqueEmail('verify')
  await registerViaApi(request, { firstName: 'Ada', lastName: null, email, password: PASSWORD })
  const [mail] = await waitForMail(email)
  const token = new URL(verificationLink(mail)).searchParams.get('token')

  const page = await request.get(`/api/auth/verify-email?token=${token}`)
  expect(page.status()).toBe(200)
  expect(page.headers()['cache-control']).toBe('no-store')
  expect(page.headers()['referrer-policy']).toBe('no-referrer')
  expect(page.headers()['content-type']).toBe('text/html;charset=UTF-8')

  const { body } = await login(request, email)
  const resend = await request.post('/api/auth/resend-verification', { headers: { Authorization: `Bearer ${body.accessToken}` } })
  expect(resend.status()).toBe(429)
  expect(Number(resend.headers()['retry-after'])).toBeGreaterThan(0)

  const confirm = await request.post('/api/auth/verify-email', { form: { token } })
  expect(confirm.status()).toBe(200)
  const again = await request.post('/api/auth/verify-email', { form: { token } })
  expect(again.status()).toBe(400)
})

test('profile patch updates fields and rejects unknown ones', async ({ request }) => {
  const email = uniqueEmail('patch')
  await registerViaApi(request, { firstName: 'Ada', lastName: null, email, password: PASSWORD })
  const { body } = await login(request, email)
  const auth = { Authorization: `Bearer ${body.accessToken}` }

  const ok = await request.patch('/api/users/me', { headers: auth, data: { lastName: 'Byron', phone: '+905551112233', birthday: '1990-12-10' } })
  expect(ok.status(), await ok.text()).toBe(200)
  expect(await ok.json()).toMatchObject({ firstName: 'Ada', lastName: 'Byron', phone: '+905551112233', birthday: '1990-12-10', emailVerified: false })

  const bad = await request.patch('/api/users/me', { headers: auth, data: { email: 'x@example.com' } })
  expect(bad.status()).toBe(400)
  expect((await bad.json()).errors).toHaveProperty('email')
})

test('account deletion blocks login with ACCOUNT_PENDING_DELETION until restored', async ({ request }) => {
  const email = uniqueEmail('delete')
  await registerViaApi(request, { firstName: 'Ada', lastName: null, email, password: PASSWORD })
  const { body } = await login(request, email)
  const del = await request.post('/api/auth/delete-account', { headers: { Authorization: `Bearer ${body.accessToken}` }, data: { currentPassword: PASSWORD } })
  expect(del.status(), await del.text()).toBe(204)

  const blocked = await request.post('/api/auth/login', { data: { email, password: PASSWORD } })
  expect(blocked.status()).toBe(403)
  expect(await blocked.json()).toMatchObject({ code: 'ACCOUNT_PENDING_DELETION' })

  const wrong = await request.post('/api/auth/login', { data: { email, password: 'definitely the wrong one' } })
  expect(wrong.status()).toBe(401)

  const restore = await request.post('/api/auth/restore', { data: { email, password: PASSWORD } })
  expect(restore.status()).toBe(204)
  await login(request, email)
})

test('Google sign-in without a configured client id answers 503', async ({ request }) => {
  const res = await request.post('/api/auth/google', { data: { idToken: 'anything' } })
  expect(res.status()).toBe(503)
  expect(await res.json()).toMatchObject({ code: 'GOOGLE_SIGN_IN_UNAVAILABLE' })
})
