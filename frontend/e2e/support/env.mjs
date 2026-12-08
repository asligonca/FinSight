// Tüm E2E ayarları tek yerde. Sır değil: yalnız yerel test DB'si ve testte üretilen anahtar.
import crypto from 'node:crypto'

export const ports = {
  api: Number(process.env.E2E_API_PORT || 18090),
  web: Number(process.env.E2E_WEB_PORT || 15190),
  smtp: Number(process.env.E2E_SMTP_PORT || 12590),
  sinkHttp: Number(process.env.E2E_SINK_HTTP_PORT || 12591),
}

export const pg = {
  host: process.env.E2E_PG_HOST || 'localhost',
  port: Number(process.env.E2E_PG_PORT || 5432),
  user: process.env.E2E_PG_USER || 'postgres',
  password: process.env.E2E_PG_PASSWORD || 'postgres',
  database: process.env.E2E_PG_DATABASE || 'finsight_e2e',
}

// Her çalıştırmada rastgele; uygulama >= 32 bayt Base64 ister.
export const jwtSecret = process.env.E2E_JWT_SECRET || crypto.randomBytes(48).toString('base64')

export const webUrl = `http://localhost:${ports.web}`
export const apiUrl = `http://localhost:${ports.api}`
export const sinkUrl = `http://127.0.0.1:${ports.sinkHttp}`
