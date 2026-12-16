import { useEffect, useRef, useState } from 'react'
import { useLocation, useNavigate } from 'react-router-dom'
import { ApiError } from './api.js'
import { useAuth } from './auth.jsx'
import { Icon, Layout } from './components.jsx'
import { errorText } from './errors.js'

export const GOOGLE_UNAVAILABLE = 'Google ile giriş şu an kullanılamıyor.'
const CLIENT_ID = import.meta.env.VITE_GOOGLE_CLIENT_ID || ''
const GIS_SRC = 'https://accounts.google.com/gsi/client'

export function AuthShell({ headline, children }) {
  return (
    <Layout>
      <section className="auth wrap">
        <aside className="promo" aria-label="FinSight tanıtımı">
          <h2>{headline}</h2>
          <p>Gelirin, giderin ve bütçen tek bir yerde.</p>
          <ul className="checks">
            <li><span><Icon name="check" size={13} /></span>Dakikalar içinde ücretsiz hesap</li>
            <li><span><Icon name="check" size={13} /></span>Parolalar yalnızca özet olarak saklanır</li>
            <li><span><Icon name="check" size={13} /></span>Güvenlik öncelikli API</li>
          </ul>
          <div className="promo-phone" aria-hidden="true"><SamplePanel /></div>
        </aside>
        <div className="auth-card">{children}</div>
      </section>
    </Layout>
  )
}

const TXN = [
  ['Maaş', 'Bugün', '+₺42.500', 'in', 'wallet'],
  ['Market alışverişi', 'Bugün', '−₺1.284', 'cart', 'cart'],
]

export function SamplePanel() {
  return (
    <div className="sample">
      <div className="sample-top"><span className="avatar avatar-xs">D</span><strong>Merhaba, Deniz</strong><em className="chip">Örnek görünüm</em></div>
      <div className="balance">
        <small>Bu ayki bakiye</small>
        <b>₺14.640</b>
        <div className="flows"><span><Icon name="arrowUp" size={13} />₺42.500</span><span><Icon name="arrowDown" size={13} />₺27.860</span></div>
      </div>
      <h3>Son işlemler</h3>
      <ul>
        {TXN.map(([n, d, a, k, i]) => (
          <li key={n}><span className={`ticon ${k === 'in' ? 'ti-green' : 'ti-orange'}`}><Icon name={i} size={16} /></span><span><b>{n}</b><small>{d}</small></span><strong className={k === 'in' ? 'pos' : ''}>{a}</strong></li>
        ))}
      </ul>
    </div>
  )
}

export function missingCharacter(password) {
  if (!/\p{Lu}/u.test(password)) return 'Büyük harf ekle'
  if (!/\p{Ll}/u.test(password)) return 'Küçük harf ekle'
  if (!/[0-9]/.test(password)) return 'Rakam ekle'
  return ''
}

export function PasswordStrength({ password }) {
  const length = password.length
  const missing = length < 8 ? 'En az 8 karakter' : missingCharacter(password)
  const level = missing ? 0 : length < 15 ? 1 : 2
  const text = missing || ['', 'Yeterli', 'Güçlü'][level]
  return (
    <div className="strength" data-level={level}>
      <span className="bar" aria-hidden="true"><i style={{ width: `${Math.min(100, (length / 15) * 100)}%` }} /></span>
      <span className="strength-text" aria-live="polite">{text}</span>
    </div>
  )
}

function GoogleLogo() {
  return (
    <svg width="18" height="18" viewBox="0 0 48 48" aria-hidden="true">
      <path fill="#EA4335" d="M24 9.5c3.5 0 6.6 1.2 9.1 3.6l6.8-6.8C35.8 2.4 30.3 0 24 0 14.6 0 6.5 5.4 2.6 13.2l7.9 6.1C12.4 13.6 17.7 9.5 24 9.5z" />
      <path fill="#4285F4" d="M46.1 24.5c0-1.6-.1-3.1-.4-4.5H24v9h12.4c-.5 2.9-2.2 5.3-4.6 6.9l7.1 5.5c4.2-3.9 6.8-9.6 6.8-16.9z" />
      <path fill="#FBBC05" d="M10.5 28.7a14.500 14.5 0 0 1 0-9.4l-7.9-6.1a24 24 0 0 0 0 21.600l7.9-6.1z" />
      <path fill="#34A853" d="M24 48c6.500 0 11.9-2.1 15.900-5.800l-7.100-5.500c-2 1.400-4.6 2.2-8.800 2.200-6.300 0-11.600-4.100-13.500-9.800l-7.900 6.100C6.500 42.600 14.600 48 24 48z" />
    </svg>
  )
}

export function GoogleSignIn({ onError }) {
  const { loginWithGoogle } = useAuth()
  const nav = useNavigate()
  const { state } = useLocation()
  const slot = useRef()
  const [ready, setReady] = useState(false)
  const from = state?.from || '/account'

  useEffect(() => {
    if (!CLIENT_ID) return
    const init = () => {
      window.google.accounts.id.initialize({
        client_id: CLIENT_ID,
        callback: async ({ credential }) => {
          try {
            await loginWithGoogle(credential)
            nav(from, { replace: true })
          } catch (err) {
            onError(err instanceof ApiError ? errorText(err) : errorText(null))
          }
        },
      })
      window.google.accounts.id.renderButton(slot.current, { theme: 'outline', size: 'large', shape: 'pill', text: 'continue_with', locale: 'tr', width: slot.current.offsetWidth })
      setReady(true)
    }
    if (window.google?.accounts?.id) return init()
    let script = document.querySelector(`script[src="${GIS_SRC}"]`)
    if (!script) {
      script = Object.assign(document.createElement('script'), { src: GIS_SRC, async: true })
      document.head.append(script)
    }
    script.addEventListener('load', init)
    return () => script.removeEventListener('load', init)
  }, [])

  return (
    <>
      <div className="or"><span>veya</span></div>
      <div ref={slot} className="gis-slot" hidden={!ready} />
      {!ready && (
        <button type="button" className="btn btn-line btn-lg btn-block" onClick={() => onError(GOOGLE_UNAVAILABLE)}>
          <GoogleLogo />Google ile devam et
        </button>
      )}
    </>
  )
}
