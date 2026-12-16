import { useEffect, useState, type FormEvent } from 'react'
import { api, type BuildResult, type CadStatus } from './api'
import { BearingPanel } from './BearingPanel'
import { useBatch } from './batch'
import type { Busy } from './busy'
import { CheckTable } from './CheckTable'
import { FastenerPanel } from './FastenerPanel'
import { Icon } from './Icon'
import { MiscPanel } from './MiscPanel'
import { ProfilePanel } from './ProfilePanel'
import { RibbonSlot } from './ribbonSlot'
import { RibbonButton, RibbonGroup, RibbonStack } from './Ribbon'
import { Splash } from './Splash'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

type Tab = 'bolts' | 'nuts' | 'pins' | 'misc' | 'profiles' | 'skf' | 'nsk'

// The tab strip under the CommandManager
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
  const [status, setStatus] = useState<CadStatus | null>(null)
  const [statusError, setStatusError] = useState<string | null>(null)
  const [busy, setBusy] = useState<Busy>(null)
  const batch = useBatch(busy, setBusy)
  const [tab, setTab] = useState<Tab>(() => TABS.find((t) => location.hash === `#${t.id}`)?.id ?? 'bolts')
  // A tab is loaded when first opened and then kept, so switching doesn't lose what was chosen.
  const [opened, setOpened] = useState<Tab[]>([tab])
  const [diagnostics, setDiagnostics] = useState(false)
  const [splash, setSplash] = useState(true)
  const [slot, setSlot] = useState<HTMLElement | null>(null)

  const show = (next: Tab) => {
    setTab(next)
    setOpened((tabs) => (tabs.includes(next) ? tabs : [...tabs, next]))
    location.hash = next
  }

  // Poll the CAD status (SOLIDWORKS can be started or closed outside this app): one question at a time,
  // and none while the page is hidden.
  useEffect(() => {
    let active = true
    let asking = false
    const poll = () => {
      if (asking || document.hidden) return
      asking = true
      api.status().then(
        (s) => {
          if (!active) return
          setStatus(s)
          setStatusError(null)
        },
        (e: unknown) => {
          if (active) setStatusError(message(e))
        },
      ).finally(() => {
        asking = false
      })
    }
    poll()
    const timer = setInterval(poll, 5000)
    document.addEventListener('visibilitychange', poll)
    return () => {
      active = false
      clearInterval(timer)
      document.removeEventListener('visibilitychange', poll)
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

  // The splash screen lies over the app, so going back to it loses nothing that was set up.
  return (
    <>
      {splash && <Splash status={statusError ?? status?.message ?? 'Checking…'} connected={connected && !statusError} onChoose={() => setSplash(false)} />}
      <div className="app" inert={splash}>
        <header className="title-bar">
          <Icon name="TBSTC_BOLT_COMPONENT" size={20} />
          <h1>FastenerStudio</h1>
          <span>{TABS.find((t) => t.id === tab)!.label}</span>
        </header>

        <div className="command-manager">
          <div className="ribbon" role="toolbar" aria-label="Commands">
            <div className="ribbon-page" ref={setSlot} />
            <RibbonGroup>
              <RibbonButton icon="STANDARD_REBUILD" label={busy === 'connect' ? 'Starting…' : connected ? 'Connected' : 'Connect SOLIDWORKS'} disabled={busy !== null || connected} onClick={() => void connect()} />
              <RibbonStack commands={[
                { key: 'splash', icon: 'TASKPANE_HOME_TAB', label: 'Start Screen', title: 'Back to the start screen', onClick: () => setSplash(true) },
                { key: 'diagnostics', icon: 'TOOLS_CHECK', label: 'Diagnostics', pressed: diagnostics, onClick: () => setDiagnostics((d) => !d) },
              ]} />
            </RibbonGroup>
          </div>
          <nav className="tabs" aria-label="Part families">
            {TABS.map((t) => (
              <button key={t.id} type="button" aria-current={tab === t.id ? 'page' : undefined} onClick={() => show(t.id)}>
                {t.label}
              </button>
            ))}
          </nav>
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
            {(['skf', 'nsk'] as const).map(
              (supplier) =>
                opened.includes(supplier) && (
                  <div key={supplier} className="page" hidden={tab !== supplier}>
                    <BearingPanel supplier={supplier} active={tab === supplier} {...panel} />
                  </div>
                ),
            )}
          </RibbonSlot>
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
    </>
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
