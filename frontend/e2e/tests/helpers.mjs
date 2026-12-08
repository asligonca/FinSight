import { expect } from '@playwright/test'
import crypto from 'node:crypto'

export const PASSWORD = 'correct horse battery staple'

export function uniqueEmail(prefix = 'user') {
  return `${prefix}.${crypto.randomUUID().slice(0, 8)}@example.com`
}

// Parola alanındaki "Parolayı göster" düğmesinin etiketi "Parola" içerdiği için etiketler tam eşleşmeyle aranır.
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
