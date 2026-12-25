import { Fragment, useEffect, useState, useSyncExternalStore, type FormEvent, type ReactNode } from 'react'
import { activity } from './activity'
import { api, ApiError, type BuildResult, type CadSystem, type FolderKind, type FolderSetting, type LibraryPage, type LibraryState, type ManageInfo, type UserSettings } from './api'
import type { Backend } from './backend'
import type { Busy } from './busy'
import { useCad } from './cad'
import { CheckTable } from './CheckTable'
import { foldersChanged } from './folders'
import { useForCad } from './forCad'
import { capabilities, statusText } from './report'
import { message } from './message'
import { UNREADABLE, unreadable } from './number'
import { NumberBox } from './NumberBox'

function Dialog(props: { title: string; close: () => void; className?: string; children: ReactNode }) {
  const { close } = props
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') close()
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [close])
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

/** Where each kind of file is saved: the same folders the save boxes remember. With PDMLite the tab decides. */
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

  const tabs = saved?.tabFolders
  if (tabs) {
    return (
      <Dialog title="Save folders" close={close} className="folders-dialog">
        <p className="hint">Parts are saved in the vault, in a folder for each tab. The folder that holds them is set at the top right, under PDM.</p>
        <div className="folders">
          {(Object.keys(tabs) as LibraryPage[]).map((page) => (
            <Fragment key={page}>
              <label htmlFor={`folder-${page}`}>{tabs[page].split('\\').pop()}</label>
              <input id={`folder-${page}`} type="text" value={tabs[page]} title={tabs[page]} readOnly />
              <span />
              <button type="button" onClick={() => void open(page)}>Open</button>
            </Fragment>
          ))}
        </div>
        {outcome && <p className={`status ${outcome.ok ? 'ok' : 'bad'}`} role="status">{outcome.text}</p>}
      </Dialog>
    )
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

/**
 * Auto configure: FastLib's own library folder (next to the program, or in the PDM vault), added to SOLIDWORKS' Design
 * Library and weldment profile locations beside the defaults, and the save folders pointed at it. Shows what would
 * change; Revert puts the lists and the save folders back as they were. With PDMLite the vault's folders take the
 * place of the others in those lists, except the ones ticked to stay.
 */
export function LibraryDialog({ close }: { close: () => void }) {
  const [state, setState] = useState<LibraryState | null>(null)
  const [working, setWorking] = useState(false)
  const [error, setError] = useState<string | null>(null)
  // The folders outside the vault that were ticked or unticked, by list and path
  const [ticked, setTicked] = useState<Record<string, boolean>>({})

  useEffect(() => {
    api.library().then(setState, (e: unknown) => setError(message(e)))
  }, [])

  const run = async (job: () => Promise<LibraryState>, ask?: string) => {
    if (ask && !window.confirm(ask)) return
    setWorking(true)
    setError(null)
    try {
      const next = await job()
      setState(next)
      setTicked({})
      void api.settings().then(foldersChanged, () => undefined)
    } catch (e) {
      setError(message(e))
      // Refused because the library would go somewhere else by now: show where
      if (e instanceof ApiError && e.status === 409) {
        setTicked({})
        await api.library().then(setState, () => setState(null))
      }
    } finally {
      setWorking(false)
    }
  }

  const change = state?.locations?.filter((l) => l.changes).length ?? 0
  type Location = NonNullable<LibraryState['locations']>[number]
  const kept = (l: Location) => l.outside.filter((o) => ticked[`${l.key} ${o.path}`] ?? o.keep).map((o) => o.path)
  const setUp = () => {
    if (!state) return
    if (!state.byTab) {
      return run(() => api.libraryApply(state.inVault), `Create ${state.root} and set it up?${change > 0 ? '\n\nSOLIDWORKS’ file locations are changed (a backup is kept, Put back restores them).' : ''}`)
    }
    const lists = state.locations ?? []
    const out = lists.flatMap((l) => l.outside.filter((o) => !kept(l).includes(o.path) && l.current.includes(o.path)).map((o) => o.path))
    const keep = state.locations ? Object.fromEntries(lists.map((l) => [l.key, kept(l)])) : undefined
    return run(
      () => api.libraryApply(state.inVault, keep),
      `SOLIDWORKS’ Design Library and weldment profiles will come from ${state.root}.${out.length > 0 ? `\n\nTaken out of its lists (the folders and files stay):\n${out.join('\n')}` : ''}\n\nPut back, or switching PDMLite off, restores the lists.`,
    )
  }
  return (
    <Dialog title="Library set-up" close={close} className="folders-dialog">
      <p className="hint">
        {state?.byTab
          ? 'The library is in the vault, with a folder for each tab. Set up makes SOLIDWORKS take its Design Library and weldment profiles from there. Untick a folder below to take it out of their lists too; the folder itself stays.'
          : state?.inVault
          ? 'PDM mode is on: the library goes inside the vault’s local folder, so the parts are kept in the vault.'
          : state?.inProgram
            ? 'FastLib keeps its own library in the program’s folder, apart from SOLIDWORKS’ own design library, so it is easy to copy or export.'
            : 'FastLib keeps its own library beside SOLIDWORKS’ design library, in a folder of its own, so SOLIDWORKS’ default library is left alone.'}{' '}
        {!state?.byTab && 'Its FastLib folder is added to SOLIDWORKS’ Design Library list, and the default folders stay in it.'}
      </p>
      {state?.vaultLeft && (
        <p className="status bad" role="alert">PDMLite is off, but SOLIDWORKS still uses the vault’s folders. Start SOLIDWORKS and press Put back.</p>
      )}
      {state && !state.inVault && (
        <fieldset className="library-where" disabled={working || state.applied}>
          <label>
            <input type="radio" name="library-where" checked={!state.inProgram} onChange={() => void run(() => api.libraryLocation(false))} />
            Next to SOLIDWORKS’ design library (in ProgramData, for this SOLIDWORKS version; needs write access there)
          </label>
          <label>
            <input type="radio" name="library-where" checked={state.inProgram} onChange={() => void run(() => api.libraryLocation(true))} />
            Next to the program (easy to copy or export)
          </label>
        </fieldset>
      )}
      {state?.problem && <p className="status bad" role="alert">{state.problem}</p>}
      {state?.root && (
        <>
          <p className="library-root" title={state.root}>{state.root}</p>
          <table>
            <tbody>
              {state.byTab && (
                <tr>
                  <th>Folders in it</th>
                  <td>{state.saveFolders?.map((f) => f.label).join(', ')}</td>
                </tr>
              )}
              {!state.byTab && state.saveFolders?.map((f) => (
                <tr key={f.label}>
                  <th>{f.label} saved in</th>
                  <td title={f.after}>{f.after}{f.current && f.current !== f.after ? ` (now ${f.current})` : ''}</td>
                </tr>
              ))}
              {state.locations?.map((l) => (
                <tr key={l.key}>
                  <th>SOLIDWORKS {l.label}</th>
                  <td>
                    {state.byTab
                      ? l.current.some((c) => c.toLowerCase() === l.after[0].toLowerCase()) ? 'comes from the vault' : 'does not come from the vault yet'
                      : l.changes ? `${l.current.length} folder(s) now, the library is added` : 'the library is already in the list'}
                    {state.byTab && l.outside.map((o) => (
                      <label key={o.path} className="check" title={o.path}>
                        <input type="checkbox" disabled={working} checked={ticked[`${l.key} ${o.path}`] ?? o.keep} onChange={(e) => setTicked({ ...ticked, [`${l.key} ${o.path}`]: e.target.checked })} />
                        Keep {o.path} ({o.origin === 'Cad' ? 'SOLIDWORKS’ own' : o.origin === 'FastLib' ? 'FastLib’s earlier library' : 'added by you'}, outside the vault)
                      </label>
                    ))}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          {state.locationsNote && <p className="hint">SOLIDWORKS: {state.locationsNote}</p>}
        </>
      )}
      <div className="library-buttons">
        <button type="button" className="primary" disabled={working || !state?.root || state.vaultLeft} onClick={() => void setUp()}>
          {state?.applied ? 'Set up again' : 'Set up'}
        </button>
        <button type="button" disabled={working || !state?.applied} onClick={() => void run(api.libraryRevert, state?.byTab || state?.vaultLeft ? 'Put SOLIDWORKS’ lists back as they were? The vault’s folders and files stay.' : 'Put the SOLIDWORKS lists and the save folders back as they were? The library folder and its files stay.')}>Put back</button>
        <button type="button" disabled={!state?.folders?.[0]?.exists} onClick={() => void api.openFolder('library').catch((e: unknown) => setError(message(e)))}>Open folder</button>
      </div>
      {state?.notes.map((n) => <p key={n} className="status idle">{n}</p>)}
      {error && <p className="status bad" role="alert">{error}</p>}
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
  const [diameter, setDiameter] = useState<number | undefined>(20)
  const [length, setLength] = useState<number | undefined>(50)
  const bad = unreadable([diameter, length])
  const [result, setResult] = useForCad<BuildResult>()
  const [error, setError] = useState<string | null>(null)

  const build = async (e: FormEvent) => {
    e.preventDefault()
    if (diameter === undefined || length === undefined) return
    props.setBusy('build')
    setResult(null)
    setError(null)
    try {
      setResult(await api.testCylinder(diameter, length))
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
          <NumberBox label="Diameter (mm)" value={diameter} onChange={setDiameter} />
        </label>
        <label className="field">
          Length (mm)
          <NumberBox label="Length (mm)" value={length} onChange={setLength} />
        </label>
        <button type="submit" className="primary" disabled={!props.connected || props.busy !== null || diameter === undefined || length === undefined || bad}>
          {props.busy === 'build' ? 'Building…' : `Build in ${cad.name}`}
        </button>
      </form>

      {bad && <p className="status bad" role="alert">{UNREADABLE}</p>}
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
