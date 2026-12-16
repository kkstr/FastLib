import { useEffect, useState, type FormEvent, type ReactNode } from 'react'
import { api, type BuildResult, type CadStatus } from './api'
import { BearingPanel } from './BearingPanel'
import { useBatch } from './batch'
import type { Busy } from './busy'
import { CheckTable } from './CheckTable'
import { FastenerPanel } from './FastenerPanel'
import { ProfilePanel } from './ProfilePanel'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

type Tab = 'fasteners' | 'profiles' | 'skf' | 'nsk'

const BEARING_ICON = (
  <path d="M16 3a13 13 0 1 0 0 26 13 13 0 0 0 0-26zM16 10a6 6 0 1 0 0 12 6 6 0 0 0 0-12zM16 5.5v2M16 24.5v2M5.5 16h2M24.5 16h2M8.6 8.6l1.4 1.4M22 22l1.4 1.4M23.4 8.6L22 10M10 22l-1.4 1.4" />
)

// The CommandManager buttons: our own simple line icons
const TABS: { id: Tab; label: string; icon: ReactNode }[] = [
  {
    id: 'fasteners',
    label: 'Fasteners',
    icon: <path d="M8 4h16l3 6H5zM12 10v18l4 2 4-2V10M12 15h8M12 19h8M12 23h8" />,
  },
  {
    id: 'profiles',
    label: 'Weldment Profiles',
    icon: <path d="M6 5h20v5h-7v12h7v5H6v-5h7V10H6z" />,
  },
  { id: 'skf', label: 'SKF Bearings', icon: BEARING_ICON },
  { id: 'nsk', label: 'NSK Bearings', icon: BEARING_ICON },
]

const Icon = ({ children }: { children: ReactNode }) => (
  <svg viewBox="0 0 32 32" aria-hidden="true">{children}</svg>
)

export default function App() {
  const [status, setStatus] = useState<CadStatus | null>(null)
  const [statusError, setStatusError] = useState<string | null>(null)
  const [busy, setBusy] = useState<Busy>(null)
  const batch = useBatch(busy, setBusy)
  const [tab, setTab] = useState<Tab>(() => TABS.find((t) => location.hash === `#${t.id}`)?.id ?? 'fasteners')
  // A tab is loaded when first opened and then kept, so switching doesn't lose what was chosen.
  const [opened, setOpened] = useState<Tab[]>([tab])
  const [diagnostics, setDiagnostics] = useState(false)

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

  const connected = status?.isConnected ?? false
  const panel = { connected, busy, setBusy, batch }

  return (
    <div className="app">
      <header className="title-bar">
        <h1>FastenerStudio</h1>
        <span>{TABS.find((t) => t.id === tab)!.label}</span>
      </header>

      <nav className="command-manager" aria-label="Commands">
        {TABS.map((t) => (
          <button key={t.id} type="button" className="command" aria-current={tab === t.id ? 'page' : undefined} onClick={() => show(t.id)}>
            <Icon>{t.icon}</Icon>
            {t.label}
          </button>
        ))}
        <span className="separator" />
        <button type="button" className="command" disabled={busy !== null || connected} onClick={() => void connect()}>
          <Icon><path d="M11 4v8M21 4v8M7 12h18v4a9 9 0 0 1-18 0zM16 25v4" /></Icon>
          {busy === 'connect' ? 'Starting…' : connected ? 'Connected' : 'Connect SOLIDWORKS'}
        </button>
        <button type="button" className="command" aria-pressed={diagnostics} onClick={() => setDiagnostics((d) => !d)}>
          <Icon><path d="M16 4v6M16 22v6M4 16h6M22 16h6M16 10a6 6 0 1 0 0 12 6 6 0 0 0 0-12z" /></Icon>
          Diagnostics
        </button>
      </nav>

      <main>
        {opened.includes('fasteners') && (
          <div className="page" hidden={tab !== 'fasteners'}>
            <FastenerPanel {...panel} />
          </div>
        )}
        {opened.includes('profiles') && (
          <div className="page" hidden={tab !== 'profiles'}>
            <ProfilePanel {...panel} />
          </div>
        )}
        {(['skf', 'nsk'] as const).map(
          (supplier) =>
            opened.includes(supplier) && (
              <div key={supplier} className="page" hidden={tab !== supplier}>
                <BearingPanel supplier={supplier} {...panel} />
              </div>
            ),
        )}
        {diagnostics && <TestCylinder connected={connected} busy={busy} setBusy={setBusy} />}
      </main>

      <footer className="status-bar">
        <span className={`lamp ${statusError ? 'bad' : connected ? 'ok' : ''}`} />
        <span role="status">
          {statusError ?? status?.message ?? 'Checking…'}
          {busy === 'connect' && ' Starting SOLIDWORKS can take a minute.'}
        </span>
        <span className="spacer" />
        <span>{busy === 'build' ? 'Building…' : busy === 'batch' ? `Batch ${batch.progress?.done ?? 0} of ${batch.progress?.total ?? 0}` : 'Ready'}</span>
        <span>MMGS</span>
      </footer>
    </div>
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
    <section className="dialog" aria-labelledby="test-heading">
      <h2 id="test-heading">Test part: cylinder</h2>
      <p className="hint">Builds a new, unsaved part along +Z from the origin. Nothing is saved.</p>
      <form onSubmit={(e) => void build(e)}>
        <label className="field">
          Diameter (mm)
          <input type="number" step="any" value={diameter} onChange={(e) => setDiameter(e.target.value)} required />
        </label>
        <label className="field">
          Length (mm)
          <input type="number" step="any" value={length} onChange={(e) => setLength(e.target.value)} required />
        </label>
        <button type="submit" className="primary" disabled={!props.connected || props.busy !== null}>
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
