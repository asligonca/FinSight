import { useEffect, useState } from 'react'
import { api, ApiError } from '../api.js'
import { useAuth } from '../auth.jsx'
import { Alert, Icon, Layout, initials } from '../components.jsx'
import { errorText } from '../errors.js'

const fmt = (opts) => new Intl.DateTimeFormat('tr-TR', opts)
const longDate = fmt({ dateStyle: 'long' })
const dayName = fmt({ weekday: 'long', day: 'numeric', month: 'long' })

// Her saniye değil, geri sayım gerektiğinde tik atan basit zamanlayıcı.
function useNow(interval) {
  const [now, setNow] = useState(Date.now)
  useEffect(() => {
    const t = setInterval(() => setNow(Date.now()), interval)
    return () => clearInterval(t)
  }, [interval])
  return now
}

function SessionCard({ expiresAt, ttlMs, onLogout }) {
  const total = ttlMs || expiresAt - Date.now()
  const left = Math.max(0, expiresAt - useNow(5000))
  const minutes = Math.ceil(left / 60000)
  const C = 2 * Math.PI * 26
  return (
    <section className="card" aria-labelledby="sess-h">
      <h2 id="sess-h">Oturum</h2>
      <div className="session">
        <svg width="64" height="64" viewBox="0 0 64 64" aria-hidden="true">
          <circle cx="32" cy="32" r="26" fill="none" stroke="#e6ebf5" strokeWidth="6" />
          <circle cx="32" cy="32" r="26" fill="none" stroke="#2f5bff" strokeWidth="6" strokeLinecap="round" strokeDasharray={C} strokeDashoffset={C * (1 - Math.min(1, left / total))} transform="rotate(-90 32 32)" />
        </svg>
        <div>
          <p className="session-left">Oturum açık</p>
          <p className="muted">Güvenliğin için oturum anahtarın her {Math.round(total / 60000)} dakikada bir sessizce yenilenir (sonraki yenileme ~{minutes} dk). Çıkış yapınca oturum sunucuda da kapanır.</p>
        </div>
      </div>
      <button type="button" className="btn btn-line btn-block" onClick={onLogout}><Icon name="logout" />Çıkış yap</button>
    </section>
  )
}

const NEXT = [
  ['list', 'Gelir ve giderler', 'İşlemlerini kategorilere göre kaydet.'],
  ['wallet', 'Aylık bütçeler', 'Her kategori için harcama limiti.'],
  ['chart', 'Finansal sağlık raporları', 'Aylık trendler ve dağılımlar.'],
]

function CopyButton({ value, label }) {
  const [done, setDone] = useState(false)
  async function copy() {
    try { await navigator.clipboard.writeText(String(value)); setDone(true); setTimeout(() => setDone(false), 1500) } catch { /* pano izni yok */ }
  }
  return <button type="button" className="icon-btn" aria-label={done ? 'Kopyalandı' : label} onClick={copy}><Icon name={done ? 'check' : 'copy'} size={15} /></button>
}

// E-posta doğrulama kartı. Tekrar gönderme 429 + Retry-After verirse düğme geri sayımla kilitlenir.
function VerifyCard({ profile }) {
  const { token, loadProfile } = useAuth()
  const [busy, setBusy] = useState(false)
  const [checking, setChecking] = useState(false)
  const [msg, setMsg] = useState(null)
  const [until, setUntil] = useState(0)
  const wait = Math.max(0, Math.ceil((until - useNow(500)) / 1000))

  async function resend() {
    setBusy(true); setMsg(null)
    try {
      const res = await api.resendVerification(token)
      if (res?.result === 'ALREADY_VERIFIED') { await loadProfile(); return }
      setMsg({ kind: 'ok', text: `${profile.email} adresine doğrulama e-postası gönderdik. Gelen kutunu kontrol et.` })
    } catch (err) {
      if (err instanceof ApiError && err.status === 429) setUntil(Date.now() + (err.retryAfter || 60) * 1000)
      setMsg({ kind: 'error', text: errorText(err) })
    } finally {
      setBusy(false)
    }
  }

  async function recheck() {
    setChecking(true); setMsg(null)
    const p = await loadProfile()
    setChecking(false)
    if (p && !p.emailVerified) setMsg({ kind: 'info', text: 'E-postan henüz doğrulanmamış görünüyor. Bağlantıya tıkladıktan sonra tekrar dene.' })
  }

  return (
    <section className="card verify" aria-labelledby="ver-h">
      <span className="verify-icon"><Icon name="mail" size={22} /></span>
      <div>
        <h2 id="ver-h">E-posta adresini doğrula</h2>
        <p className="muted">{profile.email} adresine bir doğrulama bağlantısı gönderdik. Bu adresin sana ait olduğunu onaylamak için bağlantıyı aç.</p>
        <div className="verify-actions">
          <button type="button" className="btn btn-solid" onClick={resend} disabled={busy || wait > 0}>
            <Icon name="mail" size={16} />{wait > 0 ? `Tekrar göndermek için ${wait} sn bekle` : busy ? 'Gönderiliyor…' : 'Doğrulama e-postası gönder'}
          </button>
          <button type="button" className="btn btn-line" onClick={recheck} disabled={checking}>
            <Icon name="refresh" size={16} />{checking ? 'Kontrol ediliyor…' : 'Doğruladım'}
          </button>
        </div>
        {msg && <div className="verify-msg"><Alert kind={msg.kind}>{msg.text}</Alert></div>}
      </div>
    </section>
  )
}

function Skeleton() {
  return (
    <div className="wrap account" role="status" aria-label="Hesabın yükleniyor">
      <div className="sk-head"><i className="sk sk-avatar" /><div><i className="sk sk-line" /><i className="sk sk-title" /></div></div>
      <div className="account-grid">
        <div className="col"><i className="sk sk-card" /><i className="sk sk-card sk-tall" /></div>
        <div className="col"><i className="sk sk-card" /><i className="sk sk-card" /></div>
      </div>
    </div>
  )
}

export default function Account() {
  const { expiresAt, ttlMs, logout, profile, profileError, loadProfile } = useAuth()
  const now = useNow(60000)

  if (!profile) {
    return (
      <Layout>
        {profileError ? (
          <div className="wrap account">
            <Alert>{errorText(profileError)}</Alert>
            <button type="button" className="btn btn-solid" onClick={loadProfile}><Icon name="refresh" size={16} />Tekrar dene</button>
          </div>
        ) : <Skeleton />}
      </Layout>
    )
  }

  const rows = [
    ['E-posta', profile.email, <CopyButton key="c" value={profile.email} label="E-postayı kopyala" />],
    ['Telefon', profile.phone],
    ['Doğum tarihi', profile.birthday && longDate.format(new Date(`${profile.birthday}T00:00:00`))],
    ['Üyelik tarihi', longDate.format(new Date(profile.createdAt))],
    ['Hesap no', profile.id, <CopyButton key="c" value={profile.id} label="Hesap numarasını kopyala" />],
  ]

  return (
    <Layout>
      <div className="wrap account">
        <div className="greet">
          <span className="avatar avatar-lg" aria-hidden="true">{initials(profile)}</span>
          <div>
            <p className="muted">{dayName.format(now)}</p>
            <h1>Merhaba, {profile.firstName}</h1>
          </div>
        </div>
        <div className="account-grid">
          <div className="col">
            {!profile.emailVerified && <VerifyCard profile={profile} />}
            <section className="card" aria-labelledby="month-h">
              <div className="card-head"><h2 id="month-h">Bu ay</h2><span className="chip">Yakında</span></div>
              <div className="empty">
                <div className="bars" aria-hidden="true"><i /><i /><i /><i /><i /><i /><span><Icon name="chart" size={18} /></span></div>
                <h3>Henüz işlem yok</h3>
                <p>İşlemler açıldığında bakiyen, gelirin ve giderin burada görünecek.</p>
              </div>
            </section>
            <section className="card" aria-labelledby="info-h">
              <h2 id="info-h">Hesap bilgileri</h2>
              <dl className="profile">
                {rows.map(([k, v, extra]) => (
                  <div key={k}>
                    <dt>{k}</dt>
                    <dd><span className={v ? 'val' : 'muted'}>{v || 'Girilmemiş'}</span>{k === 'E-posta' && profile.emailVerified ? <span className="ok-badge" title="Doğrulandı" role="img" aria-label="E-posta doğrulandı"><Icon name="check" size={15} /></span> : extra}</dd>
                  </div>
                ))}
              </dl>
              <p className="note"><Icon name="info" size={15} />Profil düzenleme yakında geliyor.</p>
            </section>
          </div>
          <div className="col">
            <SessionCard expiresAt={expiresAt} ttlMs={ttlMs} onLogout={() => logout()} />
            <section className="card" aria-labelledby="next-h">
              <div className="card-head"><h2 id="next-h">Sırada ne var</h2><span className="chip">Yakında</span></div>
              <ul className="next">
                {NEXT.map(([i, t, d]) => <li key={t}><span className="nicon"><Icon name={i} size={16} /></span><span><b>{t}</b><small>{d}</small></span></li>)}
              </ul>
            </section>
          </div>
        </div>
      </div>
    </Layout>
  )
}
