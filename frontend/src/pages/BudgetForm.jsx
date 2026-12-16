import { useState } from 'react'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { Alert, CategoryBadge, Dialog, Field, SelectField } from '../components.jsx'
import { monthLabel } from '../dates.js'
import { SESSION_EXPIRED, errorText, translateMessage } from '../errors.js'
import { formatMoney, parseAmount, toAmountInput } from '../money.js'

const FIELDS = ['categoryId', 'amount']

export default function BudgetForm({ month, budget, preset, categories, forecasts, onClose, onSaved }) {
  const { token, logout } = useAuth()
  const editing = Boolean(budget)
  const [categoryId, setCategoryId] = useState(() => String(budget?.categoryId ?? preset?.categoryId ?? ''))
  const [amount, setAmount] = useState(() => (budget ? toAmountInput(budget.amount) : preset?.amount ? toAmountInput(preset.amount) : ''))
  const [errors, setErrors] = useState({})
  const [error, setError] = useState(null)
  const [busy, setBusy] = useState(false)
  const forecast = forecasts.find((f) => String(f.categoryId) === categoryId)

  function fail(err) {
    if (err?.status === 401) { logout(SESSION_EXPIRED); return }
    const fields = {}
    for (const [k, v] of Object.entries(err?.fieldErrors || {})) {
      if (FIELDS.includes(k)) fields[k] = translateMessage([].concat(v)[0])
    }
    setErrors(fields)
    if (!Object.keys(fields).length) setError(err)
    setBusy(false)
  }

  async function submit(e) {
    e.preventDefault()
    const value = parseAmount(amount)
    const local = {}
    if (!categoryId) local.categoryId = 'Kategori zorunlu'
    if (!amount.trim()) local.amount = 'Tutar zorunlu'
    else if (value === null) local.amount = 'Geçerli bir tutar yaz, örneğin 1.250,50'
    else if (Number(value) <= 0) local.amount = "Tutar 0'dan büyük olmalı"
    setErrors(local)
    setError(null)
    if (Object.keys(local).length) {
      document.getElementById(local.categoryId ? 'budget-category' : 'budget-amount')?.focus()
      return
    }

    setBusy(true)
    try {
      if (editing) await api.updateBudget(token, budget.id, { amount: value })
      else await api.createBudget(token, { month, categoryId: Number(categoryId), amount: value })
      onSaved(editing ? 'Bütçe güncellendi' : 'Bütçe eklendi')
    } catch (err) {
      fail(err)
    }
  }

  return (
    <Dialog id="budget-title" title={editing ? 'Bütçeyi düzenle' : 'Bütçe ekle'} onClose={onClose} busy={busy} focus={categoryId ? '#budget-amount' : '#budget-category'}>
      <form onSubmit={submit} noValidate>
        {error && <Alert>{errorText(error)}</Alert>}
        <p className="imp-help bud-month">{monthLabel(month)}</p>
        {editing ? (
          <div className="cat-preview"><CategoryBadge icon={budget.categoryIcon} color={budget.categoryColor} size={40} /><b>{budget.categoryName}</b></div>
        ) : (
          <SelectField id="budget-category" label="Kategori" value={categoryId} error={errors.categoryId} onChange={(e) => { setCategoryId(e.target.value); setErrors({ ...errors, categoryId: undefined }) }}>
            <option value="">Kategori seç</option>
            {categories.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
          </SelectField>
        )}
        <Field id="budget-amount" label="Aylık limit (₺)" inputMode="decimal" autoComplete="off" placeholder="0,00" value={amount} error={errors.amount}
          hint={forecast ? `Geçmiş harcamalarına göre tahmin: ${formatMoney(forecast.forecast)}` : undefined}
          onChange={(e) => { setAmount(e.target.value); setErrors({ ...errors, amount: undefined }) }} />
        <div className="form-actions">
          <button type="button" className="btn btn-line" onClick={onClose} disabled={busy}>Vazgeç</button>
          <button type="submit" className="btn btn-solid" disabled={busy}>{busy ? 'Kaydediliyor…' : 'Kaydet'}</button>
        </div>
      </form>
    </Dialog>
  )
}
