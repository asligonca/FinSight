import { expect } from '@playwright/test'
import crypto from 'node:crypto'

export const PASSWORD = 'correct horse battery staple'

export function uniqueEmail(prefix = 'user') {
  return `${prefix}.${crypto.randomUUID().slice(0, 8)}@example.com`
}

// Arayüzü İngilizce sabitler (dil seçimi localStorage'da tutulur).
export async function useEnglish(page) {
  await page.addInitScript(() => localStorage.setItem('finsight.lang', 'en'))
}

export async function registerViaUi(page, { firstName = 'Ada', lastName = 'Lovelace', email, password = PASSWORD }) {
  await page.goto('/register')
  await page.getByLabel('First name').fill(firstName)
  if (lastName) await page.getByLabel('Last name (optional)').fill(lastName)
  await page.getByLabel('Email').fill(email)
  await page.getByLabel('Password').fill(password)
  await page.getByRole('button', { name: 'Create account' }).click()
}

export async function loginViaUi(page, email, password = PASSWORD) {
  await page.getByLabel('Email').fill(email)
  await page.getByLabel('Password').fill(password)
  await page.getByRole('main').getByRole('button', { name: 'Sign in' }).click()
}

export async function registerViaApi(request, body) {
  const res = await request.post('/api/auth/register', { data: body })
  expect(res.status(), await res.text()).toBe(201)
  return res.json()
}
