import { useEffect, useState, type FormEvent } from 'react'
import { api, type BuildResult, type CadStatus } from './api'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

export default function App() {
  const [status, setStatus] = useState<CadStatus | null>(null)
  const [statusError, setStatusError] = useState<string | null>(null)
  const [busy, setBusy] = useState<'connect' | 'build' | null>(null)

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

      <TestCylinder connected={status?.isConnected ?? false} busy={busy} setBusy={setBusy} />
    </main>
  )
}

function TestCylinder(props: {
  connected: boolean
  busy: 'connect' | 'build' | null
  setBusy: (b: 'connect' | 'build' | null) => void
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
          <table>
            <thead>
              <tr><th>Check</th><th>Expected</th><th>Measured</th><th /></tr>
            </thead>
            <tbody>
              {result.checks.map((c) => (
                <tr key={c.name} className={c.pass ? '' : 'fail'}>
                  <td>{c.name}</td>
                  <td>{c.expected}</td>
                  <td>{c.actual}</td>
                  <td>{c.pass ? 'OK' : 'FAIL'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}
