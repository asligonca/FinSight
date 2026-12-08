import { useState } from 'react'
import { Link, useLocation, useNavigate } from 'react-router-dom'
import { ApiError } from '../api.js'
import { useAuth } from '../auth.jsx'
import { Alert, Field, Header } from '../components.jsx'
import { useI18n } from '../i18n.jsx'

export default function Login() {
  const { t } = useI18n()
  const { login, notice, clearNotice } = useAuth()
  const nav = useNavigate()
  const { state } = useLocation()
  const [email, setEmail] = useState(state?.registered || '')
  const [password, setPassword] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  async function submit(e) {
    e.preventDefault()
    setError(''); clearNotice()
    if (!email.trim() || !password) return setError(t('login.missing'))
    setBusy(true)
    try {
      await login(email.trim(), password)
      nav(state?.from || '/account', { replace: true })
    } catch (err) {
      setError(err instanceof ApiError && err.status === 401 ? t('login.invalid') : err.status === 0 ? t('api.unreachable') : err.message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <Header />
      <main className="auth wrap">
        <div className="auth-card">
          <h1>{t('login.title')}</h1>
          <p className="sub">{t('login.new')} <Link to="/register">{t('login.createlink')}</Link></p>
          {state?.registered && !error && <Alert kind="ok">{t('login.created')}</Alert>}
          {notice && !error && <Alert kind="info">{t(notice)}</Alert>}
          {error && <Alert>{error}</Alert>}
          <form onSubmit={submit} noValidate>
            <Field id="email" type="email" label={t('login.email')} autoComplete="username" value={email} onChange={(e) => setEmail(e.target.value)} />
            <Field id="password" type="password" label={t('login.password')} autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} />
            <button className="btn btn-solid btn-lg btn-block" disabled={busy}>{busy ? t('login.busy') : t('login.submit')}</button>
          </form>
        </div>
      </main>
    </>
  )
}
