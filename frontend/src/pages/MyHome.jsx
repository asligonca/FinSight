import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { CategoryBadge } from '../components.jsx'
import { currentMonth, monthLabel, monthRange, shiftMonth } from '../dates.js'
import { SESSION_EXPIRED } from '../errors.js'
import { LEVELS, factorText, tone } from '../health.js'
import { formatMoney, formatPercent, formatSignedMoney } from '../money.js'

const shortDay = new Intl.DateTimeFormat('tr-TR', { day: 'numeric', month: 'short' })

const dayText = (iso) => {
  const [y, m, d] = iso.split('-').map(Number)
  return shortDay.format(new Date(y, m - 1, d))
}

export function useMyData(enabled) {
  const { token, logout } = useAuth()
  const [data, setData] = useState(null)

  useEffect(() => {
    if (!enabled) return undefined
    let live = true
    const month = currentMonth()
    const { from, to } = monthRange(month)
    const calls = [
      api.monthlySummary(token, month),
      api.transactions(token, { from, to, page: 1, pageSize: 5 }),
      api.budgets(token, month),
      api.budgetForecast(token, shiftMonth(month, 1)),
      api.analyticsHealth(token, { month }),
    ]
    Promise.allSettled(calls).then((results) => {
      if (!live) return
      if (results.some((r) => r.status === 'rejected' && r.reason?.status === 401)) {
        logout(SESSION_EXPIRED)
        return
      }
      const [summary, txs, budgets, forecast, health] = results.map((r) => (r.status === 'fulfilled' ? r.value : null))
      setData({ month, summary, txs, budgets, forecast, health })
    })
    return () => { live = false }
  }, [enabled, token, logout])

  return data
}

export function MyLedger({ data }) {
  if (!data) {
    return (
      <div className="lp-ledger" role="status" aria-label="Verilerin yükleniyor">
        <p className="lp-ledger-title">Bu ay</p>
        <i className="lp-skel" /><i className="lp-skel" /><i className="lp-skel" />
      </div>
    )
  }
  const { summary, txs, forecast, month } = data
  if (!summary || summary.transactionCount === 0) {
    return (
      <div className="lp-ledger">
        <p className="lp-ledger-title">{monthLabel(month)}</p>
        <div className="lp-ledger-empty">
          <b>Bu ay henüz işlem yok</b>
          <p>İlk gelirini ya da giderini eklediğinde ayın özeti burada görünür.</p>
          <Link to="/transactions?new=1" className="btn btn-xl lp-btn-white">İlk işlemini ekle</Link>
        </div>
      </div>
    )
  }
  const items = txs?.items || []
  const more = summary.transactionCount - items.length
  const hasForecast = forecast && forecast.basedOnMonths.length > 0
  return (
    <div className="lp-ledger">
      <p className="lp-ledger-title">{monthLabel(month)}</p>
      <ul>
        {items.map((t, i) => (
          <li key={t.id} style={{ '--i': i }}>
            <span>{dayText(t.occurredOn)}</span>
            <b>{t.description || t.categoryName}</b>
            <strong className={t.type === 'INCOME' ? 'is-in' : undefined}>{formatSignedMoney(t.amount, t.type)}</strong>
          </li>
        ))}
        {more > 0 && (
          <li className="is-more" style={{ '--i': items.length }}>
            <span />
            <b><Link to="/transactions">{more} işlem daha</Link></b>
            <strong />
          </li>
        )}
      </ul>
      <dl>
        <div><dt>Gelir</dt><dd>{formatMoney(summary.income)}</dd></div>
        <div><dt>Gider</dt><dd>{formatMoney(summary.expense)}</dd></div>
        <div><dt>Kalan</dt><dd>{formatMoney(summary.balance)}</dd></div>
      </dl>
      {hasForecast && <p className="lp-ledger-foot">{monthLabel(shiftMonth(month, 1))} gider tahmini <b>{formatMoney(forecast.total)}</b></p>}
    </div>
  )
}

const RING_COLORS = { 'is-good': '#0f9d58', 'is-mid': '#e8890c', 'is-low': '#c0262d' }

const note = (text) => <p className="lp-mini-note">{text}</p>

function CategoriesBlock({ summary }) {
  const rows = summary ? summary.byCategory.filter((c) => c.type === 'EXPENSE').slice(0, 5) : []
  if (!rows.length) return note('Bu ay henüz gider işlemin yok.')
  let at = 0
  const stops = rows.map((c) => {
    const start = at
    at += Number(c.share)
    return `${c.color} ${start}% ${at}%`
  })
  if (at < 100) stops.push(`#dfe4f0 ${at}% 100%`)
  return (
    <div className="lp-mini lp-mini-donut">
      <div className="lp-donut" style={{ background: `conic-gradient(${stops.join(', ')})` }}>
        <span><b>{formatMoney(summary.expense)}</b><small>Gider</small></span>
      </div>
      <ul className="lp-cats lp-cats-real">
        {rows.map((c) => (
          <li key={c.categoryId}>
            <CategoryBadge icon={c.icon} color={c.color} size={26} />
            <b>{c.name}</b>
            <span className="lp-meter" style={{ '--p': `${Number(c.share)}%` }}><i style={{ background: c.color }} /></span>
            <small>{formatPercent(Number(c.share))}</small>
          </li>
        ))}
      </ul>
    </div>
  )
}

function BudgetsBlock({ budgets }) {
  const items = budgets?.items?.slice(0, 3) || []
  if (!items.length) {
    return (
      <div className="lp-mini">
        {note('Bu ay için bütçen yok.')}
        <Link to="/budgets" className="btn btn-line btn-sm">Bütçe ekle</Link>
      </div>
    )
  }
  return (
    <div className="lp-mini">
      <ul className="lp-budgets lp-budgets-lg">
        {items.map((b) => (
          <li key={b.id} className={b.status === 'OK' ? 'is-ok' : 'is-warn'}>
            <CategoryBadge icon={b.categoryIcon} color={b.categoryColor} size={32} />
            <span className="lp-budget-text"><b>{b.categoryName}</b><small>{formatMoney(b.spent)} / {formatMoney(b.amount)}</small></span>
            <span className="lp-meter" style={{ '--p': `${Math.min(100, Number(b.usedPercent))}%` }}><i /></span>
          </li>
        ))}
      </ul>
    </div>
  )
}

function ForecastBlock({ forecast, month }) {
  if (!forecast || !forecast.basedOnMonths.length) return <div className="lp-mini">{note('Tahmin için önceki aylarda gider işlemi olmalı.')}</div>
  return (
    <div className="lp-mini">
      <div className="lp-forecast-head">
        <small>{monthLabel(shiftMonth(month, 1))} gider tahmini</small>
        <b>{formatMoney(forecast.total)}</b>
        <em>Son {forecast.basedOnMonths.length} aya göre</em>
      </div>
      <ul className="lp-cats lp-cats-real lp-forecast-list">
        {forecast.categories.slice(0, 3).map((c) => (
          <li key={c.categoryId}>
            <CategoryBadge icon={c.categoryIcon} color={c.categoryColor} size={26} />
            <b>{c.categoryName}</b>
            <span />
            <small>{formatMoney(c.forecast)}</small>
          </li>
        ))}
      </ul>
    </div>
  )
}

function HealthBlock({ health }) {
  if (!health || health.score === null) return <div className="lp-mini">{note('Puan için bu ayda hem gelir hem gider işlemi olmalı.')}</div>
  const [level] = LEVELS[health.level]
  return (
    <div className="lp-mini lp-health">
      <div className="lp-ring" style={{ '--p': health.score, '--c': RING_COLORS[tone(health.score)] }}><span><b>{health.score}</b><small>{level}</small></span></div>
      <ul>
        {health.factors.map((f) => {
          const [title] = factorText(f)
          return <li key={f.type} className={tone(f.score)}>{title}: {f.score}/100</li>
        })}
      </ul>
    </div>
  )
}

export function MyInsights({ data }) {
  const loading = !data
  const rows = [
    ['Harcama kategorilerin', 'Bu ay paranın en çok nereye gittiği.', 'Tüm işlemler', '/transactions', !loading && <CategoriesBlock summary={data.summary} />],
    ['Bütçelerin', 'Bu ay için koyduğun limitlerin ne kadarını kullandın.', 'Bütçelere git', '/budgets', !loading && <BudgetsBlock budgets={data.budgets} />],
    ['Gelecek ay tahmini', 'Geçmiş aylarındaki harcamalarına göre hesaplanır.', 'Analizi aç', '/analytics', !loading && <ForecastBlock forecast={data.forecast} month={data.month} />],
    ['Finansal sağlık puanın', 'Bu ayın birikim, istikrar ve denge özeti.', 'Ayrıntıları gör', '/analytics', !loading && <HealthBlock health={data.health} />],
  ]
  return (
    <ul className="lp-features" aria-busy={loading}>
      {rows.map(([title, text, linkText, to, block]) => (
        <li key={title} className="lp-feature">
          <h3>{title}</h3>
          <p>{text} <Link to={to} className="lp-inline-link">{linkText}</Link></p>
          {block || <i className="lp-skel lp-skel-tall" />}
        </li>
      ))}
    </ul>
  )
}
