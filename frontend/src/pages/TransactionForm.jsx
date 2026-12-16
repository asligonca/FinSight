import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { Alert, Dialog, Field, SelectField, Segmented } from '../components.jsx'
import { todayIso } from '../dates.js'
import { SESSION_EXPIRED, errorText, translateMessage } from '../errors.js'
import { parseAmount, toAmountInput } from '../money.js'

const TYPES = [['EXPENSE', 'Gider'], ['INCOME', 'Gelir']]
const FIELDS = ['type', 'amount', 'occurredOn', 'categoryId', 'cardId', 'description']

const initial = (tx, defaultDate) => tx
  ? { type: tx.type, amount: toAmountInput(tx.amount), occurredOn: tx.occurredOn, categoryId: String(tx.categoryId), cardId: tx.cardId ? String(tx.cardId) : '', description: tx.description || '' }
  : { type: 'EXPENSE', amount: '', occurredOn: defaultDate || todayIso(), categoryId: '', cardId: '', description: '' }

export default function TransactionForm({ transaction, categories, cards = [], defaultDate, onClose, onSaved }) {
  const { token, logout } = useAuth()
  const editing = Boolean(transaction)
  const [form, setForm] = useState(() => initial(transaction, defaultDate))
  const [errors, setErrors] = useState({})
  const [error, setError] = useState(null)
  const [busy, setBusy] = useState(false)
  const [confirming, setConfirming] = useState(false)
  const deleteBtn = useRef(null)
  const confirmBtn = useRef(null)
  const wasConfirming = useRef(false)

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
    const salary = !editing && type === 'INCOME' ? categories.find((c) => c.type === 'INCOME' && !c.archived && c.name === 'Maaş') : null
    setForm({ ...form, type, categoryId: keep ? form.categoryId : salary ? String(salary.id) : '' })
    setErrors({ ...errors, type: undefined, categoryId: undefined })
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
    const first = FIELDS.find((k) => k !== 'type' && fields[k])
    requestAnimationFrame(() => document.getElementById(first || 'tx-submit')?.focus())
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
      const card = form.cardId ? Number(form.cardId) : null
      if (card !== (transaction.cardId ?? null)) patch.cardId = card
      if (!Object.keys(patch).length) { onClose(); return }
      call = () => api.updateTransaction(token, transaction.id, patch)
    } else {
      const body = { type: form.type, amount, occurredOn: form.occurredOn, categoryId: Number(form.categoryId), description }
      if (form.cardId) body.cardId = Number(form.cardId)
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
    <Dialog id="tx-title" title={editing ? 'İşlemi düzenle' : 'İşlem ekle'} onClose={onClose} busy={busy} focus="input[type=radio]:checked">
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
        {(cards.length > 0 || form.cardId) && (
          <SelectField id="cardId" label="Kart" value={form.cardId} onChange={set('cardId')} error={errors.cardId}>
            <option value="">Kart yok</option>
            {cards.map((c) => <option key={c.id} value={c.id}>{c.name}{c.lastFour ? ` •••• ${c.lastFour}` : ''}</option>)}
            {form.cardId && !cards.some((c) => String(c.id) === form.cardId) && <option value={form.cardId}>{transaction?.cardName || 'Kart'}</option>}
          </SelectField>
        )}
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
            <button type="submit" id="tx-submit" className="btn btn-solid" disabled={busy}>{busy ? 'Kaydediliyor…' : 'Kaydet'}</button>
          </div>
        )}
      </form>
    </Dialog>
  )
}
