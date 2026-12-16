import { useCallback, useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { Alert, Icon, Layout } from '../components.jsx'
import { BankCard, updatedLabel } from '../cards.jsx'
import { SESSION_EXPIRED, errorText } from '../errors.js'
import { formatMoney, formatPercent, formatSignedMoney } from '../money.js'
import CardForm from './CardForm.jsx'
import ImportDialog from './ImportDialog.jsx'

const HIGH_USAGE = 80

function Skeleton() {
  return (
    <div className="cards-grid" aria-hidden="true">
      {[0, 1, 2].map((i) => <div key={i} className="card card-tile"><i className="sk bank-card-sk" /><i className="sk sk-line" /></div>)}
    </div>
  )
}

function Usage({ card }) {
  const percent = Number(card.usagePercent)
  const high = percent >= HIGH_USAGE
  const labelId = `card-usage-${card.id}`
  return (
    <div className="card-usage">
      <div className="card-usage-head">
        <span id={labelId}>Kullanım</span>
        <b className={high ? 'neg' : undefined}>{formatPercent(percent)}</b>
      </div>
      <div className={high ? 'meter is-high' : 'meter'} role="progressbar" aria-labelledby={labelId} aria-valuemin={0} aria-valuemax={100} aria-valuenow={percent}>
        <span style={{ width: `${Math.min(100, Math.max(0, percent))}%` }} />
      </div>
      <dl className="card-amounts">
        <div><dt>Kullanılabilir</dt><dd className={Number(card.currentAvailableLimit) < 0 ? 'neg' : undefined}>{formatMoney(card.currentAvailableLimit ?? card.availableLimit)}</dd></div>
        <div><dt>Toplam limit</dt><dd>{formatMoney(card.creditLimit)}</dd></div>
        <div><dt>Kullanılan</dt><dd>{formatMoney(card.usedAmount)}</dd></div>
      </dl>
    </div>
  )
}

function Activity({ card }) {
  const count = card.transactionsSinceUpdate || 0
  const start = card.type === 'CREDIT' ? card.availableLimit : card.balance
  const startLabel = card.type === 'CREDIT' ? 'kullanılabilir limit' : 'bakiye'
  return (
    <p className="card-manual">
      <Icon name="info" size={14} />
      <span>
        {updatedLabel(card.amountsUpdatedAt)} tarihinde girilen {startLabel}: {formatMoney(start)}
        {count > 0 ? ` · Sonrasında ${count} işlem yansıtıldı (${formatSignedMoney(card.changeSinceUpdate, Number(card.changeSinceUpdate) >= 0 ? 'INCOME' : 'EXPENSE')})` : ' · Sonrasında yansıtılacak işlem yok'}
      </span>
    </p>
  )
}

function Tile({ card, onEdit, onImport }) {
  return (
    <li className="card card-tile">
      <BankCard {...card} />
      {card.type === 'CREDIT' ? (
        <Usage card={card} />
      ) : (
        <dl className="card-amounts card-balance">
          <div><dt>Güncel bakiye</dt><dd className={Number(card.currentBalance) < 0 ? 'neg' : undefined}>{formatMoney(card.currentBalance ?? card.balance)}</dd></div>
        </dl>
      )}
      <dl className="card-amounts card-month">
        <div><dt>Bu ay harcanan</dt><dd>{formatMoney(card.spentThisMonth ?? 0)}</dd></div>
      </dl>
      <Activity card={card} />
      <div className="cat-actions card-actions">
        <Link to={`/transactions?cardId=${card.id}`} className="btn btn-line btn-sm" aria-label={`${card.name} işlemlerini gör`}><Icon name="list" size={15} />İşlemler</Link>
        <button type="button" className="btn btn-line btn-sm" aria-label={`${card.name} için ekstre yükle`} onClick={(e) => onImport(card, e.currentTarget)}><Icon name="upload" size={15} />Ekstre yükle</button>
        <button type="button" className="btn btn-line btn-sm" aria-label={`${card.name} kartını düzenle`} onClick={(e) => onEdit(card, e.currentTarget)}><Icon name="pencil" size={15} />Düzenle</button>
      </div>
    </li>
  )
}

export default function Cards() {
  const { token, logout } = useAuth()
  const [cards, setCards] = useState(null)
  const [error, setError] = useState(null)
  const [reload, setReload] = useState(0)
  const [dialog, setDialog] = useState(null)
  const [status, setStatus] = useState(null)
  const [importing, setImporting] = useState(null)
  const [categories, setCategories] = useState(null)
  const addBtn = useRef(null)

  const load = useCallback(async () => {
    try {
      setCards(await api.cards(token))
      setError(null)
    } catch (err) {
      if (err?.status === 401) logout(SESSION_EXPIRED)
      else setError(err)
    }
  }, [token, logout])

  useEffect(() => { load() }, [load, reload])

  function closeDialog() {
    const trigger = dialog?.trigger
    setDialog(null)
    requestAnimationFrame(() => (trigger?.isConnected ? trigger : addBtn.current)?.focus())
  }

  function saved(message) {
    setStatus(message)
    load()
    closeDialog()
  }

  const open = (card, trigger) => { setStatus(null); setDialog({ card, trigger }) }

  async function openImport(card, trigger) {
    setStatus(null)
    try {
      if (categories === null) setCategories(await api.categories(token, { includeArchived: true }))
      setImporting({ card, trigger })
    } catch (err) {
      if (err?.status === 401) logout(SESSION_EXPIRED)
      else setError(err)
    }
  }

  function closeImport() {
    const trigger = importing?.trigger
    setImporting(null)
    requestAnimationFrame(() => (trigger?.isConnected ? trigger : addBtn.current)?.focus())
  }

  function imported(result) {
    const skipped = result.skippedAlreadyImported
    closeImport()
    setStatus(`${result.imported} işlem ${importing?.card.name ?? 'kart'} kartına aktarıldı${skipped > 0 ? `, ${skipped} satır daha önce aktarıldığı için atlandı` : ''}`)
    load()
  }

  let body
  if (error && cards === null) {
    body = (
      <div className="card tx-state">
        <Alert>{errorText(error)}</Alert>
        <button type="button" className="btn btn-solid" onClick={() => setReload((n) => n + 1)}><Icon name="refresh" size={16} />Tekrar dene</button>
      </div>
    )
  } else if (cards === null) {
    body = <Skeleton />
  } else if (cards.length === 0) {
    body = (
      <div className="card empty">
        <h3>Henüz kart eklemedin</h3>
        <p className="muted">Kredi ve banka kartlarını ekle, limitlerini ve bakiyelerini tek yerden izle. İşlemlerini kartlara göre ayırabilirsin.</p>
        <button type="button" className="btn btn-solid" onClick={(e) => open(null, e.currentTarget)}><Icon name="plus" size={16} />Kart ekle</button>
      </div>
    )
  } else {
    body = <ul className="cards-grid">{cards.map((c) => <Tile key={c.id} card={c} onEdit={open} onImport={openImport} />)}</ul>
  }

  return (
    <Layout>
      <section className="wrap tx-page">
        <div className="tx-head">
          <h1>Kartlarım</h1>
          <div className="tx-actions">
            <Link to="/transactions" className="btn btn-line btn-sm">İşlemler</Link>
            <button type="button" ref={addBtn} className="btn btn-solid btn-sm" onClick={(e) => open(null, e.currentTarget)}><Icon name="plus" size={15} />Kart ekle</button>
          </div>
        </div>
        <p className="muted cards-intro">FinSight bankana bağlanmaz. Kartın bakiyesini ya da limitini bir kez elle girersin; sonra bu karta bağladığın harcamalar düşülür, gelir ve iadeler eklenir. Kartı işlem eklerken seçebilir ya da kartın ekstresini (PDF veya CSV) doğrudan karta yükleyebilirsin.</p>
        <div className="cat-status" aria-live="polite">{status && <Alert kind="ok">{status}</Alert>}</div>
        <div aria-busy={cards === null && !error}>{body}</div>
      </section>
      {dialog && <CardForm card={dialog.card} onClose={closeDialog} onSaved={saved} />}
      {importing && <ImportDialog categories={categories ?? []} cards={cards ?? []} initialCardId={importing.card.id} onClose={closeImport} onChanged={load} onImported={imported} />}
    </Layout>
  )
}
