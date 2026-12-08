import { useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { api, ApiError } from '../api.js'
import { AuthShell, GoogleSignIn, PasswordStrength } from '../auth-ui.jsx'
import { Alert, Field, PasswordField } from '../components.jsx'
import { errorText, translateMessage } from '../errors.js'

const MIN = 15, MAX = 72

export default function Register() {
  const nav = useNavigate()
  const [form, setForm] = useState({ firstName: '', lastName: '', email: '', password: '' })
  const [errors, setErrors] = useState({})
  const [formError, setFormError] = useState('')
  const [busy, setBusy] = useState(false)
  const set = (k) => (e) => setForm((f) => ({ ...f, [k]: e.target.value }))
  const first = (k) => (errors[k]?.[0] ? translateMessage(errors[k][0]) : undefined)

  async function submit(e) {
    e.preventDefault()
    setErrors({}); setFormError('')
    const local = {}
    if (!form.firstName.trim()) local.firstName = ['First name is required']
    if (form.password.length < MIN) local.password = ['Password must be between 15 and 72 characters']
    if (Object.keys(local).length) return setErrors(local)

    setBusy(true)
    try {
      const body = { ...form, firstName: form.firstName.trim(), email: form.email.trim() }
      body.lastName = form.lastName.trim() || null // backend boş metni reddeder, null kabul eder
      await api.register(body)
      nav('/login', { state: { registered: form.email.trim() } })
    } catch (err) {
      if (err instanceof ApiError && err.status === 400) setErrors(err.fieldErrors)
      else if (err instanceof ApiError && err.status === 409) setErrors({ email: ['Email already exists'] })
      else setFormError(errorText(err))
    } finally {
      setBusy(false)
    }
  }

  return (
    <AuthShell headline="Paranın nereye gittiğini bil.">
      <h1>Hesabını oluştur</h1>
      <p className="sub">Zaten kayıtlı mısın? <Link to="/login">Giriş yap</Link></p>
      {formError && <Alert>{formError}</Alert>}
      <form onSubmit={submit} noValidate>
        <div className="row2">
          <Field id="firstName" label="Ad" autoComplete="given-name" maxLength={100} value={form.firstName} onChange={set('firstName')} error={first('firstName')} />
          <Field id="lastName" label="Soyad" aside="İsteğe bağlı" autoComplete="family-name" maxLength={100} value={form.lastName} onChange={set('lastName')} error={first('lastName')} />
        </div>
        <Field id="email" type="email" label="E-posta" autoComplete="email" maxLength={255} value={form.email} onChange={set('email')} error={first('email')} />
        <PasswordField id="password" label="Parola" autoComplete="new-password" maxLength={MAX}
          hint="15 ile 72 karakter arası olmalı. İlgisiz kelimelerden oluşan kısa bir parola cümlesi iyi çalışır."
          value={form.password} onChange={set('password')} error={first('password')}>
          <PasswordStrength length={form.password.length} />
        </PasswordField>
        <button className="btn btn-solid btn-lg btn-block" disabled={busy}>{busy ? 'Hesap oluşturuluyor…' : 'Hesap oluştur'}</button>
      </form>
      <GoogleSignIn onError={setFormError} />
    </AuthShell>
  )
}
