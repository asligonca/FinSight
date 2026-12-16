import { expect, test } from '@playwright/test'
import { categoriesViaApi, createTransactionViaApi, dayIso, monthIso, openLoggedIn, setupUser, transactionsViaApi } from './helpers.mjs'

async function createCardViaApi(request, auth, body) {
  const res = await request.post('/api/cards', { headers: auth, data: body })
  expect(res.status(), await res.text()).toBe(201)
  return res.json()
}

async function cardsViaApi(request, auth) {
  const res = await request.get('/api/cards', { headers: auth })
  expect(res.status(), await res.text()).toBe(200)
  return res.json()
}

function trDate(offset, day) {
  const [y, m] = monthIso(offset).split('-')
  return `${String(day).padStart(2, '0')}.${m}.${y}`
}

test('kart ekle → kullanım çubuğu → düzenle; başlangıç tutarı açıklanır', async ({ page, request }) => {
  const { email, auth } = await setupUser(request, 'card')
  await openLoggedIn(page, email, '/cards')

  await expect(page.getByRole('heading', { name: 'Kartlarım', level: 1 })).toBeVisible()
  await expect(page.getByText('Henüz kart eklemedin')).toBeVisible()
  await expect(page.getByText(/bakiyesini ya da limitini bir kez elle girersin/)).toBeVisible()

  await page.getByRole('button', { name: 'Kart ekle' }).first().click()
  const dialog = page.getByRole('dialog', { name: 'Kart ekle' })
  await expect(dialog.getByText('Başlangıç tutarları.')).toBeVisible()
  await dialog.getByLabel('Kart adı').fill('Axess')
  await dialog.getByLabel('Banka adı').fill('Akbank')
  await dialog.getByLabel('Son 4 hane').fill('1234')
  await expect(dialog.getByLabel('Son 4 hane')).toHaveValue('1234')
  await dialog.getByLabel('Toplam limit').fill('50.000')
  await dialog.getByLabel('Kullanılabilir limit').fill('60.000')
  await dialog.getByRole('button', { name: 'Kaydet' }).click()
  await expect(dialog.getByText('Kullanılabilir limit toplam limitten büyük olamaz')).toBeVisible()

  await dialog.getByLabel('Kullanılabilir limit').fill('32.500')
  await dialog.getByRole('button', { name: 'Kaydet' }).click()
  await expect(dialog).toHaveCount(0)
  await expect(page.getByText('Kart eklendi')).toBeVisible()

  const tile = page.getByRole('listitem').filter({ hasText: 'Axess' })
  await expect(tile).toContainText('Akbank')
  await expect(tile).toContainText('•••• 1234')
  await expect(tile).toContainText('Kredi kartı')
  await expect(tile.getByRole('progressbar')).toHaveAttribute('aria-valuenow', '35')
  await expect(tile).toContainText('%35')
  await expect(tile).toContainText('₺32.500,00')
  await expect(tile).toContainText('Sonrasında yansıtılacak işlem yok')

  await tile.getByRole('button', { name: 'Axess kartını düzenle' }).click()
  const edit = page.getByRole('dialog', { name: 'Kartı düzenle' })
  await expect(edit.getByLabel('Toplam limit')).toHaveValue('50000,00')
  await edit.getByLabel('Kullanılabilir limit').fill('5.000')
  await edit.getByRole('button', { name: 'Kaydet' }).click()
  await expect(edit).toHaveCount(0)
  await expect(tile.getByRole('progressbar')).toHaveAttribute('aria-valuenow', '90')

  const [card] = await cardsViaApi(request, auth)
  expect(Number(card.availableLimit)).toBe(5000)
  expect(card.lastFour).toBe('1234')
})

test('banka kartı bakiyesi gösterilir; aynı ad ikinci kez eklenemez', async ({ page, request }) => {
  const { email, auth } = await setupUser(request, 'card')
  await createCardViaApi(request, auth, { type: 'DEBIT', name: 'Vadesiz', bankName: 'Ziraat', color: '#00796B', balance: '1250.75' })
  await openLoggedIn(page, email, '/cards')

  const tile = page.getByRole('listitem').filter({ hasText: 'Vadesiz' })
  await expect(tile).toContainText('Banka kartı')
  await expect(tile).toContainText('Güncel bakiye')
  await expect(tile).toContainText('₺1.250,75')
  await expect(tile.getByRole('progressbar')).toHaveCount(0)

  await page.getByRole('button', { name: 'Kart ekle' }).click()
  const dialog = page.getByRole('dialog', { name: 'Kart ekle' })
  await dialog.getByRole('radio', { name: 'Banka kartı' }).check({ force: true })
  await dialog.getByLabel('Kart adı').fill('vadesiz')
  await dialog.getByLabel('Banka adı').fill('Ziraat')
  await dialog.getByLabel('Mevcut bakiye').fill('10')
  await dialog.getByRole('button', { name: 'Kaydet' }).click()
  await expect(dialog.getByText('Bu isimde bir kartın zaten var')).toBeVisible()
})

test('karta bağlanan harcama bakiyeden düşer; düzenleyince yeni başlangıç olur', async ({ page, request }) => {
  const { email, auth } = await setupUser(request, 'card')
  const market = (await categoriesViaApi(request, auth)).find((c) => c.name === 'Market')
  const card = await createCardViaApi(request, auth, { type: 'DEBIT', name: 'Vadesiz', bankName: 'Ziraat', color: '#00796B', balance: '1000' })
  const today = new Date().toISOString().slice(0, 10)
  await createTransactionViaApi(request, auth, { type: 'EXPENSE', amount: '250', occurredOn: today, categoryId: market.id, description: 'Kartla market', cardId: card.id })
  await openLoggedIn(page, email, '/cards')

  const tile = page.getByRole('listitem').filter({ hasText: 'Vadesiz' })
  await expect(tile).toContainText('Güncel bakiye₺750,00')
  await expect(tile).toContainText('Bu ay harcanan₺250,00')
  await expect(tile).toContainText('Sonrasında 1 işlem yansıtıldı (−₺250,00)')

  await tile.getByRole('button', { name: 'Vadesiz kartını düzenle' }).click()
  const edit = page.getByRole('dialog', { name: 'Kartı düzenle' })
  await expect(edit.getByLabel('Mevcut bakiye')).toHaveValue('750,00')
  await edit.getByLabel('Mevcut bakiye').fill('2.000')
  await edit.getByRole('button', { name: 'Kaydet' }).click()
  await expect(edit).toHaveCount(0)
  await expect(tile).toContainText('Güncel bakiye₺2.000,00')
  await expect(tile).toContainText('Sonrasında yansıtılacak işlem yok')
})

test('işlemler kart filtresiyle daralır; karttan İşlemler linki filtreli açılır', async ({ page, request }) => {
  const { email, auth } = await setupUser(request, 'card')
  const market = (await categoriesViaApi(request, auth)).find((c) => c.name === 'Market')
  const axess = await createCardViaApi(request, auth, { type: 'CREDIT', name: 'Axess', bankName: 'Akbank', color: '#C8102E', creditLimit: 1000, availableLimit: 800 })
  await createTransactionViaApi(request, auth, { type: 'EXPENSE', amount: '40', occurredOn: dayIso(0, 1), categoryId: market.id, description: 'Kartlı alışveriş', cardId: axess.id })
  await createTransactionViaApi(request, auth, { type: 'EXPENSE', amount: '15', occurredOn: dayIso(0, 2), categoryId: market.id, description: 'Nakit alışveriş' })

  await openLoggedIn(page, email, '/transactions')
  await expect(page.getByRole('button', { name: /Kartlı alışveriş/ })).toContainText('Axess')
  await page.getByLabel('Kart', { exact: true }).selectOption({ label: 'Axess' })
  await expect(page.getByRole('button', { name: /Nakit alışveriş/ })).toHaveCount(0)
  await expect(page.getByRole('button', { name: /Kartlı alışveriş/ })).toBeVisible()

  await page.goto('/cards')
  await page.getByRole('link', { name: 'Axess işlemlerini gör' }).click()
  await expect(page.getByRole('heading', { name: 'İşlemler', level: 1 })).toBeVisible()
  await expect(page.getByLabel('Kart', { exact: true })).toHaveValue(String(axess.id))
  await expect(page.getByRole('button', { name: /Nakit alışveriş/ })).toHaveCount(0)

  await page.getByLabel('Kart', { exact: true }).selectOption({ label: 'Tüm kartlar' })
  await page.getByRole('button', { name: /Nakit alışveriş/ }).click()
  const edit = page.getByRole('dialog', { name: 'İşlemi düzenle' })
  await edit.getByLabel('Kart', { exact: true }).selectOption({ label: 'Axess' })
  await edit.getByRole('button', { name: 'Kaydet' }).click()
  await expect(edit).toHaveCount(0)
  const list = await transactionsViaApi(request, auth, `?cardId=${axess.id}`)
  expect(list.items).toHaveLength(2)
})

test('CSV içe aktarmada seçilen kart tüm satırlara bağlanır', async ({ page, request }) => {
  const { email, auth } = await setupUser(request, 'card')
  const axess = await createCardViaApi(request, auth, { type: 'CREDIT', name: 'Axess', bankName: 'Akbank', color: '#C8102E', creditLimit: 1000, availableLimit: 800 })
  await openLoggedIn(page, email, '/transactions')

  const csv = ['Tarih;Açıklama;Tutar;Kategori', `${trDate(0, 3)};Kartlı market;-45,00;Market`, ''].join('\r\n')
  await page.getByRole('button', { name: 'İçe aktar' }).click()
  const dialog = page.getByRole('dialog', { name: 'Dosyadan içe aktar' })
  await dialog.getByLabel('Hangi kart?').selectOption({ label: 'Axess' })
  await dialog.getByLabel('CSV dosyası').setInputFiles({ name: 'axess.csv', mimeType: 'text/csv', buffer: Buffer.from(csv, 'utf-8') })
  await expect(dialog.getByText('Kart: Axess')).toBeVisible()
  await dialog.getByRole('button', { name: '1 işlemi aktar' }).click()
  await expect(dialog).toHaveCount(0)

  await expect(page.getByRole('button', { name: /Kartlı market/ })).toContainText('Axess')
  const list = await transactionsViaApi(request, auth, `?cardId=${axess.id}`)
  expect(list.items).toHaveLength(1)
  expect(list.items[0].source).toBe('IMPORT')
})

test('kartı olmayan kullanıcıda kart alanları görünmez', async ({ page, request }) => {
  const { email } = await setupUser(request, 'card')
  await openLoggedIn(page, email, '/transactions')

  await expect(page.getByRole('heading', { name: 'İşlemler', level: 1 })).toBeVisible()
  await expect(page.getByLabel('Kart', { exact: true })).toHaveCount(0)
  await page.getByRole('button', { name: 'İşlem ekle' }).first().click()
  await expect(page.getByRole('dialog', { name: 'İşlem ekle' }).getByLabel('Kart', { exact: true })).toHaveCount(0)
})

for (const [type, amount, available] of [['INCOME', 300, 1100], ['EXPENSE', 900, -100]]) {
  test(`limit dışı bakiyede yalnız ad ve renk değişir (${available})`, async ({ page, request }) => {
    const { email, auth } = await setupUser(request, 'card')
    const category = (await categoriesViaApi(request, auth)).find((c) => c.type === type && !c.archived)
    const card = await createCardViaApi(request, auth, { type: 'CREDIT', name: 'Axess', bankName: 'Akbank', color: '#C8102E', creditLimit: 1000, availableLimit: 800 })
    await createTransactionViaApi(request, auth, { type, amount: String(amount), occurredOn: new Date().toISOString().slice(0, 10), categoryId: category.id, cardId: card.id })
    const [before] = await cardsViaApi(request, auth)
    expect(Number(before.currentAvailableLimit)).toBe(available)
    await openLoggedIn(page, email, '/cards')
    await page.getByRole('button', { name: 'Axess kartını düzenle' }).click()
    const edit = page.getByRole('dialog', { name: 'Kartı düzenle' })
    await edit.getByLabel('Kart adı').fill('Yeni kart')
    const color = edit.locator('input[name="card-color"]:not(:checked)').first()
    const value = await color.inputValue()
    await color.check({ force: true })
    const sent = page.waitForRequest((r) => r.method() === 'PATCH' && r.url().endsWith('/api/cards/' + card.id))
    await edit.getByRole('button', { name: 'Kaydet' }).click()
    await expect(edit).toHaveCount(0)
    expect((await sent).postDataJSON()).toEqual({ name: 'Yeni kart', color: value })
    const [after] = await cardsViaApi(request, auth)
    expect(after.amountsUpdatedAt).toBe(before.amountsUpdatedAt)
    expect(after.currentAvailableLimit).toBe(before.currentAvailableLimit)
    expect(after.availableLimit).toBe(before.availableLimit)
  })
}
