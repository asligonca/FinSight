// E2E testleri için gerçek SMTP yakalayıcı: backend maili gerçekten SMTP ile gönderir,
// biz dışarıya hiçbir şey iletmeden saklarız. Testler HTTP üzerinden okur/temizler.
import net from 'node:net'
import http from 'node:http'

const smtpPort = Number(process.env.E2E_SMTP_PORT || 12590)
const httpPort = Number(process.env.E2E_SINK_HTTP_PORT || 12591)
let messages = []

net.createServer((socket) => {
  socket.setEncoding('utf8')
  let buffer = ''
  let inData = false
  let envelope = { from: null, to: [] }
  const reply = (line) => socket.write(line + '\r\n')
  reply('220 finsight-e2e-sink ESMTP')

  socket.on('data', (chunk) => {
    buffer += chunk
    while (true) {
      if (inData) {
        const end = buffer.indexOf('\r\n.\r\n')
        if (end < 0) return
        const raw = buffer.slice(0, end).replace(/\r\n\.\./g, '\r\n.')
        buffer = buffer.slice(end + 5)
        inData = false
        messages.push({ ...envelope, raw, receivedAt: Date.now() })
        envelope = { from: null, to: [] }
        reply('250 OK queued')
        continue
      }
      const nl = buffer.indexOf('\r\n')
      if (nl < 0) return
      const line = buffer.slice(0, nl)
      buffer = buffer.slice(nl + 2)
      const cmd = line.slice(0, 4).toUpperCase()
      if (cmd === 'EHLO' || cmd === 'HELO') reply('250 finsight-e2e-sink')
      else if (cmd === 'MAIL') { envelope.from = line.replace(/^MAIL FROM:\s*/i, '').replace(/[<>]/g, '').split(' ')[0]; reply('250 OK') }
      else if (cmd === 'RCPT') { envelope.to.push(line.replace(/^RCPT TO:\s*/i, '').replace(/[<>]/g, '').split(' ')[0].toLowerCase()); reply('250 OK') }
      else if (cmd === 'DATA') { inData = true; reply('354 End data with <CR><LF>.<CR><LF>') }
      else if (cmd === 'RSET') { envelope = { from: null, to: [] }; reply('250 OK') }
      else if (cmd === 'NOOP') reply('250 OK')
      else if (cmd === 'QUIT') { reply('221 Bye'); socket.end() }
      else reply('502 Command not implemented')
    }
  })
  socket.on('error', () => {})
}).listen(smtpPort, '127.0.0.1')

http.createServer((req, res) => {
  const url = new URL(req.url, 'http://localhost')
  if (req.method === 'DELETE' && url.pathname === '/messages') {
    messages = []
    res.writeHead(204).end()
    return
  }
  if (req.method === 'GET' && url.pathname === '/messages') {
    const to = url.searchParams.get('to')?.toLowerCase()
    const list = to ? messages.filter((m) => m.to.includes(to)) : messages
    res.writeHead(200, { 'Content-Type': 'application/json' }).end(JSON.stringify(list))
    return
  }
  if (url.pathname === '/health') { res.writeHead(200).end('ok'); return }
  res.writeHead(404).end()
}).listen(httpPort, '127.0.0.1')

console.log(`smtp sink: smtp ${smtpPort}, http ${httpPort}`)
