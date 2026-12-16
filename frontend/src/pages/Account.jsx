import { useEffect, useRef, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { api, ApiError } from '../api.js'
import { useAuth } from '../auth.jsx'
import { Alert, CategoryBadge, Field, Icon, Layout, initials } from '../components.jsx'
import { currentMonth } from '../dates.js'
import { SESSION_EXPIRED, errorText, translateMessage } from '../errors.js'
import { formatMoney } from '../money.js'

const fmt = (opts) => new Intl.DateTimeFormat('tr-TR', opts)
const longDate = fmt({ dateStyle: 'long' })
const dayName = fmt({ weekday: 'long', day: 'numeric', month: 'long' })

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
  ['wallet', 'Aylık bütçeler', 'Her kategori için harcama limiti.'],
  ['chart', 'Finansal sağlık raporları', 'Aylık trendler ve dağılımlar.'],
]

function CopyButton({ value, label }) {
  const [done, setDone] = useState(false)
  async function copy() {
    try { await navigator.clipboard.writeText(String(value)); setDone(true); setTimeout(() => setDone(false), 1500) } catch {}
  }
  return <button type="button" className="icon-btn" aria-label={done ? 'Kopyalandı' : label} onClick={copy}><Icon name={done ? 'check' : 'copy'} size={15} /></button>
}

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

const pad = (n) => String(n).padStart(2, '0')
const isoDay = (d) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`

function normalizePhone(raw) {
  const v = raw.replace(/[\s\-().]/g, '')
  if (/^0\d{10}$/.test(v)) return `+90${v.slice(1)}`
  if (/^5\d{9}$/.test(v)) return `+90${v}`
  if (/^00\d+$/.test(v)) return `+${v.slice(2)}`
  return v
}

const formFrom = (p) => ({ firstName: p.firstName || '', lastName: p.lastName || '', phone: p.phone || '', birthday: p.birthday || '' })

function ProfileForm({ profile, onDone }) {
  const { updateProfile } = useAuth()
  const [form, setForm] = useState(() => formFrom(profile))
  const [errors, setErrors] = useState({})
  const [error, setError] = useState(null)
  const [busy, setBusy] = useState(false)
  const yesterday = new Date()
  yesterday.setDate(yesterday.getDate() - 1)

  const set = (k) => (e) => {
    setForm({ ...form, [k]: e.target.value })
    if (errors[k]) setErrors({ ...errors, [k]: undefined })
  }

  async function submit(e) {
    e.preventDefault()
    const next = {
      firstName: form.firstName.trim(),
      lastName: form.lastName.trim(),
      phone: normalizePhone(form.phone.trim()),
      birthday: form.birthday,
    }
    const local = {}
    if (!next.firstName) local.firstName = 'Ad zorunlu'
    if (next.phone && !/^\+[1-9]\d{6,14}$/.test(next.phone)) local.phone = 'Telefonu ülke koduyla yaz, örneğin +905551234567'
    if (Object.keys(local).length) { setErrors(local); return }

    const before = formFrom(profile)
    const patch = {}
    for (const k of Object.keys(next)) {
      if (next[k] !== before[k]) patch[k] = k === 'firstName' ? next[k] : next[k] || null
    }
    if (!Object.keys(patch).length) { onDone(null); return }

    setBusy(true); setError(null); setErrors({})
    try {
      await updateProfile(patch)
      onDone('Bilgilerin güncellendi.')
    } catch (err) {
      const fields = Object.fromEntries(Object.entries(err?.fieldErrors || {}).map(([k, v]) => [k, translateMessage([].concat(v)[0])]))
      if (err?.code === 'PHONE_ALREADY_EXISTS') fields.phone = errorText(err)
      if (Object.keys(fields).length) setErrors(fields)
      else setError(err)
      setBusy(false)
    }
  }

  return (
    <form className="profile-form" onSubmit={submit} noValidate>
      {error && <Alert>{errorText(error)}</Alert>}
      <div className="row2">
        <Field id="firstName" label="Ad" autoComplete="given-name" maxLength={100} value={form.firstName} onChange={set('firstName')} error={errors.firstName} autoFocus />
        <Field id="lastName" label="Soyad" autoComplete="family-name" maxLength={100} value={form.lastName} onChange={set('lastName')} error={errors.lastName} aside="İsteğe bağlı" />
      </div>
      <Field id="phone" label="Telefon" type="tel" autoComplete="tel" inputMode="tel" placeholder="+90 555 123 45 67" value={form.phone} onChange={set('phone')} error={errors.phone} aside="İsteğe bağlı" hint="0555 123 45 67 yazarsan Türkiye kodunu biz ekleriz." />
      <Field id="birthday" label="Doğum tarihi" type="date" min="1900-01-01" max={isoDay(yesterday)} value={form.birthday} onChange={set('birthday')} error={errors.birthday} aside="İsteğe bağlı" />
      <p className="hint form-note"><Icon name="info" size={15} />E-posta adresin giriş için kullanılır ve buradan değiştirilemez.</p>
      <div className="form-actions">
        <button type="button" className="btn btn-line" onClick={() => onDone(null)} disabled={busy}>Vazgeç</button>
        <button type="submit" className="btn btn-solid" disabled={busy}>{busy ? 'Kaydediliyor…' : 'Kaydet'}</button>
      </div>
    </form>
  )
}

function ProfileCard({ profile }) {
  const [editing, setEditing] = useState(false)
  const [saved, setSaved] = useState('')
  const editBtn = useRef(null)

  useEffect(() => {
    if (!saved) return
    const t = setTimeout(() => setSaved(''), 4000)
    return () => clearTimeout(t)
  }, [saved])

  function done(message) {
    setEditing(false)
    setSaved(message || '')
    requestAnimationFrame(() => editBtn.current?.focus())
  }

  const rows = [
    ['Ad soyad', [profile.firstName, profile.lastName].filter(Boolean).join(' ')],
    ['E-posta', profile.email, <CopyButton key="c" value={profile.email} label="E-postayı kopyala" />],
    ['Telefon', profile.phone],
    ['Doğum tarihi', profile.birthday && longDate.format(new Date(`${profile.birthday}T00:00:00`))],
    ['Üyelik tarihi', longDate.format(new Date(profile.createdAt))],
    ['Hesap no', profile.id, <CopyButton key="c" value={profile.id} label="Hesap numarasını kopyala" />],
  ]

  return (
    <section className="card" aria-labelledby="info-h">
      <div className="card-head">
        <h2 id="info-h">{editing ? 'Bilgilerini düzenle' : 'Hesap bilgileri'}</h2>
        {!editing && <button ref={editBtn} type="button" className="btn btn-line btn-sm" onClick={() => { setSaved(''); setEditing(true) }}><Icon name="pencil" size={15} />Düzenle</button>}
      </div>
      {editing ? <ProfileForm profile={profile} onDone={done} /> : (
        <>
          {saved && <div className="saved-msg"><Alert kind="ok">{saved}</Alert></div>}
          <dl className="profile">
            {rows.map(([k, v, extra]) => (
              <div key={k}>
                <dt>{k}</dt>
                <dd><span className={v ? 'val' : 'muted'}>{v || 'Girilmemiş'}</span>{k === 'E-posta' && profile.emailVerified ? <span className="ok-badge" title="Doğrulandı" role="img" aria-label="E-posta doğrulandı"><Icon name="check" size={15} /></span> : extra}</dd>
              </div>
            ))}
          </dl>
        </>
      )}
    </section>
  )
}

const shareFormat = new Intl.NumberFormat('tr-TR', { minimumFractionDigits: 1, maximumFractionDigits: 1 })

function MonthStat({ label, value }) {
  const negative = Number(value) < 0
  return (
    <div className="month-stat">
      <span className="stat-label">{label}</span>
      <strong className={negative ? 'neg' : undefined}>{negative ? `−${formatMoney(Math.abs(Number(value)))}` : formatMoney(value)}</strong>
    </div>
  )
}

function MonthCard() {
  const { token, logout } = useAuth()
  const navigate = useNavigate()
  const [summary, setSummary] = useState(null)
  const [error, setError] = useState(null)
  const [reload, setReload] = useState(0)

  useEffect(() => {
    let live = true
    setError(null)
    api.monthlySummary(token, currentMonth())
      .then((s) => { if (live) setSummary(s) })
      .catch((err) => {
        if (!live) return
        if (err?.status === 401) { logout(SESSION_EXPIRED); return }
        setError(err)
      })
    return () => { live = false }
  }, [token, logout, reload])

  const top = summary ? summary.byCategory.filter((c) => c.type === 'EXPENSE').slice(0, 3) : []

  let body
  if (error) {
    body = (
      <div className="month-state">
        <Alert>Bu ayın özeti yüklenemedi.</Alert>
        <button type="button" className="btn btn-line btn-sm" onClick={() => setReload((n) => n + 1)}><Icon name="refresh" size={15} />Tekrar dene</button>
      </div>
    )
  } else if (!summary) {
    body = (
      <div className="month-skeleton" role="status" aria-label="Bu ayın özeti yükleniyor">
        <i className="sk sk-row" /><i className="sk sk-row" />
      </div>
    )
  } else if (summary.transactionCount === 0) {
    body = (
      <div className="empty month-empty">
        <div className="bars" aria-hidden="true"><i /><i /><i /><i /><i /><i /><span><Icon name="chart" size={18} /></span></div>
        <h3>Henüz işlem yok</h3>
        <p>İşlem eklediğinde bakiyen, gelirin ve giderin burada görünecek.</p>
        <button type="button" className="btn btn-solid" onClick={() => navigate('/transactions?new=1')}><Icon name="plus" size={16} />İlk işlemini ekle</button>
      </div>
    )
  } else {
    body = (
      <>
        <div className="month-stats">
          <MonthStat label="Gelir" value={summary.income} />
          <MonthStat label="Gider" value={summary.expense} />
          <MonthStat label="Kalan" value={summary.balance} />
        </div>
        {top.length > 0 && (
          <div className="month-top">
            <h3 id="top-h">En çok harcanan</h3>
            <ul aria-labelledby="top-h">
              {top.map((c) => (
                <li key={c.categoryId}>
                  <CategoryBadge icon={c.icon} color={c.color} size={32} />
                  <span className="month-top-name">{c.name}</span>
                  <span className="month-top-amount"><b>{formatMoney(c.total)}</b><small>%{shareFormat.format(Number(c.share))}</small></span>
                </li>
              ))}
            </ul>
          </div>
        )}
        <Link to="/transactions" className="btn btn-line btn-block">Tüm işlemler<Icon name="arrowRight" size={16} /></Link>
      </>
    )
  }

  return (
    <section className="card" aria-labelledby="month-h" aria-busy={!summary && !error}>
      <div className="card-head"><h2 id="month-h">Bu ay</h2></div>
      {body}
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
            <MonthCard />
            <ProfileCard profile={profile} />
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
