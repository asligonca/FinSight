export const CARD_TYPES = [['CREDIT', 'Kredi kartı'], ['DEBIT', 'Banka kartı']]

export const CARD_PALETTE = ['#1E2A78', '#C8102E', '#00796B', '#5E35B1', '#F57C00', '#37474F', '#0277BD', '#AD1457']

export const cardTypeLabel = (type) => (type === 'CREDIT' ? 'Kredi kartı' : 'Banka kartı')

const updatedFormat = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'long', year: 'numeric' })

export const updatedLabel = (iso) => (iso ? updatedFormat.format(new Date(iso)) : '—')

export function inkFor(hex) {
  const m = /^#([0-9a-f]{2})([0-9a-f]{2})([0-9a-f]{2})$/i.exec(hex || '')
  if (!m) return '#fff'
  const [r, g, b] = m.slice(1).map((h) => parseInt(h, 16) / 255).map((c) => (c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4))
  return 0.2126 * r + 0.7152 * g + 0.0722 * b > 0.4 ? '#0b0c10' : '#fff'
}

export function BankCard({ name, bankName, type, lastFour, color }) {
  return (
    <div className="bank-card" style={{ background: color, color: inkFor(color) }}>
      <div className="bank-card-top">
        <span className="bank-card-bank">{bankName || 'Banka adı'}</span>
        <span className="bank-card-type">{cardTypeLabel(type)}</span>
      </div>
      <span className="bank-card-chip" aria-hidden="true" />
      <div className="bank-card-bottom">
        <b className="bank-card-name">{name || 'Kart adı'}</b>
        {lastFour && <span className="bank-card-num"><span className="sr-only">Son 4 hane </span>•••• {lastFour}</span>}
      </div>
    </div>
  )
}

export function CardTag({ name, color }) {
  if (!name) return null
  return <span className="card-tag"><i style={{ background: color }} aria-hidden="true" />{name}</span>
}
