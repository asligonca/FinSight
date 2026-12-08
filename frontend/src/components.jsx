import { useEffect, useRef, useState } from 'react'
import { Link, useLocation } from 'react-router-dom'
import { api } from './api.js'
import { useAuth } from './auth.jsx'

const ICONS = {
  check: 'M5 12.5l4.5 4.5L19 7.5',
  arrowRight: 'M5 12h14M13 6l6 6-6 6',
  arrowUp: 'M12 19V5M6 11l6-6 6 6',
  arrowDown: 'M12 5v14M6 13l6 6 6-6',
  mail: 'M4 6h16v12H4zM4 7l8 6 8-6',
  refresh: 'M20 11a8 8 0 0 0-14.5-4M4 4v4h4M4 13a8 8 0 0 0 14.5 4M20 20v-4h-4',
  logout: 'M10 4H5v16h5M15 8l4 4-4 4M19 12H9',
  user: 'M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM4 20c0-4 4-6 8-6s8 2 8 6',
  chevron: 'M6 9l6 6 6-6',
  eye: 'M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12zM12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z',
  eyeOff: 'M3 3l18 18M10.6 5.1A10 10 0 0 1 12 5c6.5 0 10 7 10 7a17 17 0 0 1-3.2 4M6.5 6.6C3.7 8.4 2 12 2 12s3.5 7 10 7c1.6 0 3-.4 4.3-1M9.9 9.9a3 3 0 0 0 4.2 4.2',
  copy: 'M9 9h10v10H9zM5 15V5h10',
  info: 'M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18zM12 11v5M12 8h.01',
  list: 'M9 6h11M9 12h11M9 18h11M4 6h.01M4 12h.01M4 18h.01',
  wallet: 'M3 7h18v12H3zM3 7l2-3h12v3M16 13h2',
  chart: 'M5 20V10M10 20V5M15 20v-8M20 20v-5',
  menu: 'M4 7h16M4 12h16M4 17h16',
  close: 'M6 6l12 12M18 6L6 18',
  cart: 'M3 4h3l2 11h10l2-8H7M9 20h.01M17 20h.01',
  coffee: 'M5 8h11v6a4 4 0 0 1-4 4H9a4 4 0 0 1-4-4zM16 9h2a2 2 0 0 1 0 4h-2M8 3v2M12 3v2',
  bolt: 'M13 3L5 13h6l-1 8 8-10h-6z',
  home: 'M4 11l8-7 8 7v9h-5v-6H9v6H4z',
  plus: 'M12 5v14M5 12h14',
  lock: 'M6 11h12v9H6zM8 11V8a4 4 0 0 1 8 0v3',
  server: 'M4 5h16v6H4zM4 13h16v6H4zM8 8h.01M8 16h.01',
  database: 'M4 6c0-1.7 3.6-3 8-3s8 1.3 8 3-3.6 3-8 3-8-1.3-8-3zM4 6v12c0 1.7 3.6 3 8 3s8-1.3 8-3V6M4 12c0 1.7 3.6 3 8 3s8-1.3 8-3',
  window: 'M3 5h18v14H3zM3 9h18M6 7h.01M9 7h.01',
  help: 'M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18zM9.5 9.5a2.5 2.5 0 1 1 3.5 2.3c-.7.3-1 .9-1 1.7M12 17h.01',
}

export function Icon({ name, size = 18, className }) {
  return (
    <svg className={className} width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d={ICONS[name]} />
    </svg>
  )
}

// Logo A: siyah yuvarlak kare, beyaz "F", mavi nokta.
export function LogoMark({ size = 34 }) {
  return (
    <svg width={size} height={size} viewBox="0 0 64 64" aria-hidden="true">
      <rect width="64" height="64" rx="18" fill="#0b0c10" />
      <path d="M21 47V22a6 6 0 0 1 6-6h15a3 3 0 0 1 0 6H27.5v7H37a3 3 0 0 1 0 6h-9.5v12a3.2 3.2 0 0 1-6.5 0z" fill="#fff" />
      <circle cx="46" cy="44" r="5" fill="#2f5bff" />
    </svg>
  )
}

export function Logo() {
  return (
    <Link to="/" className="logo" aria-label="FinSight ana sayfa">
      <LogoMark />
      <span>FinSight</span>
    </Link>
  )
}

export const SECTIONS = [
  ['Özellikler', 'ozellikler'],
  ['Nasıl çalışır', 'nasil-calisir'],
  ['Güvenlik', 'guvenlik'],
  ['SSS', 'sss'],
]

export const initials = (p) => [p?.firstName, p?.lastName].filter(Boolean).map((s) => [...s][0].toLocaleUpperCase('tr-TR')).join('')

function UserMenu({ profile }) {
  const { logout } = useAuth()
  const [open, setOpen] = useState(false)
  const ref = useRef()
  const { pathname } = useLocation()
  useEffect(() => setOpen(false), [pathname])
  useEffect(() => {
    if (!open) return
    const away = (e) => { if (!ref.current?.contains(e.target)) setOpen(false) }
    const esc = (e) => { if (e.key === 'Escape') setOpen(false) }
    document.addEventListener('mousedown', away)
    document.addEventListener('keydown', esc)
    return () => { document.removeEventListener('mousedown', away); document.removeEventListener('keydown', esc) }
  }, [open])

  const full = [profile?.firstName, profile?.lastName].filter(Boolean).join(' ')
  return (
    <div className="usermenu" ref={ref}>
      <button type="button" className="userbtn" aria-haspopup="menu" aria-expanded={open} onClick={() => setOpen(!open)}>
        <span className="avatar avatar-sm" aria-hidden="true">{initials(profile) || '·'}</span>
        <span className="username">{profile?.firstName || 'Hesabım'}</span>
        <Icon name="chevron" size={16} />
      </button>
      {open && (
        <div className="menu" role="menu">
          <div className="menu-head"><strong>{full}</strong><span>{profile?.email}</span></div>
          <Link to="/account" role="menuitem"><Icon name="user" />Hesabım</Link>
          <button type="button" role="menuitem" className="menu-danger" onClick={() => logout()}><Icon name="logout" />Çıkış yap</button>
        </div>
      )}
    </div>
  )
}

export function Header() {
  const { token, profile, logout } = useAuth()
  const [open, setOpen] = useState(false)
  const { pathname, hash } = useLocation()
  useEffect(() => setOpen(false), [pathname, hash])

  return (
    <header className="header">
      <div className="wrap header-row">
        <Logo />
        <nav className="nav-links" aria-label="Ana menü">
          {SECTIONS.map(([label, id]) => <Link key={id} to={`/#${id}`}>{label}</Link>)}
        </nav>
        <div className="header-right">
          {token ? (
            <UserMenu profile={profile} />
          ) : (
            <>
              <Link to="/login" className="btn btn-text nav-opt">Giriş yap</Link>
              <Link to="/register" className="btn btn-solid nav-opt">Ücretsiz hesap aç</Link>
            </>
          )}
          <button type="button" className="burger" aria-label={open ? 'Menüyü kapat' : 'Menüyü aç'} aria-expanded={open} aria-controls="mobile-menu" onClick={() => setOpen(!open)}>
            <Icon name={open ? 'close' : 'menu'} size={22} />
          </button>
        </div>
      </div>
      {open && (
        <nav id="mobile-menu" className="mobile-menu wrap" aria-label="Mobil menü">
          {SECTIONS.map(([label, id]) => <Link key={id} to={`/#${id}`}>{label}</Link>)}
          {token ? (
            <>
              <Link to="/account">Hesabım</Link>
              <button type="button" onClick={() => logout()}>Çıkış yap</button>
            </>
          ) : (
            <>
              <Link to="/login">Giriş yap</Link>
              <Link to="/register" className="btn btn-solid">Ücretsiz hesap aç</Link>
            </>
          )}
        </nav>
      )}
    </header>
  )
}

const REPO = 'https://github.com/asligonca/FinSight'

export function Footer({ status, cta = false }) {
  const label = { checking: 'API kontrol ediliyor…', up: 'API çalışıyor', down: "API'ye ulaşılamıyor" }[status]
  return (
    <footer className={`footer${cta ? ' closing' : ''}`}>
      <div className="wrap">
        {cta && (
          <div className="closing-cta">
            <div>
              <h2>Ücretsiz hesabını aç</h2>
              <p className="section-lead">Parolanı belirle, e-postanı doğrula; hesabın hazır.</p>
              <div className="actions">
                <Link to="/register" className="btn btn-solid btn-xl">Ücretsiz hesap aç<Icon name="arrowRight" size={18} /></Link>
              </div>
            </div>
            <ul className="closing-checks">
              <li><Icon name="check" size={16} />Hesap ücreti 0 ₺</li>
              <li><Icon name="check" size={16} />E-posta doğrulamalı kayıt</li>
              <li><Icon name="check" size={16} />Paranı tutmaz</li>
            </ul>
          </div>
        )}
        <div className="footer-grid">
          <div>
            <Logo />
            <p className="footer-slogan">Kişisel finans uygulaması.</p>
            <p className={`pill status-${status}`}><span className="dot" aria-hidden="true" />{label}</p>
          </div>
          <nav aria-label="Ürün">
            <p className="footer-h">Ürün</p>
            <ul>{SECTIONS.map(([l, id]) => <li key={id}><Link to={`/#${id}`}>{l}</Link></li>)}</ul>
          </nav>
          <nav aria-label="Hesap">
            <p className="footer-h">Hesap</p>
            <ul><li><Link to="/account">Hesabım</Link></li></ul>
          </nav>
          <nav aria-label="Proje">
            <p className="footer-h">Proje</p>
            <ul><li><a href={REPO} target="_blank" rel="noreferrer">GitHub'da kaynak kod</a></li></ul>
          </nav>
        </div>
        <div className="footer-legal">
          <p>FinSight, öğrenme odaklı bir portföy projesidir. Banka, ödeme kuruluşu ya da yatırım danışmanı değildir ve paranı tutmaz. Bu sitedeki örnek tutarlar temsilidir.</p>
          <p>© 2026 FinSight. Öğrenme odaklı bir portföy projesi.</p>
        </div>
      </div>
    </footer>
  )
}

// Sayfa iskeleti: üst menü + içerik + alt bilgi. API durumu altbilgideki rozete gider.
export function Layout({ children, home = false }) {
  const [apiState, setApiState] = useState('checking')
  useEffect(() => {
    let live = true
    api.health().then(() => live && setApiState('up')).catch(() => live && setApiState('down'))
    return () => { live = false }
  }, [])
  return (
    <>
      <a className="skip-link" href="#main">İçeriğe geç</a>
      <Header />
      <main id="main" className={home ? 'is-home' : undefined}>{children}</main>
      <Footer status={apiState} cta={home} />
    </>
  )
}

export function Field({ label, hint, error, id, aside, ...input }) {
  const describedBy = [hint && `${id}-hint`, error && `${id}-err`].filter(Boolean).join(' ') || undefined
  return (
    <div className="field">
      <div className="label-row"><label htmlFor={id}>{label}</label>{aside && <span className="aside">{aside}</span>}</div>
      <input id={id} name={id} aria-invalid={error ? 'true' : undefined} aria-describedby={describedBy} {...input} />
      {hint && <p className="hint" id={`${id}-hint`}>{hint}</p>}
      {error && <p className="err" id={`${id}-err`}>{error}</p>}
    </div>
  )
}

// Parola alanı: göster/gizle düğmeli. `children` alanın altına (ör. güç çubuğu) eklenir.
export function PasswordField({ label, children, hint, error, id, ...input }) {
  const [shown, setShown] = useState(false)
  const describedBy = [hint && `${id}-hint`, error && `${id}-err`].filter(Boolean).join(' ') || undefined
  return (
    <div className="field">
      <div className="label-row"><label htmlFor={id}>{label}</label></div>
      <div className="pw">
        <input id={id} name={id} type={shown ? 'text' : 'password'} aria-invalid={error ? 'true' : undefined} aria-describedby={describedBy} {...input} />
        <button type="button" className="pw-toggle" aria-label={shown ? 'Parolayı gizle' : 'Parolayı göster'} aria-pressed={shown} onClick={() => setShown(!shown)}>
          <Icon name={shown ? 'eyeOff' : 'eye'} />
        </button>
      </div>
      {children}
      {hint && <p className="hint" id={`${id}-hint`}>{hint}</p>}
      {error && <p className="err" id={`${id}-err`}>{error}</p>}
    </div>
  )
}

export function Alert({ kind = 'error', children }) {
  return <div className={`alert alert-${kind}`} role={kind === 'error' ? 'alert' : 'status'}>{children}</div>
}
