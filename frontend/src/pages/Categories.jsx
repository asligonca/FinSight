import { useCallback, useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { Alert, CategoryBadge, Icon, Layout } from '../components.jsx'
import { SESSION_EXPIRED, errorText } from '../errors.js'
import CategoryForm from './CategoryForm.jsx'

const SECTIONS = [['EXPENSE', 'Gider kategorileri', 'expense'], ['INCOME', 'Gelir kategorileri', 'income']]

function Skeleton() {
  return (
    <div className="cat-grid" aria-hidden="true">
      {[0, 1].map((i) => (
        <div key={i} className="card cat-section">
          <i className="sk sk-line" />
          {[0, 1, 2, 3].map((j) => <i key={j} className="sk sk-row" />)}
        </div>
      ))}
    </div>
  )
}

function Row({ category, busy, confirm, onEdit, onToggle, onAskDelete, onDelete, onArchiveInstead, onCancel }) {
  const askId = `cat-ask-${category.id}`
  return (
    <li className={category.archived ? 'cat-item is-archived' : 'cat-item'}>
      <div className="cat-row">
        <CategoryBadge icon={category.icon} color={category.color} />
        <span className="cat-name">{category.name}</span>
        <div className="cat-actions">
          <button type="button" className="btn btn-line btn-sm" aria-label={`${category.name} kategorisini düzenle`} onClick={(e) => onEdit(category, e.currentTarget)} disabled={busy}><Icon name="pencil" size={15} />Düzenle</button>
          <button type="button" className="btn btn-line btn-sm" onClick={() => onToggle(category)} disabled={busy} aria-label={`${category.name} kategorisini ${category.archived ? 'arşivden çıkar' : 'arşivle'}`}>{category.archived ? 'Arşivden çıkar' : 'Arşivle'}</button>
          <button type="button" id={`cat-del-${category.id}`} className="btn btn-line btn-sm btn-danger-line" onClick={() => onAskDelete(category)} disabled={busy} aria-label={`${category.name} kategorisini sil`}>Sil</button>
        </div>
      </div>
      {confirm && (
        <div className="confirm" role="group" aria-labelledby={askId}>
          {confirm.mode === 'delete' ? (
            <>
              <p id={askId}>{category.name} silinsin mi?</p>
              <div className="form-actions">
                <button type="button" className="btn btn-line btn-sm" onClick={onCancel} disabled={busy}>Vazgeç</button>
                <button type="button" data-primary className="btn btn-danger btn-sm" onClick={() => onDelete(category)} disabled={busy}>{busy ? 'Siliniyor…' : 'Evet, sil'}</button>
              </div>
            </>
          ) : (
            <>
              <p id={askId}>Bu kategoride işlem var. Arşivlemek ister misin?</p>
              <div className="form-actions">
                <button type="button" className="btn btn-line btn-sm" onClick={onCancel} disabled={busy}>Vazgeç</button>
                <button type="button" data-primary className="btn btn-solid btn-sm" onClick={() => onArchiveInstead(category)} disabled={busy}>{busy ? 'Arşivleniyor…' : 'Arşivle'}</button>
              </div>
            </>
          )}
        </div>
      )}
    </li>
  )
}

export default function Categories() {
  const { token, logout } = useAuth()
  const [categories, setCategories] = useState(null)
  const [error, setError] = useState(null)
  const [reload, setReload] = useState(0)
  const [dialog, setDialog] = useState(null)
  const [open, setOpen] = useState({ EXPENSE: false, INCOME: false })
  const [confirm, setConfirm] = useState(null)
  const [busyId, setBusyId] = useState(null)
  const [status, setStatus] = useState(null)
  const [actionError, setActionError] = useState(null)
  const addBtn = useRef(null)
  const root = useRef(null)

  const guard = useCallback((err) => {
    if (err?.status === 401) { logout(SESSION_EXPIRED); return true }
    return false
  }, [logout])

  const load = useCallback(async () => {
    try {
      setCategories(await api.categories(token, { includeArchived: true }))
      setError(null)
    } catch (err) {
      if (!guard(err)) setError(err)
    }
  }, [token, guard])

  useEffect(() => { load() }, [load, reload])

  useEffect(() => {
    if (confirm) root.current?.querySelector('[data-primary]')?.focus()
  }, [confirm])

  const refocus = (type) => requestAnimationFrame(() => document.getElementById(`sec-${type.toLowerCase()}`)?.focus())

  function closeDialog() {
    const trigger = dialog?.trigger
    setDialog(null)
    requestAnimationFrame(() => (trigger?.isConnected ? trigger : addBtn.current)?.focus())
  }

  function saved(message) {
    setStatus(message)
    setActionError(null)
    load()
    closeDialog()
  }

  function cancelConfirm() {
    const id = confirm?.id
    setConfirm(null)
    requestAnimationFrame(() => document.getElementById(`cat-del-${id}`)?.focus())
  }

  async function run(category, call, message, failMode) {
    setBusyId(category.id)
    setStatus(null)
    setActionError(null)
    try {
      await call()
      setConfirm(null)
      setStatus(message)
      await load()
      refocus(category.type)
    } catch (err) {
      if (guard(err)) return
      if (failMode === 'delete' && err?.code === 'CATEGORY_IN_USE') {
        setConfirm({ id: category.id, mode: 'inuse' })
      } else {
        setConfirm(null)
        setActionError(errorText(err))
      }
    } finally {
      setBusyId(null)
    }
  }

  const toggle = (category) => category.archived
    ? run(category, () => api.unarchiveCategory(token, category.id), 'Kategori arşivden çıkarıldı')
    : run(category, () => api.archiveCategory(token, category.id), 'Kategori arşivlendi')
  const archiveInstead = (category) => run(category, () => api.archiveCategory(token, category.id), 'Kategori arşivlendi')
  const remove = (category) => run(category, () => api.deleteCategory(token, category.id), 'Kategori silindi', 'delete')

  const rowProps = (category) => ({
    category,
    busy: busyId === category.id,
    confirm: confirm?.id === category.id ? confirm : null,
    onEdit: (c, trigger) => setDialog({ category: c, trigger }),
    onToggle: toggle,
    onAskDelete: (c) => { setActionError(null); setStatus(null); setConfirm({ id: c.id, mode: 'delete' }) },
    onDelete: remove,
    onArchiveInstead: archiveInstead,
    onCancel: cancelConfirm,
  })

  let body
  if (error && categories === null) {
    body = (
      <div className="card tx-state">
        <Alert>{errorText(error)}</Alert>
        <button type="button" className="btn btn-solid" onClick={() => setReload((n) => n + 1)}><Icon name="refresh" size={16} />Tekrar dene</button>
      </div>
    )
  } else if (categories === null) {
    body = <Skeleton />
  } else {
    body = (
      <div className="cat-grid" ref={root}>
        {SECTIONS.map(([type, title, key]) => {
          const active = categories.filter((c) => c.type === type && !c.archived)
          const archived = categories.filter((c) => c.type === type && c.archived)
          return (
            <section key={type} className="card cat-section" aria-labelledby={`sec-${key}`}>
              <h2 id={`sec-${key}`} tabIndex={-1}>{title}</h2>
              {active.length ? (
                <ul className="cat-list">{active.map((c) => <Row key={c.id} {...rowProps(c)} />)}</ul>
              ) : (
                <p className="muted cat-empty">Bu türde aktif kategorin yok.</p>
              )}
              {archived.length > 0 && (
                <div className="cat-archive">
                  <button type="button" className="disclosure" aria-expanded={open[type]} aria-controls={`archive-${key}`} onClick={() => setOpen({ ...open, [type]: !open[type] })}>
                    <Icon name="chevron" size={16} className={open[type] ? 'disc-open' : 'disc-closed'} />Arşivdekiler ({archived.length})
                  </button>
                  {open[type] && <ul className="cat-list" id={`archive-${key}`}>{archived.map((c) => <Row key={c.id} {...rowProps(c)} />)}</ul>}
                </div>
              )}
            </section>
          )
        })}
      </div>
    )
  }

  return (
    <Layout>
      <section className="wrap tx-page">
        <div className="tx-head">
          <h1>Kategoriler</h1>
          <div className="tx-actions">
            <Link to="/transactions" className="btn btn-line btn-sm">İşlemler</Link>
            <button type="button" ref={addBtn} className="btn btn-solid btn-sm" onClick={(e) => setDialog({ category: null, trigger: e.currentTarget })}><Icon name="plus" size={15} />Kategori ekle</button>
          </div>
        </div>
        <div className="cat-status" aria-live="polite">{status && <Alert kind="ok">{status}</Alert>}</div>
        {actionError && <Alert>{actionError}</Alert>}
        <div aria-busy={categories === null && !error}>{body}</div>
      </section>
      {dialog && <CategoryForm category={dialog.category} onClose={closeDialog} onSaved={saved} />}
    </Layout>
  )
}
