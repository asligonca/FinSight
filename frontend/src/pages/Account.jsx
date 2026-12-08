import { useEffect, useState } from 'react'
import { api, ApiError } from '../api.js'
import { useAuth } from '../auth.jsx'
import { Alert, Header } from '../components.jsx'
import { useI18n } from '../i18n.jsx'

const date = (locale, v) => (v ? new Intl.DateTimeFormat(locale, { dateStyle: 'long' }).format(new Date(v)) : null)

function useMinutesLeft(expiresAt) {
  const calc = () => Math.max(0, Math.ceil((expiresAt - Date.now()) / 60000))
  const [m, setM] = useState(calc)
  useEffect(() => {
    const t = setInterval(() => setM(calc()), 15000)
    return () => clearInterval(t)
  }, [expiresAt])
  return m
}

export default function Account() {
  const { t, locale } = useI18n()
  const { token, expiresAt, logout } = useAuth()
  const [profile, setProfile] = useState(null)
  const [error, setError] = useState('')
  const minutes = useMinutesLeft(expiresAt)

  useEffect(() => {
    let live = true
    api.me(token).then((p) => live && setProfile(p)).catch((err) => {
      if (!live) return
      if (err instanceof ApiError && err.status === 401) logout('auth.expired')
      else setError(err.status === 404 ? t('acc.gone') : err.status === 0 ? t('api.unreachable') : err.message)
    })
    return () => { live = false }
  }, [token, logout])

  const name = profile && [profile.firstName, profile.lastName].filter(Boolean).join(' ')
  const rows = profile && [
    [t('acc.email'), profile.email],
    [t('acc.phone'), profile.phone],
    [t('acc.birthday'), profile.birthday && date(locale, profile.birthday + 'T00:00:00')],
    [t('acc.since'), date(locale, profile.createdAt)],
    [t('acc.id'), profile.id, 'mono'],
  ]

  return (
    <>
      <Header />
      <main className="wrap account">
        {error && <Alert>{error}</Alert>}
        {!profile && !error && <p className="loading" role="status">{t('acc.loading')}</p>}
        {profile && (
          <>
            <div className="account-head">
              <div>
                <p className="kicker">{t('acc.signedas')}</p>
                <h1>{name}</h1>
              </div>
              <p className={`badge ${profile.emailVerified ? 'badge-ok' : 'badge-warn'}`}>
                {profile.emailVerified ? t('acc.verified') : t('acc.unverified')}
              </p>
            </div>

            {!profile.emailVerified && (
              <Alert kind="info">{t('acc.verifynote')}</Alert>
            )}

            <dl className="profile">
              {rows.map(([k, v, cls]) => (
                <div key={k}>
                  <dt>{k}</dt>
                  <dd className={cls}>{v || <span className="muted">{t('acc.notset')}</span>}</dd>
                </div>
              ))}
            </dl>

            <section className="empty" aria-labelledby="empty-h">
              <h2 id="empty-h">{t('acc.emptyt')}</h2>
              <p>{t('acc.emptyd')}</p>
            </section>

            <p className="session">{minutes === 1 ? t('acc.session.one') : t('acc.session.many', { n: minutes })}</p>
          </>
        )}
      </main>
    </>
  )
}
