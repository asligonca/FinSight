import { expect, test } from '@playwright/test'
import { categoriesViaApi, createTransactionViaApi, dayIso, openLoggedIn, setupUser } from './helpers.mjs'

const byName = (categories, name) => categories.find((c) => c.name === name)

async function spend(request, auth, rows) {
  const categories = await categoriesViaApi(request, auth)
  for (const [offset, name, amount, type = 'EXPENSE'] of rows) {
    await createTransactionViaApi(request, auth, { type, amount, occurredOn: dayIso(offset), categoryId: byName(categories, name).id })
  }
}

test('bütçe ekle, limiti aş, düzenle, sonraki aya kopyala, sil', async ({ page, request }) => {
  const { email, auth } = await setupUser(request, 'bud')
  await spend(request, auth, [[0, 'Market', '900.00']])
  await openLoggedIn(page, email, '/budgets')

  await expect(page.getByText('Bu ay için bütçen yok')).toBeVisible()
  await page.getByRole('button', { name: 'Bütçe ekle', exact: true }).click()
  const add = page.getByRole('dialog', { name: 'Bütçe ekle' })
  await add.getByRole('button', { name: 'Kaydet' }).click()
  await expect(add.getByText('Kategori zorunlu')).toBeVisible()
  await add.getByLabel('Kategori', { exact: true }).selectOption({ label: 'Market' })
  await add.getByLabel('Aylık limit (₺)').fill('750,50')
  await add.getByRole('button', { name: 'Kaydet' }).click()
  await expect(add).toHaveCount(0)
  await expect(page.getByText(/Limit aşıldı/)).toBeVisible()
  await expect(page.getByText('₺149,50 aşım')).toBeVisible()

  await page.getByRole('button', { name: 'Market bütçesini düzenle' }).click()
  const edit = page.getByRole('dialog', { name: 'Bütçeyi düzenle' })
  await expect(edit.getByLabel('Aylık limit (₺)')).toHaveValue('750,50')
  await edit.getByLabel('Aylık limit (₺)').fill('3000')
  await edit.getByRole('button', { name: 'Kaydet' }).click()
  await expect(page.getByText(/Limit içinde/)).toBeVisible()

  await page.getByRole('button', { name: 'Sonraki ay' }).click()
  await expect(page.getByText('Bu ay için bütçen yok')).toBeVisible()
  await page.getByRole('button', { name: 'Geçen aydan kopyala' }).click()
  await expect(page.getByText(/1 bütçe .* ayından kopyalandı/)).toBeVisible()

  await page.getByRole('button', { name: 'Market bütçesini sil' }).click()
  await page.getByRole('button', { name: 'Evet, sil' }).click()
  await expect(page.getByText('Bu ay için bütçen yok')).toBeVisible()
})

test('tahmin geçmiş aylardan hesaplanır ve öneri bütçeye dönüşür', async ({ page, request }) => {
  const { email, auth } = await setupUser(request, 'fc')
  await spend(request, auth, [[-2, 'Market', '100.00'], [-1, 'Market', '200.00']])
  await openLoggedIn(page, email, '/budgets')

  await expect(page.locator('.bud-forecast')).toHaveText('₺166,67')
  await page.getByRole('button', { name: 'Öneriyi uygula' }).click()
  await expect(page.getByText('1 bütçe tahmine göre eklendi')).toBeVisible()
  await expect(page.getByRole('progressbar', { name: 'Market bütçesi' })).toBeVisible()
  await expect(page.getByText('₺170,00 kaldı')).toBeVisible()
})

test('analiz dönem toplamlarını, öne çıkanları ve tabloyu gösterir', async ({ page, request }) => {
  const { email, auth } = await setupUser(request, 'an')
  await spend(request, auth, [
    [-2, 'Market', '100.00'], [-1, 'Market', '100.00'], [0, 'Market', '900.00'],
    [0, 'Maaş', '2000.00', 'INCOME'],
  ])
  await openLoggedIn(page, email, '/analytics')

  await expect(page.getByRole('heading', { name: 'Finansal sağlık puanı' })).toBeVisible()
  await expect(page.locator('.an-score')).toContainText('40')
  await expect(page.locator('.an-health .chip')).toHaveText('Orta')
  await expect(page.getByText('Gelirinin %55 kadarını biriktirdin.')).toBeVisible()
  await expect(page.getByText(/Market harcaman .*%800 artış/)).toBeVisible()
  await expect(page.getByText(/en çok Market kategorisine harcadın/)).toBeVisible()
  await page.getByText('Tablo olarak göster').click()
  await expect(page.getByRole('table').getByRole('row')).toHaveCount(7)
  await page.getByRole('radio', { name: '3 ay' }).click()
  await expect(page.getByRole('table').getByRole('row')).toHaveCount(4)
})

test('işlemi olmayan ay için sağlık puanı hesaplanamaz', async ({ page, request }) => {
  const { email } = await setupUser(request, 'anh')
  await openLoggedIn(page, email, '/analytics')

  await expect(page.getByRole('heading', { name: 'Finansal sağlık puanı' })).toBeVisible()
  await expect(page.getByText(/için puan hesaplanamadı/)).toBeVisible()
})
