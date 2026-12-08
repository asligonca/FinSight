import { useState } from 'react'
import { Link, useLocation, useNavigate } from 'react-router-dom'
import { useAuth } from '../auth.jsx'
import { AuthShell, GoogleSignIn } from '../auth-ui.jsx'
import { Alert, Field, PasswordField } from '../components.jsx'
import { errorText } from '../errors.js'

export default function Login() {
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
    if (!email.trim() || !password) return setError('E-posta ve parolanı gir.')
    setBusy(true)
    try {
      await login(email.trim(), password)
      nav(state?.from || '/account', { replace: true })
    } catch (err) {
      setError(errorText(err))
    } finally {
      setBusy(false)
    }
  }

  return (
    <AuthShell headline="Kaldığın yerden devam et.">
      <h1>Giriş yap</h1>
      <p className="sub">Yeni misin? <Link to="/register">Hesap oluştur</Link></p>
      {state?.registered && !error && <Alert kind="ok">Kayıt isteğin alındı. E-posta adresini kontrol et; doğrulama bağlantısı gelmediyse bu adresle zaten bir hesabın olabilir, giriş yapmayı dene.</Alert>}
      {notice && !error && <Alert kind="info">{notice}</Alert>}
      {error && <Alert>{error}</Alert>}
      <form onSubmit={submit} noValidate>
        <Field id="email" type="email" label="E-posta" autoComplete="username" value={email} onChange={(e) => setEmail(e.target.value)} />
        <PasswordField id="password" label="Parola" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} />
        <button className="btn btn-solid btn-lg btn-block" disabled={busy}>{busy ? 'Giriş yapılıyor…' : 'Giriş yap'}</button>
      </form>
      <GoogleSignIn onError={(m) => { clearNotice(); setError(m) }} />
    </AuthShell>
  )
}
