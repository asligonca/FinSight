import { expect } from '@playwright/test'
import crypto from 'node:crypto'

export const PASSWORD = 'correct horse battery staple 42'

export function uniqueEmail(prefix = 'user') {
  return `${prefix}.${crypto.randomUUID().slice(0, 8)}@example.com`
}

export const field = (page, label) => page.getByLabel(label, { exact: true })

export async function registerViaUi(page, { firstName = 'Ada', lastName = 'Lovelace', email, password = PASSWORD }) {
  await page.goto('/register')
  await field(page, 'Ad').fill(firstName)
  if (lastName) await field(page, 'Soyad').fill(lastName)
  await field(page, 'E-posta').fill(email)
  await field(page, 'Parola').fill(password)
  await page.getByRole('button', { name: 'Hesap oluştur', exact: true }).click()
}

export async function loginViaUi(page, email, password = PASSWORD) {
  await field(page, 'E-posta').fill(email)
  await field(page, 'Parola').fill(password)
  await page.getByRole('main').getByRole('button', { name: 'Giriş yap', exact: true }).click()
}

export async function registerViaApi(request, body) {
  const res = await request.post('/api/auth/register', { data: body })
  expect(res.status(), await res.text()).toBe(201)
  return res.json()
}

export async function loginViaApi(request, email, password = PASSWORD) {
  const res = await request.post('/api/auth/login', { data: { email, password } })
  expect(res.status(), await res.text()).toBe(200)
  const body = await res.json()
  return { Authorization: `Bearer ${body.accessToken}` }
}

export async function setupUser(request, prefix = 'fin') {
  const email = uniqueEmail(prefix)
  await registerViaApi(request, { firstName: 'Ada', lastName: 'Lovelace', email, password: PASSWORD })
  const auth = await loginViaApi(request, email)
  return { email, auth }
}

export async function categoriesViaApi(request, auth, query = '') {
  const res = await request.get(`/api/categories${query}`, { headers: auth })
  expect(res.status(), await res.text()).toBe(200)
  return res.json()
}

export async function createCategoryViaApi(request, auth, body) {
  const res = await request.post('/api/categories', { headers: auth, data: { color: '#8E24AA', icon: 'book', ...body } })
  expect(res.status(), await res.text()).toBe(201)
  return res.json()
}

export async function createTransactionViaApi(request, auth, body) {
  const res = await request.post('/api/transactions', { headers: auth, data: body })
  expect(res.status(), await res.text()).toBe(201)
  return res.json()
}

export async function transactionsViaApi(request, auth, query = '') {
  const res = await request.get(`/api/transactions${query}`, { headers: auth })
  expect(res.status(), await res.text()).toBe(200)
  return res.json()
}

const pad = (n) => String(n).padStart(2, '0')

export function monthIso(offset = 0) {
  const d = new Date()
  const index = d.getFullYear() * 12 + d.getMonth() + offset
  return `${Math.floor(index / 12)}-${pad((index % 12) + 1)}`
}

export function dayIso(offset = 0, day = 1) {
  return `${monthIso(offset)}-${pad(day)}`
}

export async function openLoggedIn(page, email, path) {
  await page.goto('/login')
  await loginViaUi(page, email)
  await expect(page).toHaveURL(/\/account$/)
  if (path !== '/account') await page.goto(path)
}
