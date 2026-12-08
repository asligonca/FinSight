import { Link } from 'react-router-dom'
import { useAuth } from './auth.jsx'
import { useI18n } from './i18n.jsx'

export function Logo() {
  const { t } = useI18n()
  return (
    <Link to="/" className="logo" aria-label={t('nav.home')}>
      <svg width="26" height="26" viewBox="0 0 32 32" aria-hidden="true">
        <rect width="32" height="32" rx="7" fill="currentColor" />
        <path d="M7 22l6-7 4 4 8-10" fill="none" stroke="var(--paper)" strokeWidth="2.6" strokeLinecap="round" strokeLinejoin="round" />
      </svg>
      <span>FinSight</span>
    </Link>
  )
}

function LangSwitch() {
  const { lang, setLang, t } = useI18n()
  return (
    <div className="lang" role="group" aria-label={t('lang.label')}>
      {['tr', 'en'].map((l) => (
        <button key={l} type="button" lang={l} aria-pressed={lang === l} onClick={() => setLang(l)}>
          {l.toUpperCase()}
        </button>
      ))}
    </div>
  )
}

export function Header() {
  const { token, logout } = useAuth()
  const { t } = useI18n()
  return (
    <header className="header">
      <div className="wrap header-row">
        <Logo />
        <nav className="nav" aria-label={t('nav.main')}>
          <LangSwitch />
          {token ? (
            <>
              <Link to="/account" className="btn btn-quiet nav-opt">{t('nav.account')}</Link>
              <button className="btn btn-quiet" onClick={() => logout()}>{t('nav.signout')}</button>
            </>
          ) : (
            <>
              <Link to="/login" className="btn btn-quiet nav-opt">{t('nav.signin')}</Link>
              <Link to="/register" className="btn btn-solid">{t('nav.create')}</Link>
            </>
          )}
        </nav>
      </div>
    </header>
  )
}

export function Field({ label, hint, error, id, ...input }) {
  const describedBy = [hint && `${id}-hint`, error && `${id}-err`].filter(Boolean).join(' ') || undefined
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      <input id={id} name={id} aria-invalid={error ? 'true' : undefined} aria-describedby={describedBy} {...input} />
      {hint && <p className="hint" id={`${id}-hint`}>{hint}</p>}
      {error && <p className="err" id={`${id}-err`}>{error}</p>}
    </div>
  )
}

export function Alert({ kind = 'error', children }) {
  return <div className={`alert alert-${kind}`} role={kind === 'error' ? 'alert' : 'status'}>{children}</div>
}
