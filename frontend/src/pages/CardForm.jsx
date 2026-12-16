import { useState } from 'react'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { Alert, Dialog, Field, Segmented } from '../components.jsx'
import { BankCard, CARD_PALETTE, CARD_TYPES } from '../cards.jsx'
import { SESSION_EXPIRED, errorText, translateMessage } from '../errors.js'
import { parseAmount, toAmountInput } from '../money.js'

const FIELDS = ['type', 'name', 'bankName', 'lastFour', 'color', 'balance', 'creditLimit', 'availableLimit']
const MANUAL_HINT = 'Bugünkü değeri gir. Bundan sonra bu karta bağladığın işlemler kendiliğinden yansır.'

const amountText = (value) => (value === null || value === undefined ? '' : toAmountInput(value))

const initial = (card) => card
  ? {
      type: card.type,
      name: card.name,
      bankName: card.bankName,
      lastFour: card.lastFour || '',
      color: card.color.toUpperCase(),
      balance: amountText(card.currentBalance ?? card.balance),
      creditLimit: amountText(card.creditLimit),
      availableLimit: amountText(card.currentAvailableLimit ?? card.availableLimit),
    }
  : { type: 'CREDIT', name: '', bankName: '', lastFour: '', color: CARD_PALETTE[0], balance: '', creditLimit: '', availableLimit: '' }

const clean = (text) => text.trim().replace(/\s+/g, ' ')

export default function CardForm({ card, onClose, onSaved }) {
  const { token, logout } = useAuth()
  const editing = Boolean(card)
  const [form, setForm] = useState(() => initial(card))
  const [errors, setErrors] = useState({})
  const [error, setError] = useState(null)
  const [busy, setBusy] = useState(false)

  const update = (k, v) => {
    setForm({ ...form, [k]: v })
    if (errors[k]) setErrors({ ...errors, [k]: undefined })
  }
  const set = (k) => (e) => update(k, e.target.value)

  function fail(err) {
    if (err?.status === 401) { logout(SESSION_EXPIRED); return }
    const fields = {}
    const rest = []
    for (const [k, v] of Object.entries(err?.fieldErrors || {})) {
      const text = translateMessage([].concat(v)[0])
      if (FIELDS.includes(k)) fields[k] = text
      else rest.push(text)
    }
    if (err?.code === 'CARD_NAME_TAKEN') fields.name = errorText(err)
    if (Object.keys(fields).length) setErrors(fields)
    if (!Object.keys(fields).length || rest.length) setError(rest.length ? { text: rest[0] } : err)
    setBusy(false)
    const first = FIELDS.find((k) => k !== 'type' && k !== 'color' && fields[k])
    requestAnimationFrame(() => document.getElementById(first ? `card-${first}` : 'card-submit')?.focus())
  }

  function validate() {
    const local = {}
    const values = {}
    if (!clean(form.name)) local.name = 'Kart adı zorunlu'
    if (!clean(form.bankName)) local.bankName = 'Banka adı zorunlu'
    if (form.lastFour.trim() && !/^\d{4}$/.test(form.lastFour.trim())) local.lastFour = 'Son 4 hane tam 4 rakam olmalı'
    const keys = form.type === 'DEBIT' ? ['balance'] : ['creditLimit', 'availableLimit']
    // A live amount can be negative or above the limit. Metadata edits must leave it alone.
    const original = initial(card)
    const amountsUntouched = editing && form.type === card.type && keys.every((k) => form[k] === original[k])
    if (amountsUntouched) return { local, values, amountsUntouched }
    for (const k of keys) {
      const parsed = parseAmount(form[k])
      if (parsed === null) local[k] = form[k].trim() ? 'Geçerli bir tutar gir' : 'Tutar zorunlu'
      else values[k] = parsed
    }
    if (!local.creditLimit && values.creditLimit !== undefined && !(Number(values.creditLimit) > 0)) local.creditLimit = "Toplam limit 0'dan büyük olmalı"
    if (!local.creditLimit && !local.availableLimit && values.availableLimit !== undefined && Number(values.availableLimit) > Number(values.creditLimit)) {
      local.availableLimit = 'Kullanılabilir limit toplam limitten büyük olamaz'
    }
    return { local, values }
  }

  async function submit(e) {
    e.preventDefault()
    const { local, values, amountsUntouched } = validate()
    if (Object.keys(local).length) { setErrors(local); setError(null); return }

    const body = {
      type: form.type,
      name: clean(form.name),
      bankName: clean(form.bankName),
      lastFour: form.lastFour.trim() || null,
      color: form.color,
      balance: form.type === 'DEBIT' ? values.balance : null,
      creditLimit: form.type === 'CREDIT' ? values.creditLimit : null,
      availableLimit: form.type === 'CREDIT' ? values.availableLimit : null,
    }

    let call
    if (editing) {
      const patch = {}
      if (body.type !== card.type) patch.type = body.type
      if (body.name !== card.name) patch.name = body.name
      if (body.bankName !== card.bankName) patch.bankName = body.bankName
      if (body.lastFour !== (card.lastFour || null)) patch.lastFour = body.lastFour
      if (body.color !== card.color.toUpperCase()) patch.color = body.color
      // Amounts are a starting point: when one of them changes, send all of them so the
      // server takes the values shown in the form (current values, not the old start).
      const shown = { ...card, balance: card.currentBalance ?? card.balance, availableLimit: card.currentAvailableLimit ?? card.availableLimit }
      const amountKeys = ['balance', 'creditLimit', 'availableLimit']
      const amountsChanged = patch.type || (!amountsUntouched && amountKeys.some((k) => {
        const before = shown[k] === null || shown[k] === undefined ? null : Number(shown[k])
        const after = body[k] === null ? null : Number(body[k])
        return before !== after
      }))
      if (amountsChanged) for (const k of amountKeys) if (body[k] !== null || patch.type) patch[k] = body[k]
      if (!Object.keys(patch).length) { onClose(); return }
      call = () => api.updateCard(token, card.id, patch)
    } else {
      call = () => api.createCard(token, body)
    }

    setBusy(true); setError(null); setErrors({})
    try {
      await call()
      onSaved(editing ? 'Kart güncellendi' : 'Kart eklendi')
    } catch (err) {
      fail(err)
    }
  }

  return (
    <Dialog id="card-title" title={editing ? 'Kartı düzenle' : 'Kart ekle'} onClose={onClose} busy={busy} focus="#card-name">
      <form onSubmit={submit} noValidate>
        {error && <Alert>{error.text || errorText(error)}</Alert>}
        <div className="card-preview" aria-hidden="true">
          <BankCard name={clean(form.name)} bankName={clean(form.bankName)} type={form.type} lastFour={/^\d{4}$/.test(form.lastFour.trim()) ? form.lastFour.trim() : ''} color={form.color} />
        </div>
        <Segmented name="card-type" label="Kart türü" value={form.type} onChange={(v) => update('type', v)} options={CARD_TYPES} describedBy={errors.type ? 'card-type-err' : undefined} invalid={errors.type} />
        {errors.type && <p className="err seg-err" id="card-type-err">{errors.type}</p>}
        <Field id="card-name" label="Kart adı" maxLength={50} autoComplete="off" placeholder="Örn. Axess" value={form.name} onChange={set('name')} error={errors.name} />
        <Field id="card-bankName" label="Banka adı" maxLength={50} autoComplete="off" placeholder="Örn. Akbank" value={form.bankName} onChange={set('bankName')} error={errors.bankName} />
        <Field
          id="card-lastFour"
          label="Son 4 hane"
          aside="İsteğe bağlı"
          inputMode="numeric"
          maxLength={4}
          autoComplete="off"
          placeholder="1234"
          hint="Kart numarasının tamamını, CVV'yi ya da şifreni asla girme."
          value={form.lastFour}
          onChange={(e) => update('lastFour', e.target.value.replace(/\D/g, '').slice(0, 4))}
          error={errors.lastFour}
        />
        <fieldset className="pick-set" aria-describedby={errors.color ? 'card-color-err' : undefined} aria-invalid={errors.color ? 'true' : undefined}>
          <legend>Renk</legend>
          <div className="swatches">
            {CARD_PALETTE.map((c) => (
              <label key={c} className="swatch">
                <input type="radio" name="card-color" value={c} aria-label={`Renk ${c}`} checked={form.color === c} onChange={() => update('color', c)} />
                <span style={{ background: c }} />
              </label>
            ))}
          </div>
          <label className="custom-color">
            <span>Özel renk</span>
            <input type="color" value={form.color.toLowerCase()} onChange={(e) => update('color', e.target.value.toUpperCase())} />
            <code>{form.color}</code>
          </label>
          {errors.color && <p className="err" id="card-color-err">{errors.color}</p>}
        </fieldset>
        <div className="manual-note" role="note"><b>Başlangıç tutarları.</b> FinSight bankana bağlanmaz. Bugünkü bakiyeni ya da limitini bir kez gir. Bu karta bağladığın yeni harcamalar düşülür, gelir ve iadeler eklenir. Tutmazsa buradan düzeltebilirsin.</div>
        {form.type === 'DEBIT' ? (
          <Field id="card-balance" label="Mevcut bakiye" inputMode="decimal" autoComplete="off" placeholder="0,00" hint={MANUAL_HINT} value={form.balance} onChange={set('balance')} error={errors.balance} />
        ) : (
          <>
            <Field id="card-creditLimit" label="Toplam limit" inputMode="decimal" autoComplete="off" placeholder="0,00" hint={MANUAL_HINT} value={form.creditLimit} onChange={set('creditLimit')} error={errors.creditLimit} />
            <Field id="card-availableLimit" label="Kullanılabilir limit" inputMode="decimal" autoComplete="off" placeholder="0,00" hint={MANUAL_HINT} value={form.availableLimit} onChange={set('availableLimit')} error={errors.availableLimit} />
          </>
        )}
        <div className="form-actions">
          <button type="button" className="btn btn-line" onClick={onClose} disabled={busy}>Vazgeç</button>
          <button type="submit" id="card-submit" className="btn btn-solid" disabled={busy}>{busy ? 'Kaydediliyor…' : 'Kaydet'}</button>
        </div>
      </form>
    </Dialog>
  )
}
