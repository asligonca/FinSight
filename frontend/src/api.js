// Thin client for the FinSight backend. Errors come back as RFC 7807
// ProblemDetail; validation failures carry an `errors` map of field -> messages.

export class ApiError extends Error {
  constructor(status, problem) {
    super(problem?.detail || problem?.title || `Request failed (${status})`)
    this.status = status
    this.title = problem?.title
    this.fieldErrors = problem?.errors || {}
  }
}

async function request(path, { method = 'GET', body, token } = {}) {
  const headers = {}
  if (body) headers['Content-Type'] = 'application/json'
  if (token) headers.Authorization = `Bearer ${token}`

  let res
  try {
    res = await fetch(path, { method, headers, body: body ? JSON.stringify(body) : undefined })
  } catch {
    throw new ApiError(0, { detail: 'Cannot reach the FinSight API. Is the backend running?' })
  }

  const text = await res.text()
  let data = null
  if (text) {
    try { data = JSON.parse(text) } catch { data = text }
  }
  if (!res.ok) {
    throw new ApiError(res.status, typeof data === 'object' ? data : { detail: undefined })
  }
  return data
}

export const api = {
  health: () => request('/api/health'),
  register: (payload) => request('/api/auth/register', { method: 'POST', body: payload }),
  login: (payload) => request('/api/auth/login', { method: 'POST', body: payload }),
  me: (token) => request('/api/users/me', { token }),
}
