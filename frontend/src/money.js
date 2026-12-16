let formatter

function currencyFormatter() {
  if (!formatter) formatter = new Intl.NumberFormat('tr-TR', { style: 'currency', currency: 'TRY' })
  return formatter
}

export function parseAmount(text) {
  if (typeof text !== 'string') return null
  let s = text.trim().replace(/[\s ₺]/g, '').replace(/tl/gi, '')
  if (!s) return null
  const commas = s.split(',').length - 1
  const dots = s.split('.').length - 1
  if (commas && dots) {
    const decimal = s.lastIndexOf(',') > s.lastIndexOf('.') ? ',' : '.'
    const thousands = decimal === ',' ? '.' : ','
    s = s.split(thousands).join('')
    if (s.split(decimal).length - 1 > 1) return null
    s = s.replace(decimal, '.')
  } else if (commas) {
    if (commas > 1) return null
    s = s.replace(',', '.')
  } else if (dots) {
    if (dots > 1 || /^[^.]*\.\d{3}$/.test(s)) s = s.split('.').join('')
  }
  return /^\d+(\.\d{1,2})?$/.test(s) ? s : null
}

export function formatMoney(value) {
  return currencyFormatter().format(Number(value))
}

export function formatSignedMoney(amount, type) {
  const text = currencyFormatter().format(Math.abs(Number(amount)))
  return `${type === 'INCOME' ? '+' : '−'}${text}`
}

export function toAmountInput(value) {
  const n = Number(value)
  if (!Number.isFinite(n)) return ''
  return n.toFixed(2).replace('.', ',')
}
