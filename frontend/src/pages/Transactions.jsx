import { useCallback, useEffect, useRef, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { Alert, CategoryBadge, Field, Icon, Layout, SelectField, Segmented, Stat } from '../components.jsx'
import { currentMonth, dayLabel, monthLabel, monthRange, shiftMonth } from '../dates.js'
import { CardTag } from '../cards.jsx'
import { SESSION_EXPIRED, errorText } from '../errors.js'
import { formatSignedMoney } from '../money.js'
import ImportDialog from './ImportDialog.jsx'
import TransactionForm from './TransactionForm.jsx'

const PAGE_SIZE = 50
const TYPE_FILTERS = [['', 'Tümü'], ['INCOME', 'Gelir'], ['EXPENSE', 'Gider']]

function Skeleton() {
  return (
    <div className="tx-skeleton" aria-hidden="true">
      {[0, 1, 2, 3, 4].map((i) => <i key={i} className="sk sk-row" />)}
    </div>
  )
}

function Row({ tx, onOpen }) {
  const name = tx.description || tx.categoryName
  return (
    <li>
      <button type="button" className="tx-row" onClick={(e) => onOpen(tx, e.currentTarget)}>
        <CategoryBadge icon={tx.categoryIcon} color={tx.categoryColor} />
        <span className="tx-main">
          <b>{name}</b>
          <small>{tx.categoryName}{tx.source === 'IMPORT' && <span className="src-tag" aria-label="CSV'den aktarıldı">CSV</span>}<CardTag name={tx.cardName} color={tx.cardColor} /></small>
        </span>
        <strong className={tx.type === 'INCOME' ? 'pos' : 'tx-out'}>{formatSignedMoney(tx.amount, tx.type)}</strong>
      </button>
    </li>
  )
}

export default function Transactions() {
  const { token, logout } = useAuth()
  const [params, setParams] = useSearchParams()
  const rawMonth = params.get('month')
  const month = /^\d{4}-(0[1-9]|1[0-2])$/.test(rawMonth || '') ? rawMonth : currentMonth()

  const [type, setType] = useState('')
  const [categoryId, setCategoryId] = useState('')
  const [cardId, setCardId] = useState(() => (/^\d+$/.test(params.get('cardId') || '') ? params.get('cardId') : ''))
  const [cards, setCards] = useState([])
  const [search, setSearch] = useState('')
  const [q, setQ] = useState('')
  const [categories, setCategories] = useState([])
  const [summary, setSummary] = useState(null)
  const [items, setItems] = useState(null)
  const [meta, setMeta] = useState({ page: 1, totalCount: 0 })
  const [error, setError] = useState(null)
  const [moreError, setMoreError] = useState(null)
  const [loadingMore, setLoadingMore] = useState(false)
  const [reload, setReload] = useState(0)
  const [dialog, setDialog] = useState(null)
  const [importing, setImporting] = useState(null)
  const [status, setStatus] = useState(null)
  const addBtn = useRef(null)
  const importBtn = useRef(null)
  const lastKey = useRef('')

  useEffect(() => {
    if (params.get('new') !== '1') return
    setDialog({ transaction: null, trigger: null })
    const next = new URLSearchParams(params)
    next.delete('new')
    setParams(next, { replace: true })
  }, [])

  const guard = useCallback((err) => {
    if (err?.status === 401) logout(SESSION_EXPIRED)
  }, [logout])

  const loadCategories = useCallback(async () => {
    try {
      setCategories(await api.categories(token, { includeArchived: true }))
    } catch (err) {
      guard(err)
    }
  }, [token, guard])

  useEffect(() => { loadCategories() }, [loadCategories])

  useEffect(() => {
    let live = true
    api.cards(token).then((list) => live && setCards(list)).catch((err) => { if (live) guard(err) })
    return () => { live = false }
  }, [token, guard])

  useEffect(() => {
    if (!params.get('cardId')) return
    const next = new URLSearchParams(params)
    next.delete('cardId')
    setParams(next, { replace: true })
  }, [])

  useEffect(() => {
    const t = setTimeout(() => setQ(search.trim()), 300)
    return () => clearTimeout(t)
  }, [search])

  useEffect(() => {
    let live = true
    api.monthlySummary(token, month).then((s) => live && setSummary(s)).catch((err) => { if (live) { setSummary(null); guard(err) } })
    return () => { live = false }
  }, [token, month, reload, guard])

  useEffect(() => {
    let live = true
    const key = [month, type, categoryId, cardId, q].join('|')
    if (lastKey.current !== key) {
      lastKey.current = key
      setItems(null)
    }
    setError(null)
    setMoreError(null)
    const { from, to } = monthRange(month)
    api.transactions(token, { from, to, type, categoryId, cardId, q, page: 1, pageSize: PAGE_SIZE })
      .then((res) => { if (live) { setItems(res.items); setMeta({ page: res.page, totalCount: res.totalCount }) } })
      .catch((err) => { if (live) { setError(err); guard(err) } })
    return () => { live = false }
  }, [token, month, type, categoryId, cardId, q, reload, guard])

  async function loadMore() {
    const { from, to } = monthRange(month)
    setLoadingMore(true)
    setMoreError(null)
    try {
      const res = await api.transactions(token, { from, to, type, categoryId, cardId, q, page: meta.page + 1, pageSize: PAGE_SIZE })
      setItems((prev) => [...prev, ...res.items])
      setMeta({ page: res.page, totalCount: res.totalCount })
    } catch (err) {
      setMoreError(err)
      guard(err)
    } finally {
      setLoadingMore(false)
    }
  }

  const go = (delta) => setParams({ month: shiftMonth(month, delta) }, { replace: true })

  const chooseType = (next) => {
    setType(next)
    const cat = categories.find((c) => String(c.id) === categoryId)
    if (cat && next && cat.type !== next) setCategoryId('')
  }

  const open = (transaction, trigger) => setDialog({ transaction, trigger })

  function close() {
    const trigger = dialog?.trigger
    setDialog(null)
    requestAnimationFrame(() => (trigger?.isConnected ? trigger : addBtn.current)?.focus())
  }

  function closeImport() {
    setImporting(null)
    requestAnimationFrame(() => importBtn.current?.focus())
  }

  function imported(result) {
    const skipped = result.skippedAlreadyImported
    setStatus(`${result.imported} işlem içe aktarıldı${skipped > 0 ? `, ${skipped} satır daha önce aktarıldığı için atlandı` : ''}`)
    setReload((n) => n + 1)
    closeImport()
  }

  function saved() {
    setStatus(null)
    setReload((n) => n + 1)
    loadCategories()
    close()
  }

  const filterCategories = categories.filter((c) => !type || c.type === type)
  const filtered = Boolean(type || categoryId || cardId || q)
  const showCards = cards.length > 0 || Boolean(cardId)
  const groups = []
  for (const tx of items || []) {
    const last = groups[groups.length - 1]
    if (last && last.day === tx.occurredOn) last.rows.push(tx)
    else groups.push({ day: tx.occurredOn, rows: [tx] })
  }
  const defaultDate = month === currentMonth() ? undefined : `${month}-01`

  let body
  if (error && items === null) {
    body = (
      <div className="card tx-state">
        <Alert>{errorText(error)}</Alert>
        <button type="button" className="btn btn-solid" onClick={() => setReload((n) => n + 1)}><Icon name="refresh" size={16} />Tekrar dene</button>
      </div>
    )
  } else if (items === null) {
    body = <Skeleton />
  } else if (items.length === 0) {
    body = (
      <div className="card empty">
        <h3>{filtered ? 'Filtrelere uyan işlem yok' : 'Bu ay henüz işlem yok'}</h3>
        {!filtered && <button type="button" className="btn btn-solid" onClick={(e) => open(null, e.currentTarget)}><Icon name="plus" size={16} />İşlem ekle</button>}
      </div>
    )
  } else {
    body = (
      <>
        {groups.map((g) => (
          <section key={g.day} className="card tx-day" aria-labelledby={`day-${g.day}`}>
            <h2 id={`day-${g.day}`}>{dayLabel(g.day)}</h2>
            <ul>{g.rows.map((tx) => <Row key={tx.id} tx={tx} onOpen={open} />)}</ul>
          </section>
        ))}
        {moreError && <Alert>{errorText(moreError)}</Alert>}
        {meta.page * PAGE_SIZE < meta.totalCount && (
          <div className="tx-more">
            <button type="button" className="btn btn-line" onClick={loadMore} disabled={loadingMore}>{loadingMore ? 'Yükleniyor…' : 'Daha fazla göster'}</button>
          </div>
        )}
      </>
    )
  }

  return (
    <Layout>
      <section className="wrap tx-page">
        <div className="tx-head">
          <h1>İşlemler</h1>
          <div className="month-nav">
            <button type="button" className="icon-btn month-btn" aria-label="Önceki ay" onClick={() => go(-1)}><Icon name="chevron" size={18} className="rot-l" /></button>
            <span className="month-label" aria-live="polite">{monthLabel(month)}</span>
            <button type="button" className="icon-btn month-btn" aria-label="Sonraki ay" onClick={() => go(1)}><Icon name="chevron" size={18} className="rot-r" /></button>
          </div>
          <div className="tx-actions">
            <Link to="/categories" className="btn btn-line btn-sm"><Icon name="tag" size={15} />Kategoriler</Link>
            <button type="button" ref={importBtn} className="btn btn-line btn-sm" onClick={() => { setStatus(null); setImporting(true) }}><Icon name="upload" size={15} />İçe aktar</button>
            <button type="button" ref={addBtn} className="btn btn-solid btn-sm" onClick={(e) => open(null, e.currentTarget)}><Icon name="plus" size={15} />İşlem ekle</button>
          </div>
        </div>

        <div className="cat-status" aria-live="polite">{status && <Alert kind="ok">{status}</Alert>}</div>

        <div className="stats" aria-busy={summary === null}>
          <Stat label="Gelir" value={summary ? summary.income : null} tone="pos" />
          <Stat label="Gider" value={summary ? summary.expense : null} />
          <Stat label="Kalan" value={summary ? summary.balance : null} />
        </div>

        <div className={showCards ? 'filters has-cards' : 'filters'}>
          <Segmented name="type-filter" label="Tür" value={type} onChange={chooseType} options={TYPE_FILTERS} />
          <SelectField id="category-filter" label="Kategori" value={categoryId} onChange={(e) => setCategoryId(e.target.value)}>
            <option value="">Tüm kategoriler</option>
            {filterCategories.map((c) => <option key={c.id} value={c.id}>{c.name}{c.archived ? ' (arşivde)' : ''}</option>)}
          </SelectField>
          {showCards && (
            <SelectField id="card-filter" label="Kart" value={cardId} onChange={(e) => setCardId(e.target.value)}>
              <option value="">Tüm kartlar</option>
              {cards.map((c) => <option key={c.id} value={c.id}>{c.name}{c.lastFour ? ` •••• ${c.lastFour}` : ''}</option>)}
            </SelectField>
          )}
          <Field id="search" label="Açıklamada ara" type="search" maxLength={100} autoComplete="off" value={search} onChange={(e) => setSearch(e.target.value)} />
        </div>

        <div className="tx-list" aria-busy={items === null && !error}>{body}</div>
      </section>

      {importing && <ImportDialog categories={categories} cards={cards} onClose={closeImport} onChanged={() => setReload((n) => n + 1)} onImported={imported} />}
      {dialog && <TransactionForm transaction={dialog.transaction} categories={categories} cards={cards} defaultDate={defaultDate} onClose={close} onSaved={saved} />}
    </Layout>
  )
}
