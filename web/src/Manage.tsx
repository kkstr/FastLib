import { Fragment, useEffect, useState, useSyncExternalStore, type FormEvent, type ReactNode } from 'react'
import { activity } from './activity'
import { api, type BuildResult, type CadSystem, type FolderKind, type FolderSetting, type ManageInfo, type UserSettings } from './api'
import type { Backend } from './backend'
import type { Busy } from './busy'
import { useCad } from './cad'
import { CheckTable } from './CheckTable'
import { foldersChanged } from './folders'
import { useForCad } from './forCad'
import { capabilities, statusText } from './report'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

function Dialog(props: { title: string; close: () => void; className?: string; children: ReactNode }) {
  return (
    <section className={props.className ? `dialog ${props.className}` : 'dialog'} aria-label={props.title}>
      <header className="dialog-head">
        <h2>{props.title}</h2>
        <button type="button" aria-label="Close" title="Close" onClick={props.close}>×</button>
      </header>
      {props.children}
    </section>
  )
}

const FOLDERS: { key: FolderSetting; kind: FolderKind; label: string }[] = [
  { key: 'outputFolder', kind: 'parts', label: 'Parts' },
  { key: 'batchFolder', kind: 'batch', label: 'Batch libraries' },
  { key: 'profileFolder', kind: 'profiles', label: 'Weldment profiles' },
  { key: 'bearingFolder', kind: 'bearings', label: 'Bearings' },
]

/** Where each kind of file is saved: the same folders the save boxes remember. */
export function FoldersDialog({ close }: { close: () => void }) {
  const [saved, setSaved] = useState<UserSettings | null>(null)
  const [typed, setTyped] = useState<Partial<UserSettings>>({})
  const [outcome, setOutcome] = useState<{ ok: boolean; text: string } | null>(null)
  const [picking, setPicking] = useState(false)

  useEffect(() => {
    api.settings().then(
      (s) => {
        setSaved(s)
        setTyped(s)
      },
      (e: unknown) => setOutcome({ ok: false, text: message(e) }),
    )
  }, [])

  const save = async (e: FormEvent) => {
    e.preventDefault()
    try {
      const now = await api.saveFolders(typed)
      setSaved(now)
      setTyped(now)
      foldersChanged(now)
      setOutcome({ ok: true, text: 'Folders saved.' })
    } catch (err) {
      setOutcome({ ok: false, text: message(err) })
    }
  }

  const open = (which: FolderKind) => api.openFolder(which).catch((e: unknown) => setOutcome({ ok: false, text: message(e) }))

  // Windows' folder picker; its choice is saved at once, and the other boxes keep what was typed in them
  const browse = async (f: (typeof FOLDERS)[number]) => {
    setPicking(true)
    setOutcome(null)
    try {
      const now = await api.pickFolder(f.kind)
      if (now[f.key] !== saved?.[f.key]) {
        setSaved(now)
        setTyped((t) => ({ ...t, [f.key]: now[f.key] }))
        foldersChanged(now)
        setOutcome({ ok: true, text: `${f.label} folder saved.` })
      }
    } catch (err) {
      setOutcome({ ok: false, text: message(err) })
    } finally {
      setPicking(false)
    }
  }

  return (
    <Dialog title="Save folders" close={close} className="folders-dialog">
      <p className="hint">Where each kind of file is saved unless you type another folder. Nothing is saved on its own.</p>
      <form className="folders" onSubmit={(e) => void save(e)}>
        {FOLDERS.map((f) => (
          <Fragment key={f.key}>
            <label htmlFor={`folder-${f.kind}`}>{f.label}</label>
            <input id={`folder-${f.kind}`} type="text" value={typed[f.key] ?? ''} title={typed[f.key] ?? ''} placeholder="Not set" onChange={(e) => setTyped((t) => ({ ...t, [f.key]: e.target.value }))} />
            <button type="button" disabled={saved === null || picking} title={`Choose the ${f.label.toLowerCase()} folder`} onClick={() => void browse(f)}>Browse…</button>
            <button type="button" disabled={!saved?.[f.key]} title={saved?.[f.key] ? `Open the saved ${f.label.toLowerCase()} folder` : 'No folder saved yet: choose one with Browse'} onClick={() => void open(f.kind)}>Open</button>
          </Fragment>
        ))}
        <button type="submit" className="primary" disabled={saved === null}>Save folders</button>
      </form>
      {outcome && <p className={`status ${outcome.ok ? 'ok' : 'bad'}`} role="status">{outcome.text}</p>}
    </Dialog>
  )
}

/** What the program finds here, what has happened this session, and a part to test the CAD system with. */
export function DiagnosticsDialog(props: {
  close: () => void
  systems: CadSystem[]
  backend: Backend
  look: string
  connected: boolean
  busy: Busy
  setBusy: (b: Busy) => void
  copy: () => void
  copied: boolean
}) {
  const { systems, backend } = props
  const log = useSyncExternalStore(activity.subscribe, activity.get)
  const [info, setInfo] = useState<ManageInfo | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    api.manage().then(setInfo, (e: unknown) => setError(message(e)))
  }, [])

  return (
    <Dialog title="Diagnostics" close={props.close}>
      {error && <p className="status bad" role="alert">{error}</p>}
      <button type="button" onClick={props.copy} disabled={info === null}>{props.copied ? 'Copied' : 'Copy report'}</button>

      <h3>CAD systems</h3>
      <table>
        <tbody>
          {systems.map((s) => (
            <tr key={s.id}>
              <th scope="row">{s.name}</th>
              <td>
                {statusText(backend, s.id)}
                <small>{capabilities(s)}</small>
              </td>
            </tr>
          ))}
        </tbody>
      </table>

      {info && (
        <>
          <h3>This computer</h3>
          <table>
            <tbody>
              <tr><th scope="row">Version</th><td>{info.version}</td></tr>
              <tr><th scope="row">Runtime</th><td>{info.runtime}</td></tr>
              <tr><th scope="row">Data folder</th><td>{info.settingsFolder}</td></tr>
              <tr><th scope="row">SKF catalogue</th><td>{info.catalogue.count.toLocaleString('en-AU')} bearings</td></tr>
              <tr><th scope="row">NSK catalogue</th><td>{info.catalogue.nsk.toLocaleString('en-AU')} bearings</td></tr>
              {info.installs.map((i) => (
                <tr key={i.name}>
                  <th scope="row">{i.name} look</th>
                  <td>icons {i.icons ? 'read' : 'not found'}, colours {i.colours ? 'read' : 'not found'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}

      <h3>This session</h3>
      {log.length === 0 && <p className="hint">Nothing built yet.</p>}
      <ul className="activity">
        {log.map((a) => (
          <li key={`${a.time.getTime()} ${a.text}`} className={a.ok ? undefined : 'bad'}>
            {a.time.toLocaleTimeString('en-AU')} {a.text}
          </li>
        ))}
      </ul>

      <TestCylinder connected={props.connected} busy={props.busy} setBusy={props.setBusy} />
    </Dialog>
  )
}

function TestCylinder(props: { connected: boolean; busy: Busy; setBusy: (b: Busy) => void }) {
  const cad = useCad()
  const [diameter, setDiameter] = useState('20')
  const [length, setLength] = useState('50')
  const [result, setResult] = useForCad<BuildResult>()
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
    <>
      <h3>Test part: cylinder</h3>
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
          {props.busy === 'build' ? 'Building…' : `Build in ${cad.name}`}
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
    </>
  )
}
