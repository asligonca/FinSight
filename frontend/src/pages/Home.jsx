import { Link } from 'react-router-dom'
import { Icon, Layout } from '../components.jsx'

const TXNS = [
  ['Maaş', 'Bugün', '+₺42.500', 'wallet', 'green'],
  ['Market alışverişi', 'Bugün', '−₺1.284', 'cart', 'orange'],
  ['Kahve', 'Dün', '−₺95', 'coffee', 'brown'],
  ['Elektrik faturası', 'Dün', '−₺860', 'bolt', 'yellow'],
]

// Saf CSS/SVG telefon maketi; tutarlar temsilîdir.
function Phone() {
  return (
    <div className="phone-wrap" aria-hidden="true">
      <div className="float float-l"><span className="fi fi-green"><Icon name="check" size={16} /></span><span><small>Finansal sağlık</small><b>İyi</b></span></div>
      <div className="phone">
        <div className="notch" />
        <div className="screen">
          <p className="clock">9:41</p>
          <div className="hello"><b>Merhaba, Deniz</b><span className="avatar avatar-xs">D</span></div>
          <div className="balance">
            <small>Bu ayki bakiye</small>
            <b>₺14.640</b>
            <svg viewBox="0 0 200 50" className="spark" preserveAspectRatio="none"><path d="M0 40 L30 30 L60 36 L95 22 L130 28 L165 12 L200 18 V50 H0Z" fill="rgba(255,255,255,.22)" /><path d="M0 40 L30 30 L60 36 L95 22 L130 28 L165 12 L200 18" fill="none" stroke="#fff" strokeWidth="1.6" strokeLinejoin="round" /></svg>
            <div className="flows"><span><Icon name="arrowUp" size={13} />₺42.500</span><span><Icon name="arrowDown" size={13} />₺27.860</span></div>
          </div>
          <h3>Son işlemler</h3>
          <ul>
            {TXNS.map(([n, d, a, i, c]) => (
              <li key={n}><span className={`ticon ti-${c}`}><Icon name={i} size={16} /></span><span><b>{n}</b><small>{d}</small></span><strong className={a.startsWith('+') ? 'pos' : ''}>{a}</strong></li>
            ))}
          </ul>
          <div className="tabbar"><Icon name="home" /><Icon name="list" /><span className="fab"><Icon name="plus" size={20} /></span><Icon name="chart" /><Icon name="user" /></div>
        </div>
      </div>
      <div className="float float-r"><span className="fi fi-orange"><Icon name="cart" size={16} /></span><span><small>Market</small><b>₺1.716 kaldı</b></span></div>
    </div>
  )
}

const FEATURES = [
  ['user', 'Hesap ve giriş', 'Kayıt ol, e-postanı doğrula, giriş yap ve profilini gör.', 'Hazır'],
  ['list', 'Gelir ve giderler', 'İşlemlerini kendi kategorilerinle kaydet.', 'Yakında'],
  ['wallet', 'Aylık bütçeler', 'Her kategori için harcama limiti belirle.', 'Yakında'],
  ['chart', 'Finansal sağlık raporları', 'Aylık trendleri ve dağılımı gör.', 'Yakında'],
]

const STEPS = [
  ['Hesabını oluştur', 'Ad, e-posta ve en az 15 karakterlik bir parolayla dakikalar içinde kayıt ol.', 'Hazır'],
  ['E-postanı doğrula', 'Gelen kutuna bir bağlantı gelir; adresin sana ait olduğunu onaylarsın.', 'Hazır'],
  ['İşlemlerini kaydet', 'Gelir ve giderlerini ekleyip bütçeni planlarsın.', 'Yakında'],
]

const SECURITY = [
  ['Parola uzunluğu', '15 ile 72 karakter arası. Parolan yalnızca özet olarak saklanır.'],
  ['Oturum süresi', 'Oturum kısa ömürlüdür (varsayılan 5 dakika). Süre dolunca kendiliğinden kapanır.'],
  ['Doğrulama bağlantıları', 'Özet olarak saklanır ve tek kullanımlıktır.'],
  ['Hatalı giriş', 'Yanlış e-posta ve yanlış parola aynı cevabı alır; kimse hesap varlığını yoklayamaz.'],
]

const FAQ = [
  ['FinSight ücretsiz mi?', 'Evet. FinSight öğrenme odaklı bir portföy projesidir; hesap açmak ücretsizdir.'],
  ['Paramı tutuyor musunuz?', 'Hayır. FinSight banka ya da ödeme kuruluşu değildir ve paranı tutmaz. Sitedeki örnek tutarlar temsilidir.'],
  ['Gelir-gider ve bütçe özellikleri hazır mı?', 'Henüz değil. Şu an hesap, giriş ve e-posta doğrulama çalışıyor; işlemler, bütçeler ve raporlar yolda.'],
  ['Bankamı bağlayabilir miyim?', 'Hayır, şu an banka bağlantısı yok.'],
  ['Neden e-posta doğrulaması var?', 'Adresin sana ait olduğunu doğrulamak için. Hesap sayfandan doğrulama e-postasını yeniden isteyebilirsin.'],
]

const Tag = ({ t }) => <em className={`tag ${t === 'Hazır' ? 'tag-on' : ''}`}>{t}</em>

export default function Home() {
  return (
    <Layout>
      <section className="hero">
        <div className="wrap hero-grid">
          <div className="hero-copy">
            <p className="newpill"><b>Yeni</b>Hesaplar açıldı. Bütçeler yolda.</p>
            <h1>Tüm paranı FinSight ile yönet!</h1>
            <p className="lead">Gelir ve giderlerini kategorilere ayır, aylık bütçeni planla ve finansal sağlığını zaman içinde takip et. Ücretsiz hesabını dakikalar içinde aç.</p>
            <div className="actions">
              <Link to="/register" className="btn btn-solid btn-xl">Ücretsiz hesap aç<Icon name="arrowRight" size={18} /></Link>
              <Link to="/login" className="btn btn-line btn-xl">Giriş yap</Link>
            </div>
            <ul className="ticks">
              <li><Icon name="check" size={15} />Ücretsiz hesap</li>
              <li><Icon name="check" size={15} />Paranı tutmaz</li>
              <li><Icon name="check" size={15} />Güvenlik öncelikli API</li>
            </ul>
          </div>
          <Phone />
        </div>
      </section>

      <section id="ozellikler" className="section wrap" aria-labelledby="f-h">
        <h2 id="f-h">Özellikler</h2>
        <p className="section-lead">Önce hesaplar, sonra paranın hareketi. Hazır olanlar ve yolda olanlar açıkça işaretli.</p>
        <ul className="cards4">
          {FEATURES.map(([i, t, d, s]) => <li key={t} className="card"><span className="nicon"><Icon name={i} size={18} /></span><h3>{t}</h3><p>{d}</p><Tag t={s} /></li>)}
        </ul>
      </section>

      <section id="nasil-calisir" className="section wrap" aria-labelledby="h-h">
        <h2 id="h-h">Nasıl çalışır</h2>
        <ol className="steps">
          {STEPS.map(([t, d, s], i) => <li key={t} className="card"><span className="num">{i + 1}</span><h3>{t}</h3><p>{d}</p><Tag t={s} /></li>)}
        </ol>
      </section>

      <section id="guvenlik" className="section wrap" aria-labelledby="g-h">
        <h2 id="g-h">Güvenlik</h2>
        <p className="section-lead">Hesaplar özenle yapıldı. Bunlar bugün çalışan davranışlar.</p>
        <dl className="facts">
          {SECURITY.map(([t, d]) => <div key={t} className="card"><dt>{t}</dt><dd>{d}</dd></div>)}
        </dl>
      </section>

      <section id="sss" className="section wrap" aria-labelledby="s-h">
        <h2 id="s-h">Sık sorulan sorular</h2>
        <div className="faq">
          {FAQ.map(([q, a]) => <details key={q}><summary>{q}</summary><p>{a}</p></details>)}
        </div>
      </section>
    </Layout>
  )
}
