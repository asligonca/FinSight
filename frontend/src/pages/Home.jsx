import { useEffect } from 'react'
import { Link } from 'react-router-dom'
import { Icon, Layout, LogoMark } from '../components.jsx'
import '../landing.css'

const CTA = 'Ücretsiz hesap aç'

function useReveal() {
  useEffect(() => {
    const items = document.querySelectorAll('[data-reveal]')
    if (!('IntersectionObserver' in window) || matchMedia('(prefers-reduced-motion: reduce)').matches) {
      items.forEach((el) => el.classList.add('is-in'))
      return undefined
    }
    const io = new IntersectionObserver((entries) => {
      entries.forEach((e) => {
        if (e.isIntersecting) {
          e.target.classList.add('is-in')
          io.unobserve(e.target)
        }
      })
    }, { threshold: 0.18, rootMargin: '0px 0px -6% 0px' })
    items.forEach((el) => io.observe(el))
    return () => io.disconnect()
  }, [])
}

const MONTHS = [['Tem', 62], ['Ağu', 74], ['Eyl', 58], ['Eki', 81], ['Kas', 69], ['Ara', 77]]

const BUDGETS = [
  ['cart', 'Market', '₺4.320', '₺6.000', 72, 'ok'],
  ['car', 'Ulaşım', '₺1.350', '₺3.000', 45, 'ok'],
  ['film', 'Eğlence', '₺1.820', '₺2.000', 91, 'warn'],
]

const TXNS = [
  ['wallet', 'Maaş', 'Gelir', '+₺42.500', 'in'],
  ['cart', 'Market alışverişi', 'Market', '−₺1.284', 'out'],
  ['bolt', 'Elektrik faturası', 'Faturalar', '−₺860', 'out'],
  ['coffee', 'Kahve', 'Yeme içme', '−₺95', 'out'],
]

function Dashboard() {
  return (
    <div className="lp-app" data-ui aria-hidden="true">
      <aside className="lp-app-side">
        <span className="lp-app-brand"><LogoMark size={22} />FinSight</span>
        <nav>
          <span className="is-active"><Icon name="home" size={16} />Özet</span>
          <span><Icon name="list" size={16} />İşlemler</span>
          <span><Icon name="wallet" size={16} />Bütçeler</span>
          <span><Icon name="chart" size={16} />Raporlar</span>
        </nav>
        <span className="lp-app-user"><span className="avatar avatar-xs">D</span>Deniz</span>
      </aside>
      <div className="lp-app-main">
        <div className="lp-app-top">
          <div>
            <small>Aralık 2026</small>
            <b>Aylık özet</b>
          </div>
          <span className="lp-app-add"><Icon name="plus" size={14} />İşlem ekle</span>
        </div>
        <div className="lp-stats">
          <div><small>Gelir</small><b>₺42.500</b><em className="up"><Icon name="arrowUp" size={12} />%4</em></div>
          <div><small>Gider</small><b>₺27.860</b><em className="down"><Icon name="arrowDown" size={12} />%7</em></div>
          <div><small>Kalan</small><b>₺14.640</b><em className="up"><Icon name="arrowUp" size={12} />%12</em></div>
          <div className="lp-stat-forecast"><small>Ocak tahmini</small><b>₺28.900</b><em><Icon name="spark" size={12} />gider</em></div>
        </div>
        <div className="lp-app-grid">
          <div className="lp-panel">
            <div className="lp-panel-h"><b>Aylık giderler</b><small>Son 6 ay + tahmin</small></div>
            <div className="lp-bars">
              {MONTHS.map(([m, h]) => <span key={m} style={{ '--h': `${h}%` }}><i /><small>{m}</small></span>)}
              <span className="is-forecast" style={{ '--h': '80%' }}><i /><small>Oca</small></span>
            </div>
          </div>
          <div className="lp-panel">
            <div className="lp-panel-h"><b>Bütçeler</b><small>Aralık</small></div>
            <ul className="lp-budgets">
              {BUDGETS.map(([icon, name, spent, limit, pct, tone]) => (
                <li key={name} className={`is-${tone}`}>
                  <span className="lp-ico"><Icon name={icon} size={15} /></span>
                  <span className="lp-budget-text"><b>{name}</b><small>{spent} / {limit}</small></span>
                  <span className="lp-meter" style={{ '--p': `${pct}%` }}><i /></span>
                </li>
              ))}
            </ul>
          </div>
          <div className="lp-panel lp-panel-wide">
            <div className="lp-panel-h"><b>Son işlemler</b><small>Bugün ve dün</small></div>
            <ul className="lp-txns">
              {TXNS.map(([icon, name, cat, amount, dir]) => (
                <li key={name}>
                  <span className="lp-ico"><Icon name={icon} size={15} /></span>
                  <span><b>{name}</b><small>{cat}</small></span>
                  <strong className={dir === 'in' ? 'is-in' : undefined}>{amount}</strong>
                </li>
              ))}
            </ul>
          </div>
        </div>
      </div>
    </div>
  )
}

function CategoryMock() {
  const rows = [['cart', 'Market', '%31', 31], ['bolt', 'Faturalar', '%22', 22], ['car', 'Ulaşım', '%14', 14], ['coffee', 'Yeme içme', '%11', 11]]
  return (
    <div className="lp-mini" data-ui aria-hidden="true">
      <div className="lp-donut"><span><b>₺27.860</b><small>Aralık</small></span></div>
      <ul className="lp-cats">
        {rows.map(([icon, name, label, p]) => (
          <li key={name}><span className="lp-ico"><Icon name={icon} size={14} /></span><b>{name}</b><span className="lp-meter" style={{ '--p': `${p * 3}%` }}><i /></span><small>{label}</small></li>
        ))}
      </ul>
    </div>
  )
}

function BudgetMock() {
  return (
    <div className="lp-mini" data-ui aria-hidden="true">
      <ul className="lp-budgets lp-budgets-lg">
        {BUDGETS.map(([icon, name, spent, limit, pct, tone]) => (
          <li key={name} className={`is-${tone}`}>
            <span className="lp-ico"><Icon name={icon} size={15} /></span>
            <span className="lp-budget-text"><b>{name}</b><small>{spent} / {limit}</small></span>
            <span className="lp-meter" style={{ '--p': `${pct}%` }}><i /></span>
          </li>
        ))}
      </ul>
      <p className="lp-alert"><Icon name="info" size={15} />Eğlence bütçenin %91'ini kullandın.</p>
    </div>
  )
}

function ForecastMock() {
  return (
    <div className="lp-mini" data-ui aria-hidden="true">
      <div className="lp-forecast-head"><small>Ocak gider tahmini</small><b>₺28.900</b><em>Aralık'tan %4 fazla</em></div>
      <svg viewBox="0 0 320 120" className="lp-line" preserveAspectRatio="none">
        <defs>
          <linearGradient id="lpFill" x1="0" x2="0" y1="0" y2="1"><stop offset="0" stopColor="#2f5bff" stopOpacity=".22" /><stop offset="1" stopColor="#2f5bff" stopOpacity="0" /></linearGradient>
        </defs>
        <path d="M0 78 L48 60 L96 84 L144 46 L192 66 L240 52 V120 H0Z" fill="url(#lpFill)" />
        <path d="M0 78 L48 60 L96 84 L144 46 L192 66 L240 52" fill="none" stroke="#2f5bff" strokeWidth="3" strokeLinejoin="round" strokeLinecap="round" />
        <path d="M240 52 L320 44" fill="none" stroke="#2f5bff" strokeWidth="3" strokeDasharray="6 7" strokeLinecap="round" />
        <circle cx="320" cy="44" r="6" fill="#fff" stroke="#2f5bff" strokeWidth="3" />
      </svg>
      <div className="lp-line-x"><span>Tem</span><span>Ağu</span><span>Eyl</span><span>Eki</span><span>Kas</span><span>Ara</span><span>Oca</span></div>
    </div>
  )
}

function HealthMock() {
  return (
    <div className="lp-mini lp-health" data-ui aria-hidden="true">
      <div className="lp-ring" style={{ '--p': 78 }}><span><b>78</b><small>/100</small></span></div>
      <ul>
        <li className="is-good"><Icon name="check" size={14} />Gelirinin %34'ünü biriktirdin</li>
        <li className="is-good"><Icon name="check" size={14} />Faturalar geçen aya göre sabit</li>
        <li className="is-warn"><Icon name="info" size={14} />Eğlence harcaması artıyor</li>
      </ul>
    </div>
  )
}

const FEATURES = [
  ['pie', 'Harcama kategorileri', 'Her işlemi kendi kategorilerine ayır. Paranın en çok nereye gittiğini tek grafikte gör.', <CategoryMock key="c" />],
  ['wallet', 'Aylık bütçeler', 'Market, ulaşım, eğlence: her kategoriye bir limit koy. Sınıra yaklaşınca FinSight seni uyarır.', <BudgetMock key="b" />],
  ['trend', 'Gelecek ay tahmini', 'Geçmiş aylarının harcamalarından gelecek ayın giderini tahmin eder, bütçeni ona göre kurarsın.', <ForecastMock key="f" />],
  ['shield', 'Finansal sağlık raporu', 'Birikim oranını, sabit giderlerini ve artan harcamalarını her ay tek bir puanla özetler.', <HealthMock key="h" />],
]

const STEPS = [
  ['Hesabını aç', 'E-postan ve güçlü bir parolayla ya da Google hesabınla bir dakikada kaydol.', 'user'],
  ['Gelir ve giderlerini ekle', 'Maaşını, faturalarını, market alışverişini kaydet; kategorisini sen seç.', 'list'],
  ['Bütçeni ve tahminini gör', 'Aylık bütçeni kur, sınırları takip et, gelecek ayı bugünden planla.', 'chart'],
]

const SECURITY = [
  ['key', 'Banka şifreni istemeyiz', 'FinSight bankana bağlanmaz ve paranı tutmaz. Kayıtlarını sen girersin, kontrol sende kalır.'],
  ['lock', 'Parolan okunamaz şekilde saklanır', 'Parolalar yalnızca tek yönlü özet olarak tutulur. En az 15 karakterlik parolalar zorunludur.'],
  ['refresh', 'Kısa ömürlü oturumlar', 'Erişim anahtarı 5 dakikada yenilenir. Çıkış yaptığında oturum sunucuda da kapanır.'],
  ['mail', 'Doğrulanmış e-posta', 'Her hesap e-posta doğrulamasıyla açılır. Doğrulanmayan hesaplar 7 gün sonra silinir.'],
]

const ROADMAP = [
  ['Hazır', 'is-live', ['E-posta ve Google ile giriş', 'E-posta doğrulama', 'Profil ve hesap yönetimi', 'Hesap silme ve geri alma']],
  ['Sırada', 'is-next', ['Gelir ve gider kaydı', 'Kendi kategorilerin', 'Aylık özet ekranı']],
  ['Planlanan', 'is-later', ['Aylık bütçeler ve uyarılar', 'Gelecek ay tahmini', 'Finansal sağlık raporu']],
]

const FAQ = [
  ['FinSight ücretli mi?', 'Hayır. Hesap açmak ve kullanmak ücretsiz.'],
  ['Bankamı bağlamam gerekiyor mu?', 'Hayır. FinSight banka bilgisi istemez; gelir ve giderlerini kendin eklersin. Bu sayede banka şifren hiçbir yerde saklanmaz.'],
  ['Hangi özellikler şu an kullanılabilir?', 'Hesap açma, e-posta doğrulama, Google ile giriş ve hesap yönetimi hazır. Gelir-gider kaydı sırada; bütçeler, tahmin ve raporlar onu izleyecek. Şimdi kaydolursan yeni özellikler hesabına doğrudan gelir.'],
  ['Verilerim kimle paylaşılıyor?', 'Hiç kimseyle. Verilerin yalnızca senin hesabında durur; reklam ya da üçüncü taraflarla paylaşım yok.'],
  ['Hesabımı silebilir miyim?', 'Evet. Hesap sayfandan silme isteği verirsin; 30 gün içinde fikrini değiştirirsen geri alabilirsin, sonra hesabın kalıcı olarak silinir.'],
]

export default function Home() {
  useReveal()
  return (
    <Layout home>
      <section className="lp-hero" aria-labelledby="hero-h">
        <div className="lp-hero-glow" aria-hidden="true" />
        <div className="wrap lp-hero-copy">
          <p className="lp-badge"><span className="dot dot-ok" aria-hidden="true" />Erken erişim açık · Ücretsiz</p>
          <h1 id="hero-h">Paranın nereye gittiğini gör, gelecek ayı bugünden planla</h1>
          <p className="lp-lead">FinSight gelirini ve giderlerini kategorilere ayırır, aylık bütçeni takip eder ve geçmiş harcamalarından gelecek ayın tahminini çıkarır.</p>
          <div className="lp-actions">
            <Link to="/register" className="btn btn-solid btn-xl">{CTA}<Icon name="arrowRight" size={18} /></Link>
            <a href="#nasil-calisir" className="btn btn-line btn-xl">Nasıl çalışır?</a>
          </div>
          <ul className="lp-ticks">
            <li><Icon name="check" size={15} />Ücretsiz</li>
            <li><Icon name="check" size={15} />Banka şifresi istemez</li>
            <li><Icon name="check" size={15} />Tamamen Türkçe</li>
          </ul>
        </div>
        <div className="wrap lp-hero-stage">
          <Dashboard />
        </div>
      </section>

      <section id="ozellikler" className="lp-section" aria-labelledby="f-h">
        <div className="wrap">
          <header className="lp-head" data-reveal>
            <p className="lp-eyebrow">Özellikler</p>
            <h2 id="f-h">Paranla ilgili bilmen gereken her şey, tek ekranda</h2>
            <p className="lp-sub">Excel tablolarına, not defterlerine ve banka ekstrelerine dağılmış hesapları tek yerde topla.</p>
          </header>
          <ul className="lp-features">
            {FEATURES.map(([icon, title, text, mock]) => (
              <li key={title} className="lp-feature" data-reveal>
                <div className="lp-feature-text">
                  <span className="lp-feature-ico"><Icon name={icon} size={20} /></span>
                  <h3>{title}</h3>
                  <p>{text}</p>
                </div>
                {mock}
              </li>
            ))}
          </ul>
        </div>
      </section>

      <section id="nasil-calisir" className="lp-section lp-section-soft" aria-labelledby="h-h">
        <div className="wrap">
          <header className="lp-head" data-reveal>
            <p className="lp-eyebrow">Nasıl çalışır</p>
            <h2 id="h-h">Üç adımda kontrol sende</h2>
            <p className="lp-sub">Kurulum yok, kart bilgisi yok. Hesabını aç ve ilk ayını planlamaya başla.</p>
          </header>
          <ol className="lp-steps" data-reveal>
            {STEPS.map(([title, text, icon], i) => (
              <li key={title}>
                <span className="lp-step-num">{String(i + 1).padStart(2, '0')}</span>
                <span className="lp-step-ico"><Icon name={icon} size={22} /></span>
                <h3>{title}</h3>
                <p>{text}</p>
              </li>
            ))}
          </ol>
        </div>
      </section>

      <section id="guvenlik" className="lp-section lp-section-dark" aria-labelledby="g-h">
        <div className="wrap lp-security">
          <header className="lp-head" data-reveal>
            <p className="lp-eyebrow">Güvenlik</p>
            <h2 id="g-h">Finansal verin sana ait</h2>
            <p className="lp-sub">Bankana bağlanmıyoruz, paranı tutmuyoruz, verini kimseyle paylaşmıyoruz. Güvenliği en baştan tasarladık.</p>
            <Link to="/register" className="btn btn-solid btn-xl">{CTA}<Icon name="arrowRight" size={18} /></Link>
          </header>
          <ul className="lp-sec-list" data-reveal>
            {SECURITY.map(([icon, title, text]) => (
              <li key={title}>
                <span className="lp-sec-ico"><Icon name={icon} size={20} /></span>
                <div><h3>{title}</h3><p>{text}</p></div>
              </li>
            ))}
          </ul>
        </div>
      </section>

      <section id="yol-haritasi" className="lp-section" aria-labelledby="r-h">
        <div className="wrap">
          <header className="lp-head" data-reveal>
            <p className="lp-eyebrow">Yol haritası</p>
            <h2 id="r-h">FinSight her ay büyüyor</h2>
            <p className="lp-sub">Neyin hazır, neyin yolda olduğunu açıkça yazıyoruz. Şimdi kaydol, yeni özellikler hesabına doğrudan gelsin.</p>
          </header>
          <ol className="lp-roadmap" data-reveal>
            {ROADMAP.map(([stage, tone, items]) => (
              <li key={stage} className={tone}>
                <p className="lp-stage"><span className="dot" aria-hidden="true" />{stage}</p>
                <ul>{items.map((t) => <li key={t}><Icon name={tone === 'is-live' ? 'check' : 'calendar'} size={15} />{t}</li>)}</ul>
              </li>
            ))}
          </ol>
        </div>
      </section>

      <section id="sss" className="lp-section lp-section-soft" aria-labelledby="s-h">
        <div className="wrap lp-faq-wrap">
          <header className="lp-head" data-reveal>
            <p className="lp-eyebrow">SSS</p>
            <h2 id="s-h">Sık sorulan sorular</h2>
            <p className="lp-sub">Aradığın cevap burada yoksa GitHub üzerinden bize yazabilirsin.</p>
          </header>
          <div className="lp-faq" data-reveal>
            {FAQ.map(([q, a], i) => (
              <details key={q} open={i === 0}>
                <summary>{q}<Icon name="plus" size={18} /></summary>
                <p>{a}</p>
              </details>
            ))}
          </div>
        </div>
      </section>

      <section className="lp-section lp-closing" aria-labelledby="c-h">
        <div className="wrap">
          <div className="lp-closing-card" data-reveal>
            <h2 id="c-h">Bu ay paranın kontrolünü eline al</h2>
            <p>Ücretsiz hesabını aç, FinSight büyüdükçe tüm yeni özellikler seninle olsun.</p>
            <div className="lp-actions">
              <Link to="/register" className="btn btn-xl lp-btn-white">{CTA}<Icon name="arrowRight" size={18} /></Link>
              <Link to="/login" className="btn btn-xl lp-btn-ghost">Giriş yap</Link>
            </div>
          </div>
        </div>
      </section>
    </Layout>
  )
}
