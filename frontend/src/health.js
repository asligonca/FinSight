import { formatPercent } from './money.js'

export const LEVELS = {
  EXCELLENT: ['Çok iyi', 'is-good'],
  GOOD: ['İyi', 'is-good'],
  FAIR: ['Orta', 'is-mid'],
  POOR: ['Dikkat gerekiyor', 'is-low'],
}

export const factorText = ({ type, value }) => {
  if (type === 'SAVINGS_RATE') {
    return ['Birikim oranı', value < 0 ? `Gelirinden ${formatPercent(-value)} fazla harcadın.` : `Gelirinin ${formatPercent(value)} kadarını biriktirdin.`]
  }
  if (type === 'SPENDING_STABILITY') {
    return ['Harcama istikrarı', value <= 10 ? 'Aylık giderlerin dengeli ilerliyor.' : `Aylık giderlerin ortalamadan ${formatPercent(value)} sapıyor.`]
  }
  if (type === 'SPENDING_TREND') {
    if (value > 0) return ['Gider eğilimi', `Bu ayki giderin önceki ayların ortalamasından ${formatPercent(value)} fazla.`]
    return ['Gider eğilimi', value < 0 ? `Bu ayki giderin önceki ayların ortalamasından ${formatPercent(-value)} az.` : 'Bu ayki giderin önceki ayların ortalamasıyla aynı.']
  }
  return ['Kategori dengesi', `Giderlerinin ${formatPercent(value)} kadarı tek bir kategoriye gitti.`]
}

export const tone = (score) => (score >= 70 ? 'is-good' : score >= 40 ? 'is-mid' : 'is-low')
