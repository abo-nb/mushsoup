import { useEffect, useRef } from 'react'
import { useLocation } from 'react-router-dom'
import { api } from './api'

/** 路由变化时上报一次页面访问；同一路径不重复报，登录页不计。 */
export function PageViewTracker() {
  const location = useLocation()
  const lastPath = useRef('')

  useEffect(() => {
    const path = location.pathname
    if (path === '/login' || path === lastPath.current) return
    lastPath.current = path
    api.trackPageView(path)
  }, [location.pathname])

  return null
}
