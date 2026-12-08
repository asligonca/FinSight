import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../api.js'
import { Header } from '../components.jsx'
import { useI18n } from '../i18n.jsx'

function ApiStatus() {
  const { t } = useI18n()
  const [state, setState] = useState('checking')
  useEffect(() => {
    let live = true
    api.health().then(() => live && setState('up')).catch(() => live && setState('down'))
    return () => { live = false }
  }, [])
  const text = t(`status.${state}`)
  return <p className={`status status-${state}`}><span className="dot" aria-hidden="true" />{text}</p>
}

export default function Home() {
  const { t } = useI18n()
  return (
    <>
      <Header />
      <main>
        <section className="hero wrap">
          <div className="hero-copy">
            <ApiStatus />
            <h1>{t('home.title')}</h1>
            <p className="lead">{t('home.lead')}</p>
            <div className="actions">
              <Link to="/register" className="btn btn-solid btn-lg">{t('nav.create')}</Link>
              <Link to="/login" className="btn btn-line btn-lg">{t('nav.signin')}</Link>
            </div>
          </div>
          <dl className="facts" aria-label={t('home.facts')}>
            <div><dt>{t('home.f1t')}</dt><dd>{t('home.f1d')}</dd></div>
            <div><dt>{t('home.f2t')}</dt><dd>{t('home.f2d')}</dd></div>
            <div><dt>{t('home.f3t')}</dt><dd>{t('home.f3d')}</dd></div>
            <div><dt>{t('home.f4t')}</dt><dd>{t('home.f4d')}</dd></div>
          </dl>
        </section>

        <section className="roadmap wrap" aria-labelledby="road-h">
          <h2 id="road-h">{t('home.road')}</h2>
          <ol className="steps">
            <li><strong>{t('home.r1t')}</strong><span>{t('home.r1d')}</span><em className="tag tag-on">{t('home.r1s')}</em></li>
            <li><strong>{t('home.r2t')}</strong><span>{t('home.r2d')}</span><em className="tag">{t('home.wip')}</em></li>
            <li><strong>{t('home.r3t')}</strong><span>{t('home.r3d')}</span><em className="tag">{t('home.wip')}</em></li>
          </ol>
        </section>
      </main>
      <footer className="footer wrap">{t('home.footer')}</footer>
    </>
  )
}
