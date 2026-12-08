import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react'
import { api, ApiError } from './api.js'
import { SESSION_EXPIRED } from './errors.js'

const KEY = 'finsight.session'
const REFRESH_LEAD_MS = 15_000
const AuthContext = createContext(null)

function loadSession() {
  try {
    const s = JSON.parse(sessionStorage.getItem(KEY))
    if (s && s.token && s.expiresAt > Date.now()) return s
  } catch { /* geçersiz kayıt: yok say */ }
  sessionStorage.removeItem(KEY)
  return null
}

// Backend kısa ömürlü access token (5 dk) ve httpOnly cookie'de yenileme token'ı verir. Süre dolmadan sessizce yenilenir;
// yenileme olmazsa oturum biter. Çıkış sunucudaki oturumu da kapatır. sessionStorage oturumu sekme başına tutar. Profil (üst menüdeki ad için) burada tek yerde çekilir.
export function AuthProvider({ children }) {
  const [session, setSession] = useState(loadSession)
  const [notice, setNotice] = useState('')
  const [profile, setProfile] = useState(null)
  const [profileError, setProfileError] = useState(null)
  const timer = useRef()
  const token = session?.token ?? null

  const logout = useCallback((message = '') => {
    // Sunucudaki oturum ailesini ve cookie'yi kapat (yanıt beklenmez; ağ hatasında istemci yine de çıkar)
    api.logout().catch(() => {})
    sessionStorage.removeItem(KEY)
    setSession(null)
    setProfile(null)
    setProfileError(null)
    setNotice(message)
  }, [])

  const start = useCallback((res) => {
    const next = { token: res.accessToken, expiresAt: Date.now() + res.expiresIn * 1000, ttlMs: res.expiresIn * 1000 }
    sessionStorage.setItem(KEY, JSON.stringify(next))
    setNotice('')
    setSession(next)
  }, [])

  // Süre dolmadan 15 sn önce yenile; başarısızsa (cookie yok/geçersiz) oturumu bitir
  useEffect(() => {
    clearTimeout(timer.current)
    if (!session) return
    const ms = session.expiresAt - Date.now() - REFRESH_LEAD_MS
    timer.current = setTimeout(async () => {
      try {
        start(await api.refresh())
      } catch (err) {
        // Ağ hatasında (status 0) token bitene kadar bekle; asıl geçersizlik 401'dir
        if (err instanceof ApiError && err.status === 0 && session.expiresAt > Date.now()) return
        logout(SESSION_EXPIRED)
      }
    }, Math.max(ms, 0))
    return () => clearTimeout(timer.current)
  }, [session, logout, start])

  const loadProfile = useCallback(async () => {
    if (!token) return null
    setProfileError(null)
    try {
      const p = await api.me(token)
      setProfile(p)
      return p
    } catch (err) {
      if (err instanceof ApiError && err.status === 401) logout(SESSION_EXPIRED)
      else setProfileError(err)
      return null
    }
  }, [token, logout])

  useEffect(() => { loadProfile() }, [loadProfile])

  const login = useCallback(async (email, password) => start(await api.login({ email, password })), [start])
  const loginWithGoogle = useCallback(async (idToken) => start(await api.google({ idToken })), [start])

  const value = useMemo(
    () => ({ token, expiresAt: session?.expiresAt ?? null, ttlMs: session?.ttlMs ?? null, notice, profile, profileError, loadProfile, login, loginWithGoogle, logout, clearNotice: () => setNotice('') }),
    [token, session, notice, profile, profileError, loadProfile, login, loginWithGoogle, logout],
  )
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export const useAuth = () => useContext(AuthContext)
