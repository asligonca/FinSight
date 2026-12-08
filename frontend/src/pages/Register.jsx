import { useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { api, ApiError } from '../api.js'
import { Alert, Field, Header } from '../components.jsx'
import { useI18n } from '../i18n.jsx'

const MIN = 15, MAX = 72

export default function Register() {
  const { t, tServer } = useI18n()
  const nav = useNavigate()
  const [form, setForm] = useState({ firstName: '', lastName: '', email: '', password: '' })
  const [errors, setErrors] = useState({})
  const [formError, setFormError] = useState('')
  const [busy, setBusy] = useState(false)
  const set = (k) => (e) => setForm((f) => ({ ...f, [k]: e.target.value }))
  const first = (k) => (errors[k]?.[0] ? tServer(errors[k][0]) : undefined)

  async function submit(e) {
    e.preventDefault()
    setErrors({}); setFormError('')
    const local = {}
    if (!form.firstName.trim()) local.firstName = [t('reg.needfirst')]
    if (form.password.length < MIN) local.password = [t('reg.shortpw')]
    if (Object.keys(local).length) return setErrors(local)

    setBusy(true)
    try {
      const body = { ...form, firstName: form.firstName.trim(), email: form.email.trim() }
      body.lastName = form.lastName.trim() || null // backend rejects an empty string but accepts null
      await api.register(body)
      nav('/login', { state: { registered: form.email.trim() } })
    } catch (err) {
      if (err instanceof ApiError && err.status === 400) setErrors(err.fieldErrors)
      else if (err instanceof ApiError && err.status === 409) setErrors({ email: [t('reg.exists')] })
      else setFormError(err.status === 0 ? t('api.unreachable') : err.message)
    } finally {
      setBusy(false)
    }
  }

  const len = form.password.length
  return (
    <>
      <Header />
      <main className="auth wrap">
        <div className="auth-card">
          <h1>{t('reg.title')}</h1>
          <p className="sub">{t('reg.have')} <Link to="/login">{t('nav.signin')}</Link></p>
          {formError && <Alert>{formError}</Alert>}
          <form onSubmit={submit} noValidate>
            <div className="row2">
              <Field id="firstName" label={t('reg.first')} autoComplete="given-name" maxLength={100} value={form.firstName} onChange={set('firstName')} error={first('firstName')} />
              <Field id="lastName" label={t('reg.last')} autoComplete="family-name" maxLength={100} value={form.lastName} onChange={set('lastName')} error={first('lastName')} />
            </div>
            <Field id="email" type="email" label={t('reg.email')} autoComplete="email" maxLength={255} value={form.email} onChange={set('email')} error={first('email')} />
            <Field id="password" type="password" label={t('reg.password')} autoComplete="new-password" maxLength={MAX}
              hint={t('reg.hint', { n: len })}
              value={form.password} onChange={set('password')} error={first('password')} />
            <button className="btn btn-solid btn-lg btn-block" disabled={busy}>{busy ? t('reg.busy') : t('reg.submit')}</button>
          </form>
        </div>
      </main>
    </>
  )
}
