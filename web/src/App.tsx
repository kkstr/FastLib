import { useEffect, useState, type FormEvent } from 'react'
import { api, type BuildResult, type CadStatus } from './api'
import { useBatch } from './batch'
import type { Busy } from './busy'
import { CheckTable } from './CheckTable'
import { FastenerPanel } from './FastenerPanel'
import { ProfilePanel } from './ProfilePanel'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

type Tab = 'fasteners' | 'profiles'
const TABS: [Tab, string][] = [
  ['fasteners', 'Fasteners'],
  ['profiles', 'Weldment profiles'],
]

export default function App() {
  const [status, setStatus] = useState<CadStatus | null>(null)
  const [statusError, setStatusError] = useState<string | null>(null)
  const [busy, setBusy] = useState<Busy>(null)
  const batch = useBatch(busy, setBusy)
  const [tab, setTab] = useState<Tab>(() => (location.hash === '#profiles' ? 'profiles' : 'fasteners'))
  // A tab is loaded when first opened and then kept, so switching doesn't lose what was chosen.
  const [opened, setOpened] = useState<Tab[]>([tab])

  const show = (next: Tab) => {
    setTab(next)
    setOpened((tabs) => (tabs.includes(next) ? tabs : [...tabs, next]))
    location.hash = next
  }

  // Poll the CAD status (SOLIDWORKS can be started or closed outside this app).
  useEffect(() => {
    let active = true
    const poll = () =>
      api.status().then(
        (s) => {
          if (!active) return
          setStatus(s)
          setStatusError(null)
        },
        (e: unknown) => {
          if (active) setStatusError(message(e))
        },
      )
    void poll()
    const timer = setInterval(() => void poll(), 5000)
    return () => {
      active = false
      clearInterval(timer)
    }
  }, [])

  const connect = async () => {
    setBusy('connect')
    try {
      setStatus(await api.connect())
      setStatusError(null)
    } catch (e) {
      setStatusError(message(e))
    } finally {
      setBusy(null)
    }
  }

  return (
    <main>
      <header>
        <h1>FastenerStudio</h1>
      </header>

      <section aria-labelledby="cad-heading">
        <h2 id="cad-heading">CAD connection</h2>
        {statusError ? (
          <p className="status bad" role="alert">{statusError}</p>
        ) : status ? (
          <p className={`status ${status.isConnected ? 'ok' : 'idle'}`}>{status.message}</p>
        ) : (
          <p className="status idle">Checking…</p>
        )}
        {status && !status.isConnected && (
          <button onClick={() => void connect()} disabled={busy !== null}>
            {busy === 'connect' ? 'Starting SOLIDWORKS… (can take a minute)' : 'Start / connect SOLIDWORKS'}
          </button>
        )}
      </section>

      <nav className="tabs" aria-label="What to build">
        {TABS.map(([id, label]) => (
          <button key={id} type="button" aria-current={tab === id ? 'page' : undefined} onClick={() => show(id)}>
            {label}
          </button>
        ))}
      </nav>

      {opened.includes('fasteners') && (
        <div hidden={tab !== 'fasteners'}>
          <FastenerPanel connected={status?.isConnected ?? false} busy={busy} setBusy={setBusy} batch={batch} />
        </div>
      )}
      {opened.includes('profiles') && (
        <div hidden={tab !== 'profiles'}>
          <ProfilePanel connected={status?.isConnected ?? false} busy={busy} setBusy={setBusy} batch={batch} />
        </div>
      )}

      <details className="diagnostics">
        <summary>Diagnostics</summary>
        <TestCylinder connected={status?.isConnected ?? false} busy={busy} setBusy={setBusy} />
      </details>
    </main>
  )
}

function TestCylinder(props: {
  connected: boolean
  busy: Busy
  setBusy: (b: Busy) => void
}) {
  const [diameter, setDiameter] = useState('20')
  const [length, setLength] = useState('50')
  const [result, setResult] = useState<BuildResult | null>(null)
  const [error, setError] = useState<string | null>(null)

  const build = async (e: FormEvent) => {
    e.preventDefault()
    props.setBusy('build')
    setResult(null)
    setError(null)
    try {
      setResult(await api.testCylinder(Number(diameter), Number(length)))
    } catch (err) {
      setError(message(err))
    } finally {
      props.setBusy(null)
    }
  }

  const allPass = result ? result.checks.length > 0 && result.checks.every((c) => c.pass) : false

  return (
    <section aria-labelledby="test-heading">
      <h2 id="test-heading">Test part: cylinder</h2>
      <p className="hint">Builds a new, unsaved part along +Z from the origin. Nothing is saved.</p>
      <form onSubmit={(e) => void build(e)}>
        <label>
          Diameter (mm)
          <input type="number" step="any" value={diameter} onChange={(e) => setDiameter(e.target.value)} required />
        </label>
        <label>
          Length (mm)
          <input type="number" step="any" value={length} onChange={(e) => setLength(e.target.value)} required />
        </label>
        <button type="submit" disabled={!props.connected || props.busy !== null}>
          {props.busy === 'build' ? 'Building…' : 'Build in SOLIDWORKS'}
        </button>
      </form>

      {error && <p className="status bad" role="alert">{error}</p>}

      {result && (
        <div className="result">
          <p className={`status ${allPass ? 'ok' : 'bad'}`}>
            Built <strong>{result.document}</strong>:{' '}
            {allPass ? 'geometry matches the core.' : 'geometry check FAILED, see below.'}
          </p>
          {result.warnings.map((w) => (
            <p key={w} className="status idle">{w}</p>
          ))}
          <CheckTable checks={result.checks} />
        </div>
      )}
    </section>
  )
}
