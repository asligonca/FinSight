// Yakalanan ham MIME mesajını çözer: konu (RFC 2047), HTML gövdesi (quoted-printable/base64).
import { expect } from '@playwright/test'
import { sinkUrl } from './env.mjs'

function decodeQuotedPrintable(s) {
  const bytes = []
  const text = s.replace(/=\r?\n/g, '')
  for (let i = 0; i < text.length; i++) {
    if (text[i] === '=' && /^[0-9A-F]{2}$/i.test(text.slice(i + 1, i + 3))) {
      bytes.push(parseInt(text.slice(i + 1, i + 3), 16))
      i += 2
    } else {
      bytes.push(...Buffer.from(text[i], 'utf8'))
    }
  }
  return Buffer.from(bytes).toString('utf8')
}

function decodeWords(value) {
  // RFC 2047: iki kodlanmış kelime arasındaki boşluk yok sayılır, düz metinle aradaki boşluk kalır.
  return value.replace(/(\?=)\s+(?==\?)/g, '$1').replace(/=\?([^?]+)\?([BbQq])\?([^?]*)\?=/g, (_, _cs, enc, data) =>
    enc.toUpperCase() === 'B'
      ? Buffer.from(data, 'base64').toString('utf8')
      : decodeQuotedPrintable(data.replace(/_/g, ' ')))
}

function header(raw, name) {
  const head = raw.split(/\r\n\r\n/)[0].replace(/\r\n[ \t]+/g, ' ')
  const m = head.match(new RegExp(`^${name}:\\s*(.*)$`, 'im'))
  return m ? decodeWords(m[1]) : null
}

function htmlBody(raw) {
  const parts = raw.split(/\r\n\r\n/)
  const head = parts[0]
  let body = parts.slice(1).join('\r\n\r\n')
  // MimeKit tek parçalı text/html gönderir; çok parçalıysa html parçasını bul.
  const boundary = head.replace(/\r\n[ \t]+/g, ' ').match(/boundary="?([^";]+)"?/i)?.[1]
  let partHead = head
  if (boundary) {
    const part = body.split(`--${boundary}`).find((p) => /content-type:\s*text\/html/i.test(p))
    ;[partHead, ...body] = part.replace(/^\r\n/, '').split(/\r\n\r\n/)
    body = body.join('\r\n\r\n')
  }
  const enc = partHead.match(/content-transfer-encoding:\s*(\S+)/i)?.[1]?.toLowerCase()
  if (enc === 'base64') return Buffer.from(body.replace(/\s+/g, ''), 'base64').toString('utf8')
  if (enc === 'quoted-printable') return decodeQuotedPrintable(body)
  return body
}

export async function clearMail() {
  await fetch(`${sinkUrl}/messages`, { method: 'DELETE' })
}

export async function waitForMail(to, { count = 1 } = {}) {
  let list = []
  await expect.poll(async () => {
    list = await (await fetch(`${sinkUrl}/messages?to=${encodeURIComponent(to)}`)).json()
    return list.length
  }, { message: `${to} adresine mail bekleniyor`, timeout: 15_000 }).toBeGreaterThanOrEqual(count)
  return list.map((m) => ({
    to: m.to,
    from: header(m.raw, 'From'),
    subject: header(m.raw, 'Subject'),
    html: htmlBody(m.raw),
  }))
}

export function verificationLink(mail) {
  const m = mail.html.match(/href="([^"]*\/api\/auth\/verify-email\?token=[^"]+)"/)
  if (!m) throw new Error('Mailde doğrulama linki yok')
  return m[1].replace(/&amp;/g, '&')
}
