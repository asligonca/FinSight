import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { Alert, Field, Icon, SelectField, Segmented } from '../components.jsx'
import { todayIso } from '../dates.js'
import { SESSION_EXPIRED, errorText, translateMessage } from '../errors.js'
import { parseAmount, toAmountInput } from '../money.js'

const TYPES = [['EXPENSE', 'Gider'], ['INCOME', 'Gelir']]
const FIELDS = ['type', 'amount', 'occurredOn', 'categoryId', 'description']

const initial = (tx, defaultDate) => tx
  ? { type: tx.type, amount: toAmountInput(tx.amount), occurredOn: tx.occurredOn, categoryId: String(tx.categoryId), description: tx.description || '' }
  : { type: 'EXPENSE', amount: '', occurredOn: defaultDate || todayIso(), categoryId: '', description: '' }

export default function TransactionForm({ transaction, categories, defaultDate, onClose, onSaved }) {
  const { token, logout } = useAuth()
  const editing = Boolean(transaction)
  const [form, setForm] = useState(() => initial(transaction, defaultDate))
  const [errors, setErrors] = useState({})
  const [error, setError] = useState(null)
  const [busy, setBusy] = useState(false)
  const [confirming, setConfirming] = useState(false)
  const panel = useRef(null)
  const deleteBtn = useRef(null)
  const confirmBtn = useRef(null)
  const wasConfirming = useRef(false)

  useEffect(() => {
    const previous = document.body.style.overflow
    document.body.style.overflow = 'hidden'
    panel.current?.querySelector('input[type=radio]:checked')?.focus()
    return () => { document.body.style.overflow = previous }
  }, [])

  useEffect(() => {
    if (confirming) confirmBtn.current?.focus()
    else if (wasConfirming.current) deleteBtn.current?.focus()
    wasConfirming.current = confirming
  }, [confirming])

  const options = categories.filter((c) => c.type === form.type && (!c.archived || (editing && c.id === transaction.categoryId)))
  const selected = options.find((c) => String(c.id) === form.categoryId)
  const noCategories = !categories.some((c) => c.type === form.type && !c.archived)

  const set = (k) => (e) => {
    setForm({ ...form, [k]: e.target.value })
    if (errors[k]) setErrors({ ...errors, [k]: undefined })
  }

  const setType = (type) => {
    const keep = form.categoryId && categories.find((c) => String(c.id) === form.categoryId)?.type === type
    setForm({ ...form, type, categoryId: keep ? form.categoryId : '' })
    setErrors({ ...errors, type: undefined, categoryId: undefined })
  }

  function onKeyDown(e) {
    if (e.key === 'Escape') {
      e.stopPropagation()
      if (!busy) onClose()
      return
    }
    if (e.key !== 'Tab') return
    const items = [...panel.current.querySelectorAll('a[href], button:not([disabled]), input:not([disabled]), select:not([disabled])')].filter((el) => el.type !== 'radio' || el.checked)
    if (!items.length) return
    const first = items[0]
    const last = items[items.length - 1]
    if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus() }
    else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus() }
  }

  function fail(err) {
    if (err?.status === 401) { logout(SESSION_EXPIRED); return }
    const fields = {}
    const rest = []
    for (const [k, v] of Object.entries(err?.fieldErrors || {})) {
      const text = translateMessage([].concat(v)[0])
      if (FIELDS.includes(k)) fields[k] = text
      else rest.push(text)
    }
    if (Object.keys(fields).length) setErrors(fields)
    if (!Object.keys(fields).length || rest.length) setError(rest.length ? { text: rest[0] } : err)
    setBusy(false)
    setConfirming(false)
  }

  async function submit(e) {
    e.preventDefault()
    const amount = parseAmount(form.amount)
    const local = {}
    if (amount === null || !(Number(amount) > 0)) local.amount = 'Geçerli bir tutar gir'
    if (!form.occurredOn) local.occurredOn = 'Tarih zorunlu'
    if (!form.categoryId) local.categoryId = 'Kategori zorunlu'
    if (Object.keys(local).length) { setErrors(local); setError(null); return }

    const description = form.description.trim() || null
    let call
    if (editing) {
      const patch = {}
      if (form.type !== transaction.type) patch.type = form.type
      if (Number(amount) !== Number(transaction.amount)) patch.amount = amount
      if (form.occurredOn !== transaction.occurredOn) patch.occurredOn = form.occurredOn
      if (patch.type || Number(form.categoryId) !== transaction.categoryId) patch.categoryId = Number(form.categoryId)
      if (description !== (transaction.description || null)) patch.description = description
      if (!Object.keys(patch).length) { onClose(); return }
      call = () => api.updateTransaction(token, transaction.id, patch)
    } else {
      const body = { type: form.type, amount, occurredOn: form.occurredOn, categoryId: Number(form.categoryId), description }
      call = () => api.createTransaction(token, body)
    }

    setBusy(true); setError(null); setErrors({})
    try {
      await call()
      onSaved()
    } catch (err) {
      fail(err)
    }
  }

  async function remove() {
    setBusy(true); setError(null)
    try {
      await api.deleteTransaction(token, transaction.id)
      onSaved()
    } catch (err) {
      fail(err)
    }
  }

  return (
    <div className="overlay" onMouseDown={(e) => { if (e.target === e.currentTarget && !busy) onClose() }}>
      <div className="panel" role="dialog" aria-modal="true" aria-labelledby="tx-title" ref={panel} onKeyDown={onKeyDown}>
        <div className="panel-head">
          <h2 id="tx-title">{editing ? 'İşlemi düzenle' : 'İşlem ekle'}</h2>
          <button type="button" className="icon-btn" aria-label="Kapat" onClick={onClose} disabled={busy}><Icon name="close" size={18} /></button>
        </div>
        <form onSubmit={submit} noValidate>
          {error && <Alert>{error.text || errorText(error)}</Alert>}
          <Segmented name="tx-type" label="Tür" value={form.type} onChange={setType} options={TYPES} describedBy={errors.type ? 'tx-type-err' : undefined} invalid={errors.type} />
          {errors.type && <p className="err seg-err" id="tx-type-err">{errors.type}</p>}
          <Field id="amount" label="Tutar" inputMode="decimal" autoComplete="off" placeholder="0,00" value={form.amount} onChange={set('amount')} error={errors.amount} />
          <Field id="occurredOn" label="Tarih" type="date" min="1900-01-01" value={form.occurredOn} onChange={set('occurredOn')} error={errors.occurredOn} />
          <SelectField id="categoryId" label="Kategori" value={selected ? form.categoryId : ''} onChange={set('categoryId')} error={errors.categoryId}>
            <option value="">Kategori seç</option>
            {options.map((c) => <option key={c.id} value={c.id}>{c.name}{c.archived ? ' (arşivde)' : ''}</option>)}
          </SelectField>
          {noCategories && <p className="hint form-hint">Bu türde kategorin yok. <Link to="/categories">Kategori ekle</Link></p>}
          <Field id="description" label="Açıklama" aside="İsteğe bağlı" maxLength={200} autoComplete="off" value={form.description} onChange={set('description')} error={errors.description} />
          {confirming ? (
            <div className="confirm" role="group" aria-labelledby="tx-confirm">
              <p id="tx-confirm">Bu işlem silinsin mi?</p>
              <div className="form-actions">
                <button type="button" className="btn btn-line" onClick={() => setConfirming(false)} disabled={busy}>Vazgeç</button>
                <button type="button" ref={confirmBtn} className="btn btn-danger" onClick={remove} disabled={busy}>{busy ? 'Siliniyor…' : 'Evet, sil'}</button>
              </div>
            </div>
          ) : (
            <div className="form-actions">
              {editing && <button type="button" ref={deleteBtn} className="btn btn-line btn-danger-line push-left" onClick={() => setConfirming(true)} disabled={busy}>Sil</button>}
              <button type="button" className="btn btn-line" onClick={onClose} disabled={busy}>Vazgeç</button>
              <button type="submit" className="btn btn-solid" disabled={busy}>{busy ? 'Kaydediliyor…' : 'Kaydet'}</button>
            </div>
          )}
        </form>
      </div>
    </div>
  )
}
