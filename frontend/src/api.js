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
  if (csrf) headers['X-Requested-With'] = 'fetch'
  const form = body instanceof FormData
  if (body && !form) headers['Content-Type'] = 'application/json'
  if (token) headers.Authorization = `Bearer ${token}`

  let res
  try {
    res = await fetch(path, { method, headers, body: form ? body : body ? JSON.stringify(body) : undefined })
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

function query(params) {
  const sp = new URLSearchParams()
  for (const [k, v] of Object.entries(params || {})) {
    if (v === undefined || v === null || v === '') continue
    sp.set(k, String(v))
  }
  const text = sp.toString()
  return text ? `?${text}` : ''
}

export const api = {
  health: () => request('/api/health'),
  register: (payload) => request('/api/auth/register', { method: 'POST', body: payload }),
  login: (payload) => request('/api/auth/login', { method: 'POST', body: payload }),
  me: (token) => request('/api/users/me', { token }),
  updateProfile: (token, patch) => request('/api/users/me', { method: 'PATCH', token, body: patch }),
  google: (payload) => request('/api/auth/google', { method: 'POST', body: payload }),
  refresh: () => request('/api/auth/refresh', { method: 'POST', csrf: true }),
  logout: () => request('/api/auth/logout', { method: 'POST', csrf: true }),
  resendVerification: (token) => request('/api/auth/resend-verification', { method: 'POST', token }),
  categories: (token, { type, includeArchived } = {}) => request(`/api/categories${query({ type, includeArchived: includeArchived ? 'true' : undefined })}`, { token }),
  createCategory: (token, body) => request('/api/categories', { method: 'POST', token, body }),
  updateCategory: (token, id, patch) => request(`/api/categories/${id}`, { method: 'PATCH', token, body: patch }),
  archiveCategory: (token, id) => request(`/api/categories/${id}/archive`, { method: 'POST', token }),
  unarchiveCategory: (token, id) => request(`/api/categories/${id}/unarchive`, { method: 'POST', token }),
  deleteCategory: (token, id) => request(`/api/categories/${id}`, { method: 'DELETE', token }),
  transactions: (token, { from, to, type, categoryId, cardId, q, page, pageSize } = {}) => request(`/api/transactions${query({ from, to, type, categoryId, cardId, q, page, pageSize })}`, { token }),
  transaction: (token, id) => request(`/api/transactions/${id}`, { token }),
  createTransaction: (token, body) => request('/api/transactions', { method: 'POST', token, body }),
  updateTransaction: (token, id, patch) => request(`/api/transactions/${id}`, { method: 'PATCH', token, body: patch }),
  deleteTransaction: (token, id) => request(`/api/transactions/${id}`, { method: 'DELETE', token }),
  previewImport: (token, file, cardId) => {
    const body = new FormData()
    body.append('file', file)
    if (cardId) body.append('cardId', String(cardId))
    return request('/api/transactions/imports/preview', { method: 'POST', token, body })
  },
  confirmImport: (token, body) => request('/api/transactions/imports', { method: 'POST', token, body }),
  imports: (token) => request('/api/transactions/imports', { token }),
  deleteImport: (token, id) => request(`/api/transactions/imports/${id}`, { method: 'DELETE', token }),
  cards: (token) => request('/api/cards', { token }),
  createCard: (token, body) => request('/api/cards', { method: 'POST', token, body }),
  updateCard: (token, id, patch) => request(`/api/cards/${id}`, { method: 'PATCH', token, body: patch }),
  budgets: (token, month) => request(`/api/budgets${query({ month })}`, { token }),
  budgetForecast: (token, month) => request(`/api/budgets/forecast${query({ month })}`, { token }),
  createBudget: (token, body) => request('/api/budgets', { method: 'POST', token, body }),
  updateBudget: (token, id, patch) => request(`/api/budgets/${id}`, { method: 'PATCH', token, body: patch }),
  copyBudgets: (token, body) => request('/api/budgets/copy', { method: 'POST', token, body }),
  deleteBudget: (token, id) => request(`/api/budgets/${id}`, { method: 'DELETE', token }),
  analyticsHealth: (token, { month }) => request(`/api/analytics/health${query({ month })}`, { token }),
  analyticsOverview: (token, { to, months }) => request(`/api/analytics/overview${query({ to, months })}`, { token }),
  monthlySummary: (token, month) => request(`/api/transactions/summary${query({ month })}`, { token }),
}
