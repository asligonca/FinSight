import { useCallback, useEffect, useRef, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { Alert, CategoryBadge, Icon, Layout, MonthNav, Stat } from '../components.jsx'
import { currentMonth, isMonth, monthLabel, shiftMonth } from '../dates.js'
import { SESSION_EXPIRED, errorText } from '../errors.js'
import { formatMoney, formatPercent } from '../money.js'
import BudgetForm from './BudgetForm.jsx'

const STATUS = {
  OK: ['ok', 'check', 'Limit içinde'],
  WARNING: ['warn', 'info', 'Limite yaklaştın'],
  EXCEEDED: ['over', 'info', 'Limit aşıldı'],
}

function Row({ budget, busy, confirming, onEdit, onAsk, onCancel, onDelete }) {
  const [tone, icon, label] = STATUS[budget.status]
  return (
    <li className="bud-item">
      <div className="bud-row">
        <CategoryBadge icon={budget.categoryIcon} color={budget.categoryColor} />
        <div className="bud-main">
          <div className="bud-line">
            <b>{budget.categoryName}{budget.categoryArchived && <span className="src-tag">Arşivde</span>}</b>
            <span><strong>{formatMoney(budget.spent)}</strong> / {formatMoney(budget.amount)}</span>
          </div>
          <div className={`bud-meter is-${tone}`} role="progressbar" aria-label={`${budget.categoryName} bütçesi`} aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.min(100, budget.usedPercent)} aria-valuetext={`${formatPercent(budget.usedPercent)} kullanıldı, ${label}`}>
            <i style={{ width: `${Math.min(100, budget.usedPercent)}%` }} />
          </div>
          <div className="bud-line bud-note">
            <span className={`bud-status is-${tone}`}><Icon name={icon} size={14} />{label} · {formatPercent(budget.usedPercent)}</span>
            <span>{budget.remaining < 0 ? `${formatMoney(-budget.remaining)} aşım` : `${formatMoney(budget.remaining)} kaldı`}</span>
          </div>
        </div>
        <div className="cat-actions">
          <button type="button" className="icon-btn" aria-label={`${budget.categoryName} bütçesini düzenle`} disabled={busy} onClick={(e) => onEdit(budget, e.currentTarget)}><Icon name="pencil" size={16} /></button>
          <button type="button" className="icon-btn" aria-label={`${budget.categoryName} bütçesini sil`} disabled={busy} onClick={() => onAsk(budget.id)}><Icon name="close" size={16} /></button>
        </div>
      </div>
      {confirming && (
        <div className="confirm" role="group" aria-label="Silme onayı">
          <p>{budget.categoryName} bütçesi silinsin mi? İşlemlerin silinmez.</p>
          <div className="form-actions">
            <button type="button" className="btn btn-line btn-sm" onClick={onCancel} disabled={busy}>Vazgeç</button>
            <button type="button" autoFocus className="btn btn-danger btn-sm" onClick={() => onDelete(budget)} disabled={busy}>{busy ? 'Siliniyor…' : 'Evet, sil'}</button>
          </div>
        </div>
      )}
    </li>
  )
}

export default function Budgets() {
  const { token, logout } = useAuth()
  const [params, setParams] = useSearchParams()
  const month = isMonth(params.get('month')) ? params.get('month') : currentMonth()
  const past = month < currentMonth()

  const [data, setData] = useState(null)
  const [error, setError] = useState(null)
  const [reload, setReload] = useState(0)
  const [dialog, setDialog] = useState(null)
  const [confirmId, setConfirmId] = useState(null)
  const [busy, setBusy] = useState(false)
  const [status, setStatus] = useState(null)
  const [actionError, setActionError] = useState(null)
  const addBtn = useRef(null)

  const guard = useCallback((err) => {
    if (err?.status !== 401) return false
    logout(SESSION_EXPIRED)
    return true
  }, [logout])

  useEffect(() => {
    let live = true
    setError(null)
    Promise.all([api.budgets(token, month), api.budgetForecast(token, month), api.categories(token, { type: 'EXPENSE' })])
      .then(([budgets, forecast, categories]) => { if (live) setData({ month, budgets, forecast, categories }) })
      .catch((err) => { if (live && !guard(err)) { setData(null); setError(err) } })
    return () => { live = false }
  }, [token, month, reload, guard])

  const ready = data?.month === month ? data : null
  const budgets = ready?.budgets
  const taken = new Set(budgets?.items.map((i) => i.categoryId))
  const free = ready?.categories.filter((c) => !taken.has(c.id)) || []
  const suggestions = ready?.forecast.categories.filter((f) => !taken.has(f.categoryId)) || []

  function go(delta) {
    setStatus(null)
    setActionError(null)
    setConfirmId(null)
    setParams({ month: shiftMonth(month, delta) }, { replace: true })
  }

  const open = (next, trigger) => { setStatus(null); setActionError(null); setDialog({ ...next, trigger }) }

  function close() {
    const trigger = dialog?.trigger
    setDialog(null)
    requestAnimationFrame(() => (trigger?.isConnected ? trigger : addBtn.current)?.focus())
  }

  async function run(call) {
    setBusy(true)
    setStatus(null)
    setActionError(null)
    try {
      setStatus(await call())
    } catch (err) {
      if (guard(err)) return
      setActionError(errorText(err))
    } finally {
      setConfirmId(null)
      setBusy(false)
      setReload((n) => n + 1)
    }
  }

  const remove = (budget) => run(async () => {
    await api.deleteBudget(token, budget.id)
    return 'Bütçe silindi'
  })

  const copyPrevious = () => run(async () => {
    const from = shiftMonth(month, -1)
    const { copied } = await api.copyBudgets(token, { from, to: month })
    return copied ? `${copied} bütçe ${monthLabel(from)} ayından kopyalandı` : `${monthLabel(from)} ayında kopyalanacak bütçe yok`
  })

  const applyAll = () => run(async () => {
    for (const s of suggestions) await api.createBudget(token, { month, categoryId: s.categoryId, amount: s.suggestedBudget })
    return `${suggestions.length} bütçe tahmine göre eklendi`
  })

  let body
  if (error) {
    body = (
      <div className="card tx-state">
        <Alert>{errorText(error)}</Alert>
        <button type="button" className="btn btn-solid" onClick={() => setReload((n) => n + 1)}><Icon name="refresh" size={16} />Tekrar dene</button>
      </div>
    )
  } else if (!ready) {
    body = <div className="tx-skeleton" aria-hidden="true">{[0, 1, 2, 3].map((i) => <i key={i} className="sk sk-row" />)}</div>
  } else {
    body = (
      <div className="bud-grid">
        <section className="card" aria-labelledby="bud-h">
          <h2 id="bud-h">Kategori bütçeleri</h2>
          {budgets.items.length ? (
            <ul>
              {budgets.items.map((b) => (
                <Row key={b.id} budget={b} busy={busy} confirming={confirmId === b.id} onEdit={(budget, trigger) => open({ budget }, trigger)} onAsk={setConfirmId} onCancel={() => setConfirmId(null)} onDelete={remove} />
              ))}
            </ul>
          ) : (
            <div className="empty">
              <h3>Bu ay için bütçen yok</h3>
              <p>Bir kategoriye limit koy, harcadıkça ne kadar kaldığını burada gör.</p>
            </div>
          )}
        </section>

        <div className="col">
          <section className="card" aria-labelledby="fc-h">
            <h2 id="fc-h">{monthLabel(month)} gider tahmini</h2>
            {ready.forecast.basedOnMonths.length ? (
              <>
                <p className="bud-forecast">{formatMoney(ready.forecast.total)}</p>
                <p className="muted">İşlem girdiğin son {ready.forecast.basedOnMonths.length} tamamlanmış aya göre. Yakın aylar daha çok etkiler.</p>
                {!past && suggestions.length > 0 && (
                  <>
                    <ul className="bud-suggest">
                      {suggestions.map((s) => (
                        <li key={s.categoryId}>
                          <CategoryBadge icon={s.categoryIcon} color={s.categoryColor} size={30} />
                          <span><b>{s.categoryName}</b><small>Tahmin {formatMoney(s.forecast)}</small></span>
                          <button type="button" className="btn btn-line btn-sm" disabled={busy} aria-label={`${s.categoryName} için ${formatMoney(s.suggestedBudget)} bütçe ekle`} onClick={(e) => open({ preset: { categoryId: s.categoryId, amount: s.suggestedBudget } }, e.currentTarget)}>Bütçe ekle</button>
                        </li>
                      ))}
                    </ul>
                    <button type="button" className="btn btn-solid btn-sm btn-block" disabled={busy} onClick={applyAll}><Icon name="spark" size={15} />{suggestions.length === 1 ? 'Öneriyi uygula' : `${suggestions.length} öneriyi uygula`}</button>
                  </>
                )}
              </>
            ) : (
              <p className="muted">Tahmin için en az bir tamamlanmış ayda işlem girmiş olmalısın.</p>
            )}
          </section>

          {budgets.unbudgeted.length > 0 && (
            <section className="card" aria-labelledby="un-h">
              <h2 id="un-h">Bütçesiz harcamalar</h2>
              <p className="muted">Toplam {formatMoney(budgets.unbudgetedSpent)}</p>
              <ul className="bud-suggest">
                {budgets.unbudgeted.map((u) => (
                  <li key={u.categoryId}>
                    <CategoryBadge icon={u.categoryIcon} color={u.categoryColor} size={30} />
                    <b>{u.categoryName}</b>
                    <span>{formatMoney(u.spent)}</span>
                  </li>
                ))}
              </ul>
            </section>
          )}
        </div>
      </div>
    )
  }

  return (
    <Layout>
      <section className="wrap tx-page">
        <div className="tx-head">
          <h1>Bütçeler</h1>
          <MonthNav month={month} onGo={go} />
          <div className="tx-actions">
            <button type="button" className="btn btn-line btn-sm" onClick={copyPrevious} disabled={busy || !ready}><Icon name="copy" size={15} />Geçen aydan kopyala</button>
            <button type="button" ref={addBtn} className="btn btn-solid btn-sm" onClick={(e) => open({}, e.currentTarget)} disabled={busy || !free.length}><Icon name="plus" size={15} />Bütçe ekle</button>
          </div>
        </div>
        <div className="cat-status" aria-live="polite">{status && <Alert kind="ok">{status}</Alert>}</div>
        {actionError && <Alert>{actionError}</Alert>}
        <div className="stats" aria-busy={!ready && !error}>
          <Stat label="Toplam bütçe" value={budgets ? budgets.totalBudget : null} />
          <Stat label="Bütçeden harcanan" value={budgets ? budgets.totalSpent : null} />
          <Stat label="Kalan" value={budgets ? budgets.remaining : null} />
        </div>
        <div aria-busy={!ready && !error}>{body}</div>
      </section>
      {dialog && <BudgetForm month={month} budget={dialog.budget} preset={dialog.preset} categories={free} forecasts={ready?.forecast.categories || []} onClose={close} onSaved={(message) => { setStatus(message); setReload((n) => n + 1); close() }} />}
    </Layout>
  )
}
