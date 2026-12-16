import { useState } from 'react'
import { api } from '../api.js'
import { useAuth } from '../auth.jsx'
import { Alert, CATEGORY_ICONS, CategoryBadge, Dialog, Field, ICON_LABELS, Icon, Segmented } from '../components.jsx'
import { SESSION_EXPIRED, errorText, translateMessage } from '../errors.js'

const TYPES = [['EXPENSE', 'Gider'], ['INCOME', 'Gelir']]
const PALETTE = ['#E53935', '#D81B60', '#8E24AA', '#5E35B1', '#3949AB', '#1E88E5', '#00ACC1', '#00897B', '#43A047', '#F9A825', '#FB8C00', '#6D4C41']
const FIELDS = ['name', 'type', 'color', 'icon']

const initial = (category) => category
  ? { name: category.name, type: category.type, color: category.color.toUpperCase(), icon: category.icon }
  : { name: '', type: 'EXPENSE', color: PALETTE[0], icon: 'tag' }

export default function CategoryForm({ category, onClose, onSaved }) {
  const { token, logout } = useAuth()
  const editing = Boolean(category)
  const [form, setForm] = useState(() => initial(category))
  const [errors, setErrors] = useState({})
  const [error, setError] = useState(null)
  const [busy, setBusy] = useState(false)

  const update = (k, v) => {
    setForm({ ...form, [k]: v })
    if (errors[k]) setErrors({ ...errors, [k]: undefined })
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
    if (err?.code === 'CATEGORY_NAME_TAKEN') fields.name = errorText(err)
    if (Object.keys(fields).length) setErrors(fields)
    if (!Object.keys(fields).length || rest.length) setError(rest.length ? { text: rest[0] } : err)
    setBusy(false)
    requestAnimationFrame(() => document.getElementById(fields.name ? 'cat-name' : 'cat-submit')?.focus())
  }

  async function submit(e) {
    e.preventDefault()
    const name = form.name.trim().replace(/\s+/g, ' ')
    if (!name) { setErrors({ name: 'Ad zorunlu' }); setError(null); return }

    let call
    if (editing) {
      const patch = {}
      if (name !== category.name) patch.name = name
      if (form.color !== category.color.toUpperCase()) patch.color = form.color
      if (form.icon !== category.icon) patch.icon = form.icon
      if (!Object.keys(patch).length) { onClose(); return }
      call = () => api.updateCategory(token, category.id, patch)
    } else {
      call = () => api.createCategory(token, { name, type: form.type, color: form.color, icon: form.icon })
    }

    setBusy(true); setError(null); setErrors({})
    try {
      await call()
      onSaved(editing ? 'Kategori güncellendi' : 'Kategori eklendi')
    } catch (err) {
      fail(err)
    }
  }

  return (
    <Dialog id="cat-title" title={editing ? 'Kategoriyi düzenle' : 'Kategori ekle'} onClose={onClose} busy={busy} focus="#cat-name">
      <form onSubmit={submit} noValidate>
        {error && <Alert>{error.text || errorText(error)}</Alert>}
        <div className="cat-preview" aria-hidden="true">
          <CategoryBadge icon={form.icon} color={form.color} size={44} />
          <b>{form.name.trim() || 'Kategori adı'}</b>
        </div>
        <Field id="cat-name" label="Ad" maxLength={50} autoComplete="off" value={form.name} onChange={(e) => update('name', e.target.value)} error={errors.name} />
        {editing ? (
          <div className="field">
            <div className="label-row"><span className="static-label">Tür</span></div>
            <p className="static-value">{form.type === 'INCOME' ? 'Gelir' : 'Gider'}</p>
            <p className="hint">Kategorinin türü sonradan değiştirilemez.</p>
          </div>
        ) : (
          <>
            <Segmented name="cat-type" label="Tür" value={form.type} onChange={(v) => update('type', v)} options={TYPES} describedBy={errors.type ? 'cat-type-err' : undefined} invalid={errors.type} />
            {errors.type && <p className="err seg-err" id="cat-type-err">{errors.type}</p>}
          </>
        )}
        <fieldset className="pick-set" aria-describedby={errors.color ? 'cat-color-err' : undefined} aria-invalid={errors.color ? 'true' : undefined}>
          <legend>Renk</legend>
          <div className="swatches">
            {PALETTE.map((c) => (
              <label key={c} className="swatch">
                <input type="radio" name="cat-color" value={c} aria-label={`Renk ${c}`} checked={form.color === c} onChange={() => update('color', c)} />
                <span style={{ background: c }} />
              </label>
            ))}
          </div>
          <label className="custom-color">
            <span>Özel renk</span>
            <input type="color" value={form.color.toLowerCase()} onChange={(e) => update('color', e.target.value.toUpperCase())} />
            <code>{form.color}</code>
          </label>
          {errors.color && <p className="err" id="cat-color-err">{errors.color}</p>}
        </fieldset>
        <fieldset className="pick-set" aria-describedby={errors.icon ? 'cat-icon-err' : undefined} aria-invalid={errors.icon ? 'true' : undefined}>
          <legend>İkon</legend>
          <div className="icon-grid">
            {CATEGORY_ICONS.map((name) => (
              <label key={name} className="icon-opt">
                <input type="radio" name="cat-icon" value={name} aria-label={ICON_LABELS[name]} checked={form.icon === name} onChange={() => update('icon', name)} />
                <span><Icon name={name} size={20} /></span>
              </label>
            ))}
          </div>
          {errors.icon && <p className="err" id="cat-icon-err">{errors.icon}</p>}
        </fieldset>
        <div className="form-actions">
          <button type="button" className="btn btn-line" onClick={onClose} disabled={busy}>Vazgeç</button>
          <button type="submit" id="cat-submit" className="btn btn-solid" disabled={busy}>{busy ? 'Kaydediliyor…' : 'Kaydet'}</button>
        </div>
      </form>
    </Dialog>
  )
}
