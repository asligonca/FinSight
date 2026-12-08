// Backend'i E2E için başlatır: önce boş veritabanı, sonra `dotnet run`.
// Playwright webServer'ı globalSetup'tan ÖNCE başlattığı için DB burada hazırlanır.
import { spawn } from 'node:child_process'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { recreateDatabase } from './global-setup.mjs'
import { jwtSecret, pg, ports, webUrl } from './env.mjs'

recreateDatabase()

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../..')
const child = spawn('dotnet', ['run', '--project', path.join(repoRoot, 'src/FinSight.Api'), '--no-launch-profile'], {
  cwd: repoRoot,
  stdio: 'inherit',
  env: {
    ...process.env,
    DOTNET_ENVIRONMENT: 'Production',
    SERVER_PORT: String(ports.api),
    DB_URL: `jdbc:postgresql://${pg.host}:${pg.port}/${pg.database}`,
    DB_USERNAME: pg.user,
    DB_PASSWORD: pg.password,
    JWT_SECRET: jwtSecret,
    FINSIGHT_SCHEMA_VALIDATE: 'true',
    MAIL_HOST: '127.0.0.1',
    MAIL_PORT: String(ports.smtp),
    MAIL_SMTP_AUTH: 'false',
    MAIL_SMTP_STARTTLS: 'false',
    MAIL_FROM: 'no-reply@finsight.local',
    MAIL_FROM_NAME: 'FinSight',
    // Doğrulama linki frontend'in /api vekili üzerinden açılsın (gerçek kullanımdaki gibi)
    APP_BASE_URL: webUrl,
    REFRESH_COOKIE_SECURE: 'false',
    GOOGLE_CLIENT_ID: '',
  },
})
const stop = () => child.kill('SIGTERM')
process.on('SIGTERM', stop)
process.on('SIGINT', stop)
child.on('exit', (code) => process.exit(code ?? 0))
