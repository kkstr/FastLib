import { useEffect, useState } from 'react'

type Health = { app: string; version: string | null }

export default function App() {
  const [health, setHealth] = useState<Health | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    fetch('/api/health')
      .then((r) => (r.ok ? (r.json() as Promise<Health>) : Promise.reject(new Error(`HTTP ${r.status}`))))
      .then(setHealth)
      .catch((e: unknown) => setError(e instanceof Error ? e.message : String(e)))
  }, [])

  return (
    <main>
      <h1>FastenerStudio</h1>
      {health && <p>Server connected: {health.app} {health.version}</p>}
      {error && <p role="alert">Server not reachable: {error}</p>}
      {!health && !error && <p>Connecting…</p>}
    </main>
  )
}
