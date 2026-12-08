import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react'
import { api } from './api.js'

const KEY = 'finsight.session'
const AuthContext = createContext(null)

function loadSession() {
  try {
    const s = JSON.parse(sessionStorage.getItem(KEY))
    if (s && s.token && s.expiresAt > Date.now()) return s
  } catch { /* ignore */ }
  sessionStorage.removeItem(KEY)
  return null
}

// The backend issues short-lived access tokens and has no refresh endpoint,
// so the session ends when the token does. sessionStorage keeps it per tab.
export function AuthProvider({ children }) {
  const [session, setSession] = useState(loadSession)
  const [notice, setNotice] = useState('')
  const timer = useRef()

  const logout = useCallback((message = '') => {
    sessionStorage.removeItem(KEY)
    setSession(null)
    setNotice(message)
  }, [])

  useEffect(() => {
    clearTimeout(timer.current)
    if (!session) return
    const ms = session.expiresAt - Date.now()
    timer.current = setTimeout(() => logout('auth.expired'), Math.max(ms, 0))
    return () => clearTimeout(timer.current)
  }, [session, logout])

  const login = useCallback(async (email, password) => {
    const res = await api.login({ email, password })
    const next = { token: res.accessToken, expiresAt: Date.now() + res.expiresIn * 1000 }
    sessionStorage.setItem(KEY, JSON.stringify(next))
    setNotice('')
    setSession(next)
  }, [])

  const value = useMemo(
    () => ({ token: session?.token ?? null, expiresAt: session?.expiresAt ?? null, notice, login, logout, clearNotice: () => setNotice('') }),
    [session, notice, login, logout],
  )
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export const useAuth = () => useContext(AuthContext)
