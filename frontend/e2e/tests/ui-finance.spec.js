import { expect, test } from '@playwright/test'
import {
  categoriesViaApi,
  createCategoryViaApi,
  createTransactionViaApi,
  dayIso,
  monthIso,
  openLoggedIn,
  setupUser,
  transactionsViaApi,
} from './helpers.mjs'

const byName = (categories, name) => categories.find((c) => c.name === name)

test('işlem ekle → listede gör → düzenle → sil', async ({ page, request }) => {
  const { email } = await setupUser(request)
  await openLoggedIn(page, email, '/transactions')

  await expect(page.getByRole('heading', { name: 'İşlemler', level: 1 })).toBeVisible()
  await expect(page.getByText('Bu ay henüz işlem yok')).toBeVisible()

  await page.getByRole('button', { name: 'İşlem ekle' }).first().click()
  const dialog = page.getByRole('dialog', { name: 'İşlem ekle' })
  await expect(dialog).toBeVisible()
  await dialog.getByLabel('Tutar').fill('250')
  await dialog.getByLabel('Kategori', { exact: true }).selectOption({ label: 'Market' })
  await dialog.getByLabel('Açıklama').fill('Haftalık alışveriş')
  await dialog.getByRole('button', { name: 'Kaydet' }).click()
  await expect(dialog).toHaveCount(0)

  const row = page.getByRole('button', { name: /Haftalık alışveriş/ })
  await expect(row).toContainText('Market')
  await expect(row).toContainText('−₺250,00')

  await row.click()
  const edit = page.getByRole('dialog', { name: 'İşlemi düzenle' })
  await expect(edit.getByLabel('Tutar')).toHaveValue('250,00')
  await edit.getByLabel('Tutar').fill('99,5')
  await edit.getByLabel('Açıklama').fill('Güncel not')
  await edit.getByRole('button', { name: 'Kaydet' }).click()
  await expect(edit).toHaveCount(0)

  const updated = page.getByRole('button', { name: /Güncel not/ })
  await expect(updated).toContainText('−₺99,50')
  await expect(page.getByRole('button', { name: /Haftalık alışveriş/ })).toHaveCount(0)

  await updated.click()
  await edit.getByRole('button', { name: 'Sil' }).click()
  await expect(edit.getByText('Bu işlem silinsin mi?')).toBeVisible()
  await edit.getByRole('button', { name: 'Evet, sil' }).click()
  await expect(edit).toHaveCount(0)
  await expect(page.getByText('Bu ay henüz işlem yok')).toBeVisible()
})

test('Türkçe tutar girişi 1.234,56 kaydedilir ve −₺1.234,56 olarak görünür', async ({ page, request }) => {
  const { email, auth } = await setupUser(request)
  await openLoggedIn(page, email, '/transactions')

  await page.getByRole('button', { name: 'İşlem ekle' }).first().click()
  const dialog = page.getByRole('dialog', { name: 'İşlem ekle' })
  await dialog.getByLabel('Tutar').fill('1.234,56')
  await dialog.getByLabel('Kategori', { exact: true }).selectOption({ label: 'Market' })
  await dialog.getByLabel('Açıklama').fill('Büyük alışveriş')
  await dialog.getByRole('button', { name: 'Kaydet' }).click()
  await expect(dialog).toHaveCount(0)

  await expect(page.getByRole('button', { name: /Büyük alışveriş/ })).toContainText('−₺1.234,56')
  await expect(page.getByText('Kalan').locator('..').getByText('−₺1.234,56')).toBeVisible()

  const list = await transactionsViaApi(request, auth)
  expect(list.items).toHaveLength(1)
  expect(Number(list.items[0].amount)).toBe(1234.56)
  expect(list.items[0].type).toBe('EXPENSE')
})

test('filtreler tür, kategori ve açıklama aramasıyla listeyi daraltır', async ({ page, request }) => {
  const { email, auth } = await setupUser(request)
  const categories = await categoriesViaApi(request, auth)
  const market = byName(categories, 'Market')
  const salary = byName(categories, 'Maaş')
  const other = categories.find((c) => c.type === 'EXPENSE' && c.id !== market.id)
  const date = dayIso(0, 1)
  await createTransactionViaApi(request, auth, { type: 'EXPENSE', amount: '100.00', occurredOn: date, categoryId: market.id, description: 'Migros alışverişi' })
  await createTransactionViaApi(request, auth, { type: 'EXPENSE', amount: '40.00', occurredOn: date, categoryId: other.id, description: 'Otobüs bileti' })
  await createTransactionViaApi(request, auth, { type: 'INCOME', amount: '5000.00', occurredOn: date, categoryId: salary.id, description: 'Aylık maaş' })

  await openLoggedIn(page, email, '/transactions')
  const migros = page.getByRole('button', { name: /Migros alışverişi/ })
  const bus = page.getByRole('button', { name: /Otobüs bileti/ })
  const pay = page.getByRole('button', { name: /Aylık maaş/ })
  await expect(migros).toBeVisible()
  await expect(bus).toBeVisible()
  await expect(pay).toBeVisible()

  await page.getByRole('radio', { name: 'Gelir' }).check()
  await expect(pay).toBeVisible()
  await expect(migros).toHaveCount(0)
  await expect(bus).toHaveCount(0)

  await page.getByRole('radio', { name: 'Gider' }).check()
  await expect(pay).toHaveCount(0)
  await expect(migros).toBeVisible()
  await expect(bus).toBeVisible()

  await page.getByLabel('Kategori', { exact: true }).selectOption({ label: 'Market' })
  await expect(migros).toBeVisible()
  await expect(bus).toHaveCount(0)

  await page.getByLabel('Kategori', { exact: true }).selectOption({ label: 'Tüm kategoriler' })
  await page.getByRole('radio', { name: 'Tümü' }).check()
  await page.getByLabel('Açıklamada ara').fill('otobüs')
  await expect(bus).toBeVisible()
  await expect(migros).toHaveCount(0)
  await expect(pay).toHaveCount(0)

  await page.getByLabel('Açıklamada ara').fill('zzz-yok')
  await expect(page.getByText('Filtrelere uyan işlem yok')).toBeVisible()

  await page.getByLabel('Açıklamada ara').fill('')
  await expect(migros).toBeVisible()
  await expect(bus).toBeVisible()
  await expect(pay).toBeVisible()
})

test('ay değiştirme önceki ayın işlemlerini gösterir ve ?month= yenilemede korunur', async ({ page, request }) => {
  const { email, auth } = await setupUser(request)
  const categories = await categoriesViaApi(request, auth)
  const market = byName(categories, 'Market')
  await createTransactionViaApi(request, auth, { type: 'EXPENSE', amount: '10.00', occurredOn: dayIso(0, 1), categoryId: market.id, description: 'Bu ayın işlemi' })
  await createTransactionViaApi(request, auth, { type: 'EXPENSE', amount: '20.00', occurredOn: dayIso(-1, 15), categoryId: market.id, description: 'Geçen ayın işlemi' })

  await openLoggedIn(page, email, '/transactions')
  await expect(page.getByRole('button', { name: /Bu ayın işlemi/ })).toBeVisible()
  await expect(page.getByRole('button', { name: /Geçen ayın işlemi/ })).toHaveCount(0)

  await page.getByRole('button', { name: 'Önceki ay' }).click()
  await expect(page).toHaveURL(new RegExp(`month=${monthIso(-1)}$`))
  await expect(page.getByRole('button', { name: /Geçen ayın işlemi/ })).toBeVisible()
  await expect(page.getByRole('button', { name: /Bu ayın işlemi/ })).toHaveCount(0)

  await page.reload()
  await expect(page).toHaveURL(new RegExp(`month=${monthIso(-1)}$`))
  await expect(page.getByRole('button', { name: /Geçen ayın işlemi/ })).toBeVisible()

  await page.getByRole('button', { name: 'Sonraki ay' }).click()
  await expect(page).toHaveURL(new RegExp(`month=${monthIso(0)}$`))
  await expect(page.getByRole('button', { name: /Bu ayın işlemi/ })).toBeVisible()
})

test('kategori ekle ve arşivle; arşivli kategori yeni işlemde görünmez, eski işlemde adı kalır', async ({ page, request }) => {
  const { email, auth } = await setupUser(request)
  await openLoggedIn(page, email, '/categories')

  await expect(page.getByRole('heading', { name: 'Kategoriler', level: 1 })).toBeVisible()
  const expenses = page.getByRole('region', { name: 'Gider kategorileri' })
  await page.getByRole('button', { name: 'Kategori ekle' }).click()
  const dialog = page.getByRole('dialog', { name: 'Kategori ekle' })
  await dialog.getByLabel('Ad', { exact: true }).fill('Kitap')
  await dialog.getByRole('button', { name: 'Kaydet' }).click()
  await expect(dialog).toHaveCount(0)
  await expect(page.getByText('Kategori eklendi')).toBeVisible()
  await expect(expenses.getByText('Kitap', { exact: true })).toBeVisible()

  const categories = await categoriesViaApi(request, auth)
  const kitap = byName(categories, 'Kitap')
  await createTransactionViaApi(request, auth, { type: 'EXPENSE', amount: '75.00', occurredOn: dayIso(0, 1), categoryId: kitap.id, description: 'Roman' })

  await page.getByRole('button', { name: 'Kitap kategorisini arşivle' }).click()
  await expect(page.getByText('Kategori arşivlendi')).toBeVisible()
  await expect(expenses.getByRole('button', { name: /Arşivdekiler \(1\)/ })).toBeVisible()

  await page.goto('/transactions')
  const row = page.getByRole('button', { name: /Roman/ })
  await expect(row).toContainText('Kitap')

  await page.getByRole('button', { name: 'İşlem ekle' }).first().click()
  const form = page.getByRole('dialog', { name: 'İşlem ekle' })
  const select = form.getByLabel('Kategori', { exact: true })
  await expect(select.locator('option', { hasText: 'Market' })).toHaveCount(1)
  await expect(select.locator('option', { hasText: 'Kitap' })).toHaveCount(0)
})

test('kullanımdaki kategoriyi silmek arşivleme önerir', async ({ page, request }) => {
  const { email, auth } = await setupUser(request)
  const kitap = await createCategoryViaApi(request, auth, { name: 'Kitap', type: 'EXPENSE' })
  await createTransactionViaApi(request, auth, { type: 'EXPENSE', amount: '12.50', occurredOn: dayIso(0, 1), categoryId: kitap.id })
  await createCategoryViaApi(request, auth, { name: 'Boş', type: 'EXPENSE' })

  await openLoggedIn(page, email, '/categories')
  const expenses = page.getByRole('region', { name: 'Gider kategorileri' })

  await page.getByRole('button', { name: 'Kitap kategorisini sil' }).click()
  await expect(page.getByText('Kitap silinsin mi?')).toBeVisible()
  await page.getByRole('button', { name: 'Evet, sil' }).click()
  await expect(page.getByText('Bu kategoride işlem var. Arşivlemek ister misin?')).toBeVisible()
  await page.getByRole('button', { name: 'Arşivle', exact: true }).click()
  await expect(page.getByText('Kategori arşivlendi')).toBeVisible()
  await expect(expenses.getByRole('button', { name: /Arşivdekiler \(1\)/ })).toBeVisible()

  await page.getByRole('button', { name: 'Boş kategorisini sil' }).click()
  await page.getByRole('button', { name: 'Evet, sil' }).click()
  await expect(page.getByText('Kategori silindi')).toBeVisible()
  await expect(expenses.getByText('Boş', { exact: true })).toHaveCount(0)
})

test('hesap sayfasındaki Bu ay kartı işlem eklenince güncellenir', async ({ page, request }) => {
  const { email } = await setupUser(request)
  await openLoggedIn(page, email, '/account')

  const card = page.getByRole('region', { name: 'Bu ay' })
  await expect(card.getByText('Henüz işlem yok')).toBeVisible()
  await card.getByRole('button', { name: 'İlk işlemini ekle' }).click()
  await expect(page).toHaveURL(/\/transactions$/)

  const dialog = page.getByRole('dialog', { name: 'İşlem ekle' })
  await expect(dialog).toBeVisible()
  await dialog.getByLabel('Tutar').fill('1.234,56')
  await dialog.getByLabel('Kategori', { exact: true }).selectOption({ label: 'Market' })
  await dialog.getByRole('button', { name: 'Kaydet' }).click()
  await expect(dialog).toHaveCount(0)

  await page.goto('/account')
  await expect(card.getByText('En çok harcanan')).toBeVisible()
  await expect(card).toContainText('1.234,56')
  await expect(card).toContainText('Market')
  await expect(card).toContainText('%100,0')
  await expect(card.getByText('Henüz işlem yok')).toHaveCount(0)
  await expect(card.getByRole('link', { name: 'Tüm işlemler' })).toHaveAttribute('href', '/transactions')
})

test('mobil genişlikte işlem formu tam ekran açılır', async ({ page, request }) => {
  const { email } = await setupUser(request)
  await page.setViewportSize({ width: 390, height: 844 })
  await openLoggedIn(page, email, '/transactions')

  await page.getByRole('button', { name: 'İşlem ekle' }).first().click()
  const dialog = page.getByRole('dialog', { name: 'İşlem ekle' })
  await expect(dialog).toBeVisible()
  await expect(dialog.getByLabel('Tutar')).toBeVisible()

  await expect.poll(async () => {
    const box = await page.locator('.panel').boundingBox()
    return box && [Math.round(box.x), Math.round(box.y), Math.round(box.width), Math.round(box.height)]
  }).toEqual([0, 0, 390, 844])

  await dialog.getByLabel('Tutar').fill('50')
  await dialog.getByLabel('Kategori', { exact: true }).selectOption({ label: 'Market' })
  await dialog.getByRole('button', { name: 'Kaydet' }).click()
  await expect(dialog).toHaveCount(0)
  await expect(page.getByRole('button', { name: /Market/ }).first()).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390)
})

test('doğrulama hataları Türkçe gösterilir', async ({ page, request }) => {
  const { email, auth } = await setupUser(request)
  await createCategoryViaApi(request, auth, { name: 'Kitap', type: 'EXPENSE' })
  await openLoggedIn(page, email, '/transactions')

  await page.getByRole('button', { name: 'İşlem ekle' }).first().click()
  const form = page.getByRole('dialog', { name: 'İşlem ekle' })
  await form.getByRole('button', { name: 'Kaydet' }).click()
  await expect(form.getByText('Geçerli bir tutar gir')).toBeVisible()
  await expect(form.getByText('Kategori zorunlu')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(form).toHaveCount(0)

  await page.goto('/categories')
  await page.getByRole('button', { name: 'Kategori ekle' }).click()
  const dialog = page.getByRole('dialog', { name: 'Kategori ekle' })
  await dialog.getByRole('button', { name: 'Kaydet' }).click()
  await expect(dialog.getByText('Ad zorunlu')).toBeVisible()

  await dialog.getByLabel('Ad', { exact: true }).fill('kitap')
  await dialog.getByRole('button', { name: 'Kaydet' }).click()
  await expect(dialog.getByText('Bu isimde bir kategori zaten var')).toBeVisible()
  await expect(dialog.getByLabel('Ad', { exact: true })).toHaveAttribute('aria-describedby', 'cat-name-err')
})

function csvFile(name, text) {
  return { name, mimeType: 'text/csv', buffer: Buffer.from(text, 'utf-8') }
}

function trDate(offset, day) {
  const [y, m] = monthIso(offset).split('-')
  return `${String(day).padStart(2, '0')}.${m}.${y}`
}

test('CSV içe aktarma: önizle → aktar → CSV etiketi → tekrar yükle → geri al', async ({ page, request }) => {
  const { email, auth } = await setupUser(request)
  await openLoggedIn(page, email, '/transactions')

  const csv = [
    'Tarih;Açıklama;Tutar;Kategori',
    `${trDate(0, 1)};Migros şarküteri;-1.234,56;Market`,
    `${trDate(0, 2)};Aylık maaş ödemesi;25.000,00;Maaş`,
    '',
  ].join('\r\n')
  const file = csvFile('ekstre-aralık.csv', csv)

  await page.getByRole('button', { name: 'İçe aktar' }).click()
  const dialog = page.getByRole('dialog', { name: 'Dosyadan içe aktar' })
  await expect(dialog.getByText('Henüz içe aktarma yok')).toBeVisible()
  await dialog.getByLabel('CSV dosyası').setInputFiles(file)

  await expect(dialog.getByText('2 satır okundu · 2 geçerli · 0 daha önce aktarılmış')).toBeVisible()
  const market = dialog.getByRole('row', { name: /Migros şarküteri/ })
  const salary = dialog.getByRole('row', { name: /Aylık maaş ödemesi/ })
  await expect(market).toContainText('−₺1.234,56')
  await expect(salary).toContainText('+₺25.000,00')
  await expect(market.getByRole('combobox')).toHaveValue(String(byName(await categoriesViaApi(request, auth), 'Market').id))
  await expect(salary.getByRole('combobox').locator('option:checked')).toHaveText('Maaş')
  await expect(market.getByRole('checkbox')).toBeChecked()
  await expect(salary.getByRole('checkbox')).toBeChecked()

  await dialog.getByRole('button', { name: '2 işlemi aktar' }).click()
  await expect(dialog).toHaveCount(0)
  await expect(page.getByText('2 işlem içe aktarıldı', { exact: true })).toBeVisible()

  const marketRow = page.getByRole('button', { name: /Migros şarküteri/ })
  const salaryRow = page.getByRole('button', { name: /Aylık maaş ödemesi/ })
  await expect(marketRow).toContainText('−₺1.234,56')
  await expect(marketRow.getByLabel("CSV'den aktarıldı")).toHaveText('CSV')
  await expect(salaryRow.getByLabel("CSV'den aktarıldı")).toBeVisible()
  await expect(page.getByText('Kalan').locator('..').getByText('₺23.765,44')).toBeVisible()
  const list = await transactionsViaApi(request, auth)
  expect(list.items.filter((t) => t.source === 'IMPORT')).toHaveLength(2)

  await page.getByRole('button', { name: 'İçe aktar' }).click()
  await expect(dialog.getByText('ekstre-aralık.csv')).toBeVisible()
  await expect(dialog.getByText(/2 işlem ·/)).toBeVisible()
  await dialog.getByLabel('CSV dosyası').setInputFiles(file)
  await expect(dialog.getByText('2 satır okundu · 2 geçerli · 2 daha önce aktarılmış')).toBeVisible()
  await expect(dialog.getByRole('row', { name: /Migros şarküteri/ }).getByText('Daha önce aktarıldı')).toBeVisible()
  await expect(dialog.getByRole('row', { name: /Migros şarküteri/ }).getByRole('checkbox')).not.toBeChecked()
  await expect(dialog.getByRole('row', { name: /Aylık maaş ödemesi/ }).getByRole('checkbox')).not.toBeChecked()
  await expect(dialog.getByRole('button', { name: '0 işlemi aktar' })).toBeDisabled()

  await dialog.getByRole('button', { name: 'Geri', exact: true }).click()
  await dialog.getByRole('button', { name: /içe aktarmasını geri al/ }).click()
  await expect(dialog.getByText('Bu içe aktarmadaki 2 işlem silinsin mi?')).toBeVisible()
  await dialog.getByRole('button', { name: 'Evet, geri al' }).click()
  await expect(dialog.getByText('Henüz içe aktarma yok')).toBeVisible()
  await dialog.getByRole('button', { name: 'Kapat' }).click()
  await expect(dialog).toHaveCount(0)
  await expect(page.getByText('Bu ay henüz işlem yok')).toBeVisible()
  await expect(page.getByText('Kalan').locator('..').getByText('₺0,00')).toBeVisible()
})

test('CSV içe aktarma: kategori seçilmeyen satır aktarmayı engeller', async ({ page, request }) => {
  const { email } = await setupUser(request)
  await openLoggedIn(page, email, '/transactions')

  await page.getByRole('button', { name: 'İçe aktar' }).click()
  const dialog = page.getByRole('dialog', { name: 'Dosyadan içe aktar' })
  await dialog.getByLabel('CSV dosyası').setInputFiles(csvFile('kategorisiz.csv', `Tarih;Tutar\n${trDate(0, 1)};-75,50\n`))
  await expect(dialog.getByText('Seçili satırların hepsine kategori seç')).toBeVisible()
  await expect(dialog.getByRole('button', { name: '1 işlemi aktar' })).toBeDisabled()
  await dialog.getByRole('row').nth(1).getByRole('combobox').selectOption({ label: 'Market' })
  await expect(dialog.getByRole('button', { name: '1 işlemi aktar' })).toBeEnabled()
})

test('CSV içe aktarma: Tutar sütunu olmayan dosya Türkçe hata gösterir', async ({ page, request }) => {
  const { email } = await setupUser(request)
  await openLoggedIn(page, email, '/transactions')

  await page.getByRole('button', { name: 'İçe aktar' }).click()
  const dialog = page.getByRole('dialog', { name: 'Dosyadan içe aktar' })
  await dialog.getByLabel('CSV dosyası').setInputFiles(csvFile('eksik.csv', `Tarih;Açıklama\n${trDate(0, 1)};Market\n`))
  await expect(dialog.getByText('Dosyada Tarih ve Tutar sütunları olmalı')).toBeVisible()
  await expect(dialog.getByText('CSV dosyası')).toBeVisible()
})
