import { useEffect, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { Alert, CategoryBadge, Icon, Layout, MonthNav, Segmented, Stat } from '../components.jsx'
import { currentMonth, isMonth, monthLabel, shiftMonth, shortMonth } from '../dates.js'
import { SESSION_EXPIRED, errorText } from '../errors.js'
import { formatCompact, formatMoney, formatPercent } from '../money.js'

const PERIODS = [['3', '3 ay'], ['6', '6 ay'], ['12', '12 ay']]
const SERIES = [['income', 'Gelir'], ['expense', 'Gider']]

function niceMax(value) {
  if (value <= 0) return 100
  const step = 10 ** Math.floor(Math.log10(value))
  return [1, 2, 4, 5, 8, 10].map((m) => m * step).find((m) => m >= value)
}

const signed = (value) => (value < 0 ? `−${formatMoney(-value)}` : formatMoney(value))

function TrendChart({ months }) {
  const [active, setActive] = useState(null)
  const max = niceMax(Math.max(...months.flatMap((m) => [m.income, m.expense])))
  const shown = months.find((m) => m.month === active)
  return (
    <div className="an-chart">
      <div className="an-legend">{SERIES.map(([key, label]) => <span key={key}><i className={`an-${key}`} />{label}</span>)}</div>
      <div className="an-plot" onMouseLeave={() => setActive(null)}>
        <div className="an-axis" aria-hidden="true">{[1, 0.5, 0].map((t) => <span key={t} style={{ bottom: `${t * 100}%` }}>{formatCompact(max * t)}</span>)}</div>
        <div className="an-cols">
          {months.map((m) => (
            <button key={m.month} type="button" className={active === m.month ? 'an-col is-active' : 'an-col'}
              aria-label={`${monthLabel(m.month)}: gelir ${formatMoney(m.income)}, gider ${formatMoney(m.expense)}`}
              onMouseEnter={() => setActive(m.month)} onFocus={() => setActive(m.month)} onBlur={() => setActive(null)}>
              <span className="an-bars">{SERIES.map(([key]) => <i key={key} className={`an-${key}`} style={{ height: `${(m[key] / max) * 100}%` }} />)}</span>
              <small>{shortMonth(m.month)}</small>
            </button>
          ))}
        </div>
      </div>
      <p className="an-read" aria-hidden="true">
        {shown
          ? <><b>{monthLabel(shown.month)}</b><span>Gelir {formatMoney(shown.income)}</span><span>Gider {formatMoney(shown.expense)}</span><span>Kalan {signed(shown.balance)}</span></>
          : 'Ayrıntı için bir ayın üzerine gel.'}
      </p>
      <details className="an-table">
        <summary>Tablo olarak göster</summary>
        <div className="an-scroll">
          <table>
            <thead><tr><th>Ay</th><th>Gelir</th><th>Gider</th><th>Kalan</th><th>Birikim oranı</th></tr></thead>
            <tbody>{months.map((m) => <tr key={m.month}><td>{monthLabel(m.month)}</td><td>{formatMoney(m.income)}</td><td>{formatMoney(m.expense)}</td><td>{signed(m.balance)}</td><td>{formatPercent(m.savingsRate)}</td></tr>)}</tbody>
          </table>
        </div>
      </details>
    </div>
  )
}

function insightText({ type, month, amount, percent, categoryName }) {
  if (type === 'OVERSPENT') return ['info', 'warn', `${monthLabel(month)} ayında gelirinden ${formatMoney(amount)} fazla harcadın.`]
  if (type === 'CATEGORY_INCREASE') return ['trend', 'warn', `${categoryName} harcaman ${monthLabel(month)} ayında önceki ayların ortalamasından ${formatMoney(amount)} fazla (${formatPercent(percent)} artış).`]
  return ['pie', 'info', `Bu dönemde en çok ${categoryName} kategorisine harcadın: ${formatMoney(amount)}, giderlerinin ${formatPercent(percent)} kadarı.`]
}

const LEVELS = {
  EXCELLENT: ['Çok iyi', 'is-good'],
  GOOD: ['İyi', 'is-good'],
  FAIR: ['Orta', 'is-mid'],
  POOR: ['Dikkat gerekiyor', 'is-low'],
}

const factorText = ({ type, value }) => {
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

const tone = (score) => (score >= 70 ? 'is-good' : score >= 40 ? 'is-mid' : 'is-low')

function HealthCard({ month }) {
  const { token, logout } = useAuth()
  const [health, setHealth] = useState(null)
  const [failed, setFailed] = useState(false)

  useEffect(() => {
    let live = true
    setHealth(null)
    setFailed(false)
    api.analyticsHealth(token, { month })
      .then((res) => live && setHealth(res))
      .catch((err) => {
        if (!live) return
        if (err?.status === 401) logout(SESSION_EXPIRED)
        else setFailed(true)
      })
    return () => { live = false }
  }, [token, month, logout])

  if (failed) return null
  if (!health) return <i className="sk sk-card" aria-hidden="true" />

  const hasScore = health.score !== null
  const [levelText, levelTone] = hasScore ? LEVELS[health.level] : ['', '']
  const C = 2 * Math.PI * 52

  return (
    <section className="card an-health" aria-labelledby="hs-h">
      <h2 id="hs-h">Finansal sağlık puanı</h2>
      {hasScore ? (
        <div className="an-health-body">
          <div className={`an-score ${levelTone}`}>
            <svg width="136" height="136" viewBox="0 0 136 136" aria-hidden="true">
              <circle cx="68" cy="68" r="52" fill="none" stroke="#e6ebf5" strokeWidth="12" />
              <circle cx="68" cy="68" r="52" fill="none" stroke="currentColor" strokeWidth="12" strokeLinecap="round" strokeDasharray={C} strokeDashoffset={C * (1 - health.score / 100)} transform="rotate(-90 68 68)" />
            </svg>
            <p><b>{health.score}</b><small>/100</small></p>
          </div>
          <div className="an-health-main">
            <p className="an-level"><span className={`chip ${levelTone}`}>{levelText}</span><span className="muted">{monthLabel(health.month)} ayı</span></p>
            <ul className="an-factors">
              {health.factors.map((factor) => {
                const [title, text] = factorText(factor)
                return (
                  <li key={factor.type}>
                    <div className="bud-line"><b>{title}</b><span>{factor.score}/100</span></div>
                    <div className="an-bar"><i className={tone(factor.score)} style={{ width: `${factor.score}%` }} /></div>
                    <small className="muted">{text}</small>
                  </li>
                )
              })}
            </ul>
          </div>
        </div>
      ) : (
        <p className="muted an-health-empty">{monthLabel(health.month)} ayı için puan hesaplanamadı. Puan için bu ayda hem gelir hem de gider işlemi eklemelisin.</p>
      )}
    </section>
  )
}

export default function Analytics() {
  const { token, logout } = useAuth()
  const [params, setParams] = useSearchParams()
  const to = isMonth(params.get('month')) ? params.get('month') : currentMonth()
  const period = PERIODS.some(([v]) => v === params.get('period')) ? params.get('period') : '6'
  const [data, setData] = useState(null)
  const [error, setError] = useState(null)
  const [reload, setReload] = useState(0)

  useEffect(() => {
    let live = true
    setError(null)
    api.analyticsOverview(token, { to, months: period })
      .then((res) => live && setData(res))
      .catch((err) => {
        if (!live) return
        if (err?.status === 401) logout(SESSION_EXPIRED)
        else { setData(null); setError(err) }
      })
    return () => { live = false }
  }, [token, to, period, reload, logout])

  const go = (next) => setParams({ month: to, period, ...next }, { replace: true })

  let body
  if (error) {
    body = (
      <div className="card tx-state">
        <Alert>{errorText(error)}</Alert>
        <button type="button" className="btn btn-solid" onClick={() => setReload((n) => n + 1)}><Icon name="refresh" size={16} />Tekrar dene</button>
      </div>
    )
  } else if (!data) {
    body = <i className="sk sk-tall" aria-hidden="true" />
  } else if (!data.activeMonths) {
    body = (
      <div className="card empty">
        <h3>Bu dönemde işlem yok</h3>
        <p>Gelir ve giderlerini ekledikçe analizlerin burada oluşur.</p>
        <Link to="/transactions?new=1" className="btn btn-solid an-empty-btn"><Icon name="plus" size={16} />İşlem ekle</Link>
      </div>
    )
  } else {
    const top = data.expenseCategories[0]?.total || 1
    body = (
      <>
        <div className="stats an-stats">
          <Stat label="Aylık ortalama gelir" value={data.monthlyAverage.income} />
          <Stat label="Aylık ortalama gider" value={data.monthlyAverage.expense} />
          <Stat label="Dönem bakiyesi" value={data.totals.balance} />
          <div className="card stat"><span className="stat-label">Birikim oranı</span><strong>{formatPercent(data.totals.savingsRate)}</strong></div>
        </div>
        <div className="bud-grid">
          <section className="card" aria-labelledby="tr-h"><h2 id="tr-h">Aylara göre gelir ve gider</h2><TrendChart months={data.months} /></section>
          <section className="card" aria-labelledby="in-h">
            <h2 id="in-h">Öne çıkanlar</h2>
            {data.insights.length ? (
              <ul className="an-insights">
                {data.insights.map((insight) => {
                  const [icon, tone, text] = insightText(insight)
                  return <li key={`${insight.type}-${insight.categoryId}`}><span className={`an-ico is-${tone}`}><Icon name={icon} size={16} /></span><span>{text}</span></li>
                })}
              </ul>
            ) : <p className="muted">Bu dönem için öne çıkan bir şey yok.</p>}
          </section>
        </div>
        {data.expenseCategories.length > 0 && (
          <section className="card an-cats" aria-labelledby="ca-h">
            <h2 id="ca-h">Giderler nereye gitti?</h2>
            <ul>
              {data.expenseCategories.map((c) => (
                <li key={c.categoryId}>
                  <CategoryBadge icon={c.icon} color={c.color} size={34} />
                  <div className="bud-main">
                    <div className="bud-line"><b>{c.name}</b><span><strong>{formatMoney(c.total)}</strong> · {formatPercent(c.share)}</span></div>
                    <div className="an-bar"><i style={{ width: `${(c.total / top) * 100}%` }} /></div>
                    <small className="muted">Aylık ortalama {formatMoney(c.monthlyAverage)}</small>
                  </div>
                </li>
              ))}
            </ul>
          </section>
        )}
      </>
    )
  }

  return (
    <Layout>
      <section className="wrap tx-page">
        <div className="tx-head">
          <h1>Analiz</h1>
          <MonthNav month={to} onGo={(delta) => go({ month: shiftMonth(to, delta) })} />
          <div className="tx-actions an-period"><Segmented name="period" label="Dönem" hideLabel value={period} onChange={(v) => go({ period: v })} options={PERIODS} /></div>
        </div>
        {data && !error && <p className="muted an-range">{monthLabel(data.from)} – {monthLabel(data.to)}</p>}
        <HealthCard month={to} />
        <div aria-busy={!data && !error}>{body}</div>
      </section>
    </Layout>
  )
}
