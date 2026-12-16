import { Link } from 'react-router-dom'
import { useAuth } from '../auth.jsx'
import { Icon, Layout } from '../components.jsx'
import '../landing.css'
import { MyInsights, MyLedger, useMyData } from './MyHome.jsx'

const CTA = 'Ücretsiz hesap aç'
const OPEN_APP = 'İşlemlerime git'

const BUDGETS = [
  ['cart', 'Market', '₺4.320', '₺6.000', 72, 'ok'],
  ['car', 'Ulaşım', '₺1.350', '₺3.000', 45, 'ok'],
  ['film', 'Eğlence', '₺1.820', '₺2.000', 91, 'warn'],
]


const LEDGER = [
  ['3 Ara', 'Maaş', '+₺42.500', 'in'],
  ['5 Ara', 'Kira', '−₺14.500', 'out'],
  ['8 Ara', 'Market alışverişi', '−₺1.284', 'out'],
  ['11 Ara', 'Elektrik faturası', '−₺860', 'out'],
  ['14 Ara', 'Kahve', '−₺95', 'out'],
]

function Ledger() {
  return (
    <div className="lp-ledger" aria-hidden="true">
      <p className="lp-ledger-title">Aralık 2026</p>
      <ul>
        {LEDGER.map(([date, name, amount, dir], i) => (
          <li key={name} style={{ '--i': i }}>
            <span>{date}</span>
            <b>{name}</b>
            <strong className={dir === 'in' ? 'is-in' : undefined}>{amount}</strong>
          </li>
        ))}
        <li className="is-more" style={{ '--i': LEDGER.length }}><span /><b>23 işlem daha</b><strong>−₺11.121</strong></li>
      </ul>
      <dl>
        <div><dt>Gelir</dt><dd>₺42.500</dd><small>Maaş</small></div>
        <div><dt>Gider</dt><dd>₺27.860</dd></div>
        <div><dt>Kalan</dt><dd>₺14.640</dd></div>
      </dl>
      <p className="lp-ledger-foot">Ocak gider tahmini <b>₺28.900</b></p>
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
  ['Harcama kategorileri', 'Her işlemi kendi kategorilerine ayır. Paranın en çok nereye gittiğini tek grafikte gör.', <CategoryMock key="c" />],
  ['Aylık bütçeler', 'Market, ulaşım, eğlence: her kategoriye bir limit koy. Sınıra yaklaşınca FinSight seni uyarır.', <BudgetMock key="b" />],
  ['Gelecek ay tahmini', 'Geçmiş aylarının harcamalarından gelecek ayın giderini tahmin eder, bütçeni ona göre kurarsın.', <ForecastMock key="f" />],
  ['Finansal sağlık raporu', 'Birikim oranını, sabit giderlerini ve artan harcamalarını her ay tek bir puanla özetler.', <HealthMock key="h" />],
]

const SIGN_UP_STEP = ['Hesabını aç', 'E-postan ve güçlü bir parolayla ya da Google hesabınla bir dakikada kaydol.', 'user']
const SIGNED_IN_STEP = ['Hesabın hazır', 'Giriş yaptın, hesabın kullanıma hazır.', 'user']

const STEPS = [
  ['Gelir ve giderlerini ekle', 'Maaşını, faturalarını, market alışverişini kaydet; kategorisini sen seç.', 'list'],
  ['Bütçeni ve tahminini gör', 'Aylık bütçeni kur, sınırları takip et, gelecek ayı bugünden planla.', 'chart'],
]

const SIGN_UP_NOTE = ' Şimdi kaydolursan yeni özellikler hesabına doğrudan gelir.'

const FAQ = [
  ['FinSight ücretli mi?', 'Hayır. Hesap açmak ve kullanmak ücretsiz.'],
  ['Bankamı bağlamam gerekiyor mu?', 'Hayır. FinSight banka bilgisi istemez; gelir ve giderlerini kendin eklersin. Bu sayede banka şifren hiçbir yerde saklanmaz.'],
  ['Hangi özellikler şu an kullanılabilir?', 'Hesap açma, e-posta doğrulama, Google ile giriş ve hesap yönetiminin yanında gelir-gider kaydı, kategoriler, aylık özet, bütçeler, gelecek ay tahmini ve analiz de hazır. Finansal sağlık puanı sırada.'],
  ['Verilerim kimle paylaşılıyor?', 'Hiç kimseyle. Verilerin yalnızca senin hesabında durur; reklam ya da üçüncü taraflarla paylaşım yok.'],
  ['Hesabımı silebilir miyim?', 'Evet. Hesap sayfandan silme isteği verirsin; 30 gün içinde fikrini değiştirirsen geri alabilirsin, sonra hesabın kalıcı olarak silinir.'],
]

export default function Home() {
  const { token } = useAuth()
  const signedIn = Boolean(token)
  const mine = useMyData(signedIn)
  const steps = [signedIn ? SIGNED_IN_STEP : SIGN_UP_STEP, ...STEPS]
  const faq = FAQ.map(([q, a], i) => (i === 2 && !signedIn ? [q, a + SIGN_UP_NOTE] : [q, a]))
  return (
    <Layout home>
      <section className="lp-hero" aria-labelledby="hero-h">
        <div className="wrap lp-hero-grid">
          <div className="lp-hero-copy">
            <h1 id="hero-h">Paranın nereye gittiğini gör, gelecek ayı bugünden planla</h1>
            <p className="lp-lead">FinSight gelirini ve giderlerini kategorilere ayırır, aylık bütçeni takip eder ve geçmiş harcamalarından gelecek ayın tahminini çıkarır.</p>
            <div className="lp-actions">
              {signedIn
                ? <Link to="/transactions" className="btn btn-solid btn-xl">{OPEN_APP}</Link>
                : <Link to="/register" className="btn btn-solid btn-xl">{CTA}</Link>}
              <a href="#nasil-calisir" className="btn btn-line btn-xl">Nasıl çalışır?</a>
            </div>
            {!signedIn && <p className="lp-assure">Ücretsiz. Banka şifresi istemez. Tamamen Türkçe.</p>}
          </div>
          {signedIn ? <MyLedger data={mine} /> : <Ledger />}
        </div>
      </section>

      <section id="ozellikler" className="lp-section lp-features-sec" aria-labelledby="f-h">
        <div className="wrap lp-split">
          <header className="lp-head">
            <h2 id="f-h">{signedIn ? 'Bu ay, senin rakamlarınla' : 'Paranla ilgili bilmen gereken her şey, tek ekranda'}</h2>
            <p className="lp-sub">{signedIn ? 'Aşağıdaki her şey yalnızca senin işlemlerinden hesaplanır.' : 'Excel tablolarına, not defterlerine ve banka ekstrelerine dağılmış hesapları tek yerde topla.'}</p>
          </header>
          {signedIn ? <MyInsights data={mine} /> : (
            <ul className="lp-features">
              {FEATURES.map(([title, text, mock]) => (
                <li key={title} className="lp-feature">
                  <h3>{title}</h3>
                  <p>{text}</p>
                  {mock}
                </li>
              ))}
            </ul>
          )}
        </div>
      </section>

      <section id="nasil-calisir" className="lp-section lp-steps-sec" aria-labelledby="h-h">
        <div className="wrap">
          <header className="lp-head">
            <h2 id="h-h">Üç adımda kontrol sende</h2>
            <p className="lp-sub">Kurulum yok, kart bilgisi yok. Hesabını aç ve ilk ayını planlamaya başla.</p>
          </header>
          <ol className="lp-steps">
            {steps.map(([title, text], i) => (
              <li key={title}>
                <span className="lp-step-num" aria-hidden="true">{i + 1}</span>
                <h3>{title}</h3>
                <p>{text}</p>
              </li>
            ))}
          </ol>
        </div>
      </section>

      <section id="sss" className="lp-section" aria-labelledby="s-h">
        <div className="wrap lp-split">
          <header className="lp-head">
            <h2 id="s-h">Sık sorulan sorular</h2>
            <p className="lp-sub">Aradığın cevap burada yoksa GitHub üzerinden bize yazabilirsin.</p>
          </header>
          <div className="lp-faq">
            {faq.map(([q, a], i) => (
              <details key={q} open={i === 0}>
                <summary>{q}<Icon name="plus" size={18} /></summary>
                <p>{a}</p>
              </details>
            ))}
          </div>
        </div>
      </section>

      <section className="lp-closing" aria-labelledby="c-h">
        <div className="wrap lp-closing-grid">
          <div>
            <h2 id="c-h">Bu ay paranın kontrolünü eline al</h2>
            <p>{signedIn
              ? 'Bu ayın gelir ve giderlerini kaydet, FinSight büyüdükçe yeni özellikler hesabına doğrudan gelsin.'
              : 'Ücretsiz hesabını aç, FinSight büyüdükçe tüm yeni özellikler seninle olsun.'}</p>
          </div>
          <div className="lp-actions">
            {signedIn ? (
              <>
                <Link to="/transactions" className="btn btn-xl lp-btn-white">{OPEN_APP}</Link>
                <Link to="/account" className="btn btn-xl lp-btn-ghost">Hesabım</Link>
              </>
            ) : (
              <>
                <Link to="/register" className="btn btn-xl lp-btn-white">{CTA}</Link>
                <Link to="/login" className="btn btn-xl lp-btn-ghost">Giriş yap</Link>
              </>
            )}
          </div>
        </div>
      </section>
    </Layout>
  )
}
