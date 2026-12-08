import { Link } from 'react-router-dom'
import { Icon, Layout, LogoMark } from '../components.jsx'

const MAIN_ACTION = 'Ücretsiz hesap aç'

// ---------- Ürün arayüzü parçaları: hesap sayfasındaki gerçek bileşenlerin küçük, tıklanmaz kopyaları ----------

function AppWindow() {
  return (
    <div className="appwin" data-ui aria-hidden="true">
      <div className="appwin-bar"><i /><i /><i /></div>
      <div className="appwin-body">
        <div className="appwin-greet">
          <span className="avatar avatar-lg">D</span>
          <b>Merhaba, Deniz</b>
        </div>
        <div className="tile verify">
          <span className="verify-icon"><Icon name="mail" size={22} /></span>
          <div>
            <h3>E-posta adresini doğrula</h3>
            <p className="muted">Adresine bir doğrulama bağlantısı gönderdik.</p>
            <div className="verify-actions">
              <span className="btn btn-solid">Doğrulama e-postası gönder</span>
              <span className="btn btn-line">Doğruladım</span>
            </div>
          </div>
        </div>
        <div className="appwin-pair">
          <div className="tile">
            <h3>Hesap bilgileri</h3>
            <dl className="profile">
              <div><dt>E-posta</dt><dd><span className="val">deniz@gmail.com</span></dd></div>
              <div><dt>Telefon</dt><dd className="muted">Girilmemiş</dd></div>
              <div><dt>Üyelik</dt><dd><span className="val">Aralık 2026</span></dd></div>
            </dl>
          </div>
          <div className="tile">
            <h3>Bu ay</h3>
            <div className="empty">
              <div className="bars"><i /><i /><i /><i /><i /><i /><span><Icon name="chart" size={20} /></span></div>
              <h3>Henüz işlem yok</h3>
            </div>
          </div>
        </div>
      </div>
    </div>
  )
}

function FormFragment({ fields, action }) {
  return (
    <div className="frag" aria-hidden="true">
      {fields.map(([label, value]) => (
        <div key={label} className="frag-field"><span>{label}</span><span className="frag-input">{value}</span></div>
      ))}
      <span className="btn btn-solid frag-btn">{action}</span>
    </div>
  )
}

function MailFragment() {
  return (
    <div className="frag frag-mail" aria-hidden="true">
      <LogoMark size={26} />
      <b>FinSight'a hoş geldin</b>
      <span className="frag-line" />
      <span className="frag-line short" />
      <span className="btn btn-solid frag-btn">E-posta adresimi doğrula</span>
    </div>
  )
}

function SoonFragment({ icon }) {
  return (
    <div className="frag frag-soon" aria-hidden="true">
      <div className="bars"><i /><i /><i /><i /><i /><i /><span><Icon name={icon} size={20} /></span></div>
    </div>
  )
}

// ---------- İçerik ----------

const FEATURES = [
  ['user', 'Hesap açar, girişi korur', 'E-posta doğrulamalı kayıt ve parolayla giriş.', 'Hazır', <FormFragment key="f" fields={[['E-posta', 'deniz@gmail.com'], ['Parola', '••••••••••••••••']]} action="Giriş yap" />],
  ['list', 'Gelir ve giderleri kaydeder', 'İşlemlerini kendi kategorilerinle girersin.', 'Yakında', <SoonFragment key="s1" icon="list" />],
  ['wallet', 'Aylık bütçe belirler', 'Her kategori için harcama limiti koyarsın.', 'Yakında', <SoonFragment key="s2" icon="wallet" />],
  ['chart', 'Sağlık raporu çıkarır', 'Aylık trendleri ve harcama dağılımını görürsün.', 'Yakında', <SoonFragment key="s3" icon="chart" />],
]

const STEPS = [
  ['Hesabını oluştur', 'Ad, e-posta ve en az 15 karakterlik bir parolayla kayıt olursun.', 'Hazır', <FormFragment key="a" fields={[['Ad', 'Deniz'], ['E-posta', 'deniz@gmail.com']]} action="Hesap oluştur" />],
  ['E-postanı doğrula', 'Gelen kutundaki bağlantıyla adresinin sana ait olduğunu onaylarsın.', 'Hazır', <MailFragment key="b" />],
  ['İşlemlerini kaydet', 'Gelir ve giderlerini ekleyip aylık bütçeni planlarsın.', 'Yakında', <SoonFragment key="c" icon="list" />],
]

const SECURITY = [
  ['Parola', '15 ile 72 karakter arası. Parolan yalnızca özet olarak saklanır.'],
  ['Oturum', 'Erişim anahtarı 5 dakika geçerlidir ve sessizce yenilenir. Çıkış yapınca oturum sunucuda da kapanır.'],
  ['Doğrulama bağlantısı', 'Özet olarak saklanır, tek kullanımlıktır ve 24 saat geçerlidir.'],
  ['Giriş ve kayıt', 'Yanlış parola ile olmayan e-posta aynı cevabı alır. Kayıt da bir adresin var olup olmadığını söylemez.'],
]

const FAQ = [
  ['FinSight ücretsiz mi?', 'Evet. FinSight öğrenme odaklı bir portföy projesidir; hesap açmak ücretsizdir.'],
  ['Paramı tutuyor musunuz?', 'Hayır. FinSight banka ya da ödeme kuruluşu değildir ve paranı tutmaz.'],
  ['Gelir-gider ve bütçe özellikleri hazır mı?', 'Henüz değil. Şu an hesap, giriş ve e-posta doğrulama çalışıyor; işlemler, bütçeler ve raporlar yolda.'],
  ['Bankamı bağlayabilir miyim?', 'Hayır, şu an banka bağlantısı yok.'],
  ['Neden e-posta doğrulaması var?', 'Adresin sana ait olduğunu doğrulamak için. Doğrulama e-postasını hesap sayfandan yeniden isteyebilirsin.'],
]

const Tag = ({ t }) => <em className={`tag ${t === 'Hazır' ? 'tag-on' : ''}`}>{t}</em>

function SecurityFlow() {
  return (
    <div className="flow" data-ui aria-hidden="true">
      <div className="flow-node"><span className="nicon"><Icon name="window" size={20} /></span><b>Tarayıcı</b></div>
      <div className="flow-edge"><span className="chip">Erişim anahtarı · 5 dk</span><i /></div>
      <div className="flow-node"><span className="nicon"><Icon name="server" size={20} /></span><b>API</b></div>
      <div className="flow-edge"><span className="chip">Parola özeti</span><i /></div>
      <div className="flow-node"><span className="nicon"><Icon name="database" size={20} /></span><b>PostgreSQL</b></div>
      <div className="flow-cookie"><span className="nicon"><Icon name="lock" size={18} /></span><span><b>Yenileme çerezi</b><small>Yalnızca HTTP, tarayıcı betikleri okuyamaz</small></span></div>
    </div>
  )
}

export default function Home() {
  return (
    <Layout home>
      <section className="hero" data-enter aria-labelledby="hero-h">
        <div className="wrap">
          <div className="hero-text">
            <div className="hero-copy">
            <p className="kicker"><span className="dot dot-ok" aria-hidden="true" />Hesaplar açık, bütçeler yolda</p>
            <h1 id="hero-h">Gelir ve gider takibi için ücretsiz finans uygulaması</h1>
            <p className="lead">Gelir ve giderlerini kategorilere ayır, aylık bütçeni planla. Hesap açmak ücretsiz; kayıt, giriş ve e-posta doğrulama bugün çalışıyor.</p>
            <div className="actions">
              <Link to="/register" className="btn btn-solid btn-xl">{MAIN_ACTION}<Icon name="arrowRight" size={18} /></Link>
              <a href="#ozellikler" className="btn btn-line btn-xl">Özellikleri gör</a>
            </div>
            <ul className="ticks">
              <li><Icon name="check" size={15} />Hesap ücreti 0 ₺</li>
              <li><Icon name="check" size={15} />Paranı tutmaz</li>
              <li><Icon name="check" size={15} />En az 15 karakter parola</li>
            </ul>
            </div>
            <div className="hero-stage"><AppWindow /></div>
          </div>
        </div>
      </section>

      <section id="ozellikler" className="section" aria-labelledby="f-h">
        <div className="wrap">
          <div className="head">
            <h2 id="f-h">FinSight özellikleri</h2>
            <p className="section-lead">Hesap ve giriş bugün çalışıyor. İşlemler, bütçeler ve raporlar yolda.</p>
          </div>
          <ul className="cards4">
            {FEATURES.map(([, t, d, s, vis]) => (
              <li key={t} className="card">
                <div className="vis" data-ui>{vis}</div>
                <h3>{t}</h3>
                <p>{d}</p>
                <Tag t={s} />
              </li>
            ))}
          </ul>
        </div>
      </section>

      <section id="nasil-calisir" className="section ground-white" aria-labelledby="h-h">
        <div className="wrap">
          <div className="head">
            <h2 id="h-h">Hesap açma adımları</h2>
            <p className="section-lead">Üç adımda hesabın hazır; sonrası yolda.</p>
          </div>
          <ol className="steps">
            {STEPS.map(([t, d, s, vis], i) => (
              <li key={t} className="card">
                <div className="vis" data-ui>{vis}</div>
                <h3><span className="num">{i + 1}</span>{t}</h3>
                <p>{d}</p>
                <Tag t={s} />
              </li>
            ))}
          </ol>
        </div>
      </section>

      <section id="guvenlik" className="section" aria-labelledby="g-h">
        <div className="wrap split">
          <div>
            <h2 id="g-h">Hesap güvenliği</h2>
            <dl className="facts">
              {SECURITY.map(([t, d]) => <div key={t}><dt>{t}</dt><dd>{d}</dd></div>)}
            </dl>
          </div>
          <SecurityFlow />
        </div>
      </section>

      <section id="sss" className="section ground-white" aria-labelledby="s-h">
        <div className="wrap split">
          <div className="faq-side">
            <h2 id="s-h">Sık sorulan sorular</h2>
            <div className="faq-panel" data-ui aria-hidden="true">
              <span className="faq-mark"><Icon name="help" size={44} /></span>
              <b>Aklına takılan başka bir şey mi var?</b>
              <span className="muted">Hesap sayfandan e-posta doğrulamasını yeniden isteyebilir, kaynak kodu GitHub'da inceleyebilirsin.</span>
            </div>
          </div>
          <dl className="faq">
            {FAQ.map(([q, a]) => <div key={q}><dt>{q}</dt><dd>{a}</dd></div>)}
          </dl>
        </div>
      </section>
    </Layout>
  )
}
