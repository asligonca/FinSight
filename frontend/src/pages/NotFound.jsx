import { Link } from 'react-router-dom'
import { Layout } from '../components.jsx'

export default function NotFound() {
  return (
    <Layout>
      <section className="wrap notfound">
        <p className="code">404</p>
        <h1>Sayfa bulunamadı</h1>
        <p className="muted">Aradığın sayfa taşınmış ya da hiç var olmamış olabilir.</p>
        <Link to="/" className="btn btn-solid btn-lg">Ana sayfaya dön</Link>
      </section>
    </Layout>
  )
}
