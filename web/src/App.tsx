import { useEffect, useLayoutEffect, useMemo, useState, type FormEvent } from 'react'
import { api, setApiCad, type BuildResult, type CadSystem } from './api'
import { useBackend } from './backend'
import { BearingPanel } from './BearingPanel'
import { useBatch } from './batch'
import { CadContext, LOOKS, SOLIDWORKS, useCad, type Look } from './cad'
import { CadMenu } from './CadMenu'
import type { Busy } from './busy'
import { CheckTable } from './CheckTable'
import { FastenerPanel } from './FastenerPanel'
import { LookMenu } from './LookMenu'
import { useForCad } from './forCad'
import { MiscPanel } from './MiscPanel'
import { ProfilePanel } from './ProfilePanel'
import { RibbonSlot } from './ribbonSlot'
import { SkfPage } from './SkfPage'
import { RibbonButton, RibbonGroup, RibbonStack } from './Ribbon'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

type Tab = 'bolts' | 'nuts' | 'pins' | 'misc' | 'profiles' | 'skf' | 'nsk'

// The tab strip over the CommandManager
const TABS: { id: Tab; label: string }[] = [
  { id: 'bolts', label: 'Bolts & Screws' },
  { id: 'nuts', label: 'Nuts & Washers' },
  { id: 'pins', label: 'Pins' },
  { id: 'misc', label: 'Misc Hardware' },
  { id: 'profiles', label: 'Weldments' },
  { id: 'skf', label: 'SKF Bearings' },
  { id: 'nsk', label: 'NSK Bearings' },
]

// Which of the fastener groups each fastener tab offers, and where it starts
const FASTENER_TABS = [
  { id: 'bolts', groups: ['Hex head', 'Socket head', 'Set screws'], startType: 'iso4017', startSize: 'M10' },
  { id: 'nuts', groups: ['Nuts', 'Washers'], startType: 'iso4032', startSize: 'M10' },
  { id: 'pins', groups: ['Pins'], startType: 'iso2338', startSize: '6' },
] as const

export default function App() {
  const [busy, setBusy] = useState<Busy>(null)
  const batch = useBatch(busy, setBusy)
  const [tab, setTab] = useState<Tab>(() => TABS.find((t) => location.hash === `#${t.id}`)?.id ?? 'bolts')
  // A tab is loaded when first opened and then kept, so switching doesn't lose what was chosen.
  const [opened, setOpened] = useState<Tab[]>([tab])
  const [diagnostics, setDiagnostics] = useState(false)
  const [systems, setSystems] = useState<CadSystem[]>([])
  // What the page is dressed as, remembered between runs (null until it is read). It says nothing about
  // which CAD system builds: that is the backend's.
  const [look, setLook] = useState<Look | null>(null)
  const backend = useBackend(systems, look, busy !== null)
  const cad = systems.find((s) => s.id === backend.id) ?? SOLIDWORKS
  const chosen = useMemo(() => ({ ...cad, look: look ?? 'solidworks' }), [cad, look])
  // Requests name the CAD system: set before any panel's effects ask the program something.
  useLayoutEffect(() => setApiCad(cad.id), [cad.id])
  const [slot, setSlot] = useState<HTMLElement | null>(null)

  const show = (next: Tab) => {
    setTab(next)
    setOpened((tabs) => (tabs.includes(next) ? tabs : [...tabs, next]))
    location.hash = next
  }

  useEffect(() => {
    // Should the list fail, asking about SOLIDWORKS still gets the status bar to say why
    api.systems().then(setSystems, () => setSystems([SOLIDWORKS]))
    api.settings().then(
      (s) => setLook((now) => now ?? LOOKS.find((l) => l.id === s.look)?.id ?? 'solidworks'),
      () => setLook((now) => now ?? 'solidworks'),
    )
  }, [])

  const dress = (next: Look) => {
    setLook(next)
    api.saveLook(next).catch(() => {}) // only forgotten by the next run
  }

  const connect = async () => {
    setBusy('connect')
    try {
      backend.setStatus(cad.id, await api.connect())
    } catch (e) {
      backend.setStatus(cad.id, message(e))
    } finally {
      setBusy(null)
    }
  }

  const answer = backend.statuses[cad.id]
  const status = typeof answer === 'object' ? answer : null
  const statusError = typeof answer === 'string' ? answer : null
  const connected = status?.isConnected ?? false
  const panel = { connected, busy, setBusy, batch }

  if (look === null) return null // a moment, rather than showing one look and then another

  return (
    <CadContext value={chosen}>
      <div className="app" data-look={look}>
        {/* The CAD system's own menu colours, over the stand-ins in the style sheets */}
        <link rel="stylesheet" href={`/api/theme/${look}`} />
        <header className="title-bar">
          <img className="icon" src={`/api/cad/logo/${look}`} width={22} height={22} alt="" />
          <div className="title-text">
            <h1>FastenerStudio</h1>
            <span>{TABS.find((t) => t.id === tab)!.label}</span>
          </div>
          <div className="title-menus">
            <LookMenu look={look} onChoose={dress} />
            <CadMenu systems={systems} backend={backend} busy={busy !== null} />
          </div>
        </header>

        <div className="command-manager">
          <nav className="tabs" aria-label="Part families">
            {TABS.map((t) => (
              <button key={t.id} type="button" aria-current={tab === t.id ? 'page' : undefined} onClick={() => show(t.id)}>
                {t.label}
              </button>
            ))}
          </nav>
          <div className="ribbon" role="toolbar" aria-label="Commands">
            <div className="ribbon-page" ref={setSlot} />
            <RibbonGroup label="Manage">
              <RibbonButton icon="STANDARD_REBUILD" title={connected ? status?.message : undefined} label={busy === 'connect' ? 'Starting…' : connected ? 'Connected' : `Connect ${cad.name}`} disabled={busy !== null || connected} onClick={() => void connect()} />
              <RibbonStack commands={[
                { key: 'diagnostics', icon: 'TOOLS_CHECK', label: 'Diagnostics', pressed: diagnostics, onClick: () => setDiagnostics((d) => !d) },
              ]} />
            </RibbonGroup>
          </div>
        </div>

        <main>
          <RibbonSlot value={slot}>
            {FASTENER_TABS.map(
              (f) =>
                opened.includes(f.id) && (
                  <div key={f.id} className="page" hidden={tab !== f.id}>
                    <FastenerPanel active={tab === f.id} groups={[...f.groups]} startType={f.startType} startSize={f.startSize} {...panel} />
                  </div>
                ),
            )}
            {opened.includes('misc') && (
              <div className="page" hidden={tab !== 'misc'}>
                <MiscPanel active={tab === 'misc'} {...panel} />
              </div>
            )}
            {opened.includes('profiles') && (
              <div className="page" hidden={tab !== 'profiles'}>
                <ProfilePanel active={tab === 'profiles'} {...panel} />
              </div>
            )}
            {opened.includes('skf') && (
              <div className="page" hidden={tab !== 'skf'}>
                <SkfPage active={tab === 'skf'} {...panel} />
              </div>
            )}
            {opened.includes('nsk') && (
              <div className="page" hidden={tab !== 'nsk'}>
                <BearingPanel supplier="nsk" active={tab === 'nsk'} {...panel} />
              </div>
            )}
          </RibbonSlot>
          {diagnostics && <TestCylinder connected={connected} busy={busy} setBusy={setBusy} />}
        </main>

        <footer className="status-bar">
          {/* Only what is wrong or awaited: that it is connected shows on the ribbon and the CAD menu */}
          {!connected && <span className={`lamp ${statusError ? 'bad' : ''}`} />}
          <span role="status">
            {!connected && (statusError ?? status?.message ?? 'Checking…')}
            {busy === 'connect' && ` Starting ${cad.name} can take a minute.`}
          </span>
          <span className="spacer" />
          <span>{busy === 'build' ? 'Building…' : busy === 'scan' ? 'Scanning the assembly…' : busy === 'batch' ? `Batch ${batch.progress?.done ?? 0} of ${batch.progress?.total ?? 0}` : 'Ready'}</span>
          <span>{look === 'solidworks' ? 'MMGS' : 'mm'}</span>
        </footer>
      </div>
    </CadContext>
  )
}

function TestCylinder(props: {
  connected: boolean
  busy: Busy
  setBusy: (b: Busy) => void
}) {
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
    </section>
  )
}
