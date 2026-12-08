// Her koşuda boş bir E2E veritabanı: backend açılışta migration'ları kendisi uygular.
// Geliştiricinin `finsight` veritabanına asla dokunulmaz.
import { execFileSync } from 'node:child_process'
import { pg } from './env.mjs'

export function recreateDatabase() {
  if (!/^finsight_e2e[a-z0-9_]*$/.test(pg.database)) {
    throw new Error(`E2E veritabanı adı finsight_e2e ile başlamalı: ${pg.database}`)
  }
  const env = { ...process.env, PGPASSWORD: pg.password }
  const psql = (sql) => execFileSync('psql', ['-h', pg.host, '-p', String(pg.port), '-U', pg.user, '-d', 'postgres', '-v', 'ON_ERROR_STOP=1', '-q', '-c', sql], { env, stdio: 'pipe' })
  psql(`DROP DATABASE IF EXISTS ${pg.database} WITH (FORCE)`)
  psql(`CREATE DATABASE ${pg.database}`)
}
