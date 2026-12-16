const pad = (n) => String(n).padStart(2, '0')

const monthFormat = new Intl.DateTimeFormat('tr-TR', { month: 'long', year: 'numeric' })
const dayFormat = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long', weekday: 'long' })

const parts = (text) => text.split('-').map(Number)

export function currentMonth() {
  const d = new Date()
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}`
}

export function todayIso() {
  const d = new Date()
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`
}

export function shiftMonth(month, delta) {
  const [y, m] = parts(month)
  const index = y * 12 + (m - 1) + delta
  return `${Math.floor(index / 12)}-${pad((index % 12) + 1)}`
}

export function monthRange(month) {
  const [y, m] = parts(month)
  const last = new Date(y, m, 0).getDate()
  return { from: `${month}-01`, to: `${month}-${pad(last)}` }
}

export function monthLabel(month) {
  const [y, m] = parts(month)
  return monthFormat.format(new Date(y, m - 1, 1))
}

export function dayLabel(iso) {
  const [y, m, d] = parts(iso)
  return dayFormat.format(new Date(y, m - 1, d))
}

const shortMonthFormat = new Intl.DateTimeFormat('tr-TR', { month: 'short' })

export function shortMonth(month) {
  const [y, m] = parts(month)
  return shortMonthFormat.format(new Date(y, m - 1, 1))
}

export const isMonth = (text) => /^\d{4}-(0[1-9]|1[0-2])$/.test(text || '')
