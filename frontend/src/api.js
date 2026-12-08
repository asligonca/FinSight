// FinSight backend istemcisi. Hatalar RFC 7807 ProblemDetail olarak gelir;
// doğrulama hatalarında alan -> mesajlar haritası (errors) bulunur, ayırt edici kod `code` alanındadır.

export class ApiError extends Error {
  constructor(status, problem, headers) {
    super(problem?.detail || `Request failed (${status})`)
    this.status = status
    this.detail = problem?.detail
    this.code = problem?.code
    this.fieldErrors = problem?.errors || {}
    this.retryAfter = Number(headers?.get('Retry-After')) || 0
  }
}

async function request(path, { method = 'GET', body, token, csrf } = {}) {
  const headers = {}
  // Refresh/logout cookie ile çalışır; özel başlık cross-site formla gönderilemez (CSRF savunması, backend zorunlu kılar)
  if (csrf) headers['X-Requested-With'] = 'fetch'
  if (body) headers['Content-Type'] = 'application/json'
  if (token) headers.Authorization = `Bearer ${token}`

  let res
  try {
    res = await fetch(path, { method, headers, body: body ? JSON.stringify(body) : undefined })
  } catch {
    throw new ApiError(0, null)
  }

  const text = await res.text()
  let data = null
  if (text) {
    try { data = JSON.parse(text) } catch { data = text }
  }
  if (!res.ok) throw new ApiError(res.status, typeof data === 'object' ? data : null, res.headers)
  return data
}

export const api = {
  health: () => request('/api/health'),
  register: (payload) => request('/api/auth/register', { method: 'POST', body: payload }),
  login: (payload) => request('/api/auth/login', { method: 'POST', body: payload }),
  me: (token) => request('/api/users/me', { token }),
  google: (payload) => request('/api/auth/google', { method: 'POST', body: payload }),
  refresh: () => request('/api/auth/refresh', { method: 'POST', csrf: true }),
  logout: () => request('/api/auth/logout', { method: 'POST', csrf: true }),
  resendVerification: (token) => request('/api/auth/resend-verification', { method: 'POST', token }),
}
