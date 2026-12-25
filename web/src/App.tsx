import { useEffect, useLayoutEffect, useMemo, useState } from 'react'
import { api, setApiCad, type CadMaterial, type CadSystem, type Jump, type SearchResult } from './api'
import { useBackend } from './backend'
import { BearingsPage } from './BearingsPage'
import { useBatch } from './batch'
import { CadContext, LOOKS, SOLIDWORKS, type Look } from './cad'
import { CadMenu } from './CadMenu'
import type { Busy } from './busy'
import { FastenerPanel } from './FastenerPanel'
import { GearPanel } from './GearPanel'
import { LookMenu } from './LookMenu'
import { PagePane } from './PagePane'
import { PdmMenu } from './PdmMenu'
import { MacroPanel } from './MacroPanel'
import { useCopyReport } from './copyReport'
import { DiagnosticsDialog, FoldersDialog, LibraryDialog } from './Manage'
import { MiscHardwarePage } from './MiscHardwarePage'
import { ProfilePanel } from './ProfilePanel'
import { RibbonSlot } from './ribbonSlot'
import { SaveTray } from './SaveTray'
import { useSaves } from './saves'
import { usePdmState } from './pdmState'
import { SearchBox } from './SearchBox'
import { RibbonButton, RibbonGroup, RibbonStack } from './Ribbon'
import { message } from './message'

const HELP = 'https://github.com/kkstr/FastLib#readme'

type Page = 'bolts' | 'nuts' | 'misc' | 'profiles' | 'bearings' | 'gears' | 'macros'
// The Manage tab changes the CommandManager only: the part page stays on the screen
type Tab = Page | 'manage'

// The tab strip over the CommandManager
const TABS: { id: Tab; label: string }[] = [
  { id: 'bolts', label: 'Bolts & Screws' },
  { id: 'nuts', label: 'Nuts & Washers' },
  { id: 'misc', label: 'Misc Hardware' },
  { id: 'profiles', label: 'Weldments' },
  { id: 'bearings', label: 'Bearings' },
  { id: 'gears', label: 'Gears' },
  { id: 'macros', label: 'Macros' },
  { id: 'manage', label: 'Manage' },
]

// Which of the fastener groups each fastener tab offers, and where it starts
const FASTENER_TABS = [
  { id: 'bolts', groups: ['Hex head', 'Socket head', 'Set screws'], startType: 'iso4017', startSize: 'M10' },
  { id: 'nuts', groups: ['Nuts', 'Washers'], startType: 'iso4032', startSize: 'M10' },
] as const

/** The page that the address names. */
const linked = () => TABS.find((t): t is { id: Page; label: string } => t.id !== 'manage' && location.hash === `#${t.id}`)?.id

export default function App() {
  const [job, setBusy] = useState<Busy>(null)
  const batch = useBatch(job, setBusy)
  const saving = useSaves().some((s) => s.running)
  const busy: Busy = job ?? (saving ? 'save' : null)
  const pdmVersion = usePdmState().version
  const [page, setPage] = useState<Page>(() => linked() ?? 'bolts')
  const [tab, setTab] = useState<Tab>(page)
  // A page is loaded when first opened and then kept, so switching doesn't lose what was chosen.
  const [opened, setOpened] = useState<Page[]>([page])
  // The part the search last chose, for the page it opens
  const [jump, setJump] = useState<Jump | null>(null)
  const [dialog, setDialog] = useState<'folders' | 'library' | 'diagnostics' | null>(null)
  const [systems, setSystems] = useState<CadSystem[]>([])
  // What the page is dressed as, remembered between runs (null until it is read). It says nothing about
  // which CAD system builds: that is the backend's.
  const [look, setLook] = useState<Look | null>(null)
  const backend = useBackend(systems, look, busy !== null)
  const cad = systems.find((s) => s.id === backend.id) ?? SOLIDWORKS
  const [materials, setMaterials] = useState<CadMaterial[]>([])
  const chosen = useMemo(() => ({ ...cad, look: look ?? 'solidworks', materials }), [cad, look, materials])
  // Requests name the CAD system: set before any panel's effects ask the program something.
  useLayoutEffect(() => setApiCad(cad.id), [cad.id])
  const [slot, setSlot] = useState<HTMLElement | null>(null)
  const { copy, copied } = useCopyReport(systems, backend, look ?? 'solidworks')

  const show = (next: Tab) => {
    setTab(next)
    if (next === 'manage') return
    setDialog(null) // its buttons are on the Manage tab
    setPage(next)
    setOpened((pages) => (pages.includes(next) ? pages : [...pages, next]))
    if (linked() !== next) location.hash = next
  }

  // Back and forward in the browser
  useEffect(() => {
    const moved = () => {
      const next = linked()
      if (next) show(next)
    }
    window.addEventListener('hashchange', moved)
    return () => window.removeEventListener('hashchange', moved)
  }, [])

  const go = (r: SearchResult) => {
    show(r.page)
    setJump((j) => ({ ...r, seq: (j?.seq ?? 0) + 1 }))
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
  // Asked again on connecting: a running CAD system can say which materials it really has
  useEffect(() => {
    api.materials().then(setMaterials, () => setMaterials([]))
  }, [cad.id, connected])
  const panel = { connected, busy, setBusy, batch }

  const toggle = (which: 'folders' | 'library' | 'diagnostics') => setDialog((d) => (d === which ? null : which))
  const close = () => setDialog(null)

  if (look === null) return null // a moment, rather than showing one look and then another

  return (
    <CadContext value={chosen}>
      <div className="app" data-look={look}>
        {/* The CAD system's own menu colours, over the stand-ins in the style sheets */}
        <link rel="stylesheet" href={`/api/theme/${look}`} />
        <header className="title-bar">
          <img className="icon" src={`/api/cad/logo/${look}`} width={22} height={22} alt="" />
          <div className="title-text">
            <h1>FastLib</h1>
            <span>{TABS.find((t) => t.id === page)!.label}</span>
          </div>
          <div className="title-menus">
            <SearchBox onPick={go} />
            <PdmMenu openLibrary={() => { show('manage'); setDialog('library') }} />
            <LookMenu look={look} onChoose={dress} />
            <CadMenu systems={systems} backend={backend} busy={busy !== null} />
          </div>
        </header>

        <div className="command-manager">
          <nav className="tabs" aria-label="Part families and settings">
            {TABS.map((t) => (
              <button key={t.id} type="button" aria-current={tab === t.id ? 'page' : undefined} onClick={() => show(t.id)}>
                {t.label}
              </button>
            ))}
          </nav>
          <div className="ribbon" role="toolbar" aria-label="Commands">
            <div className="ribbon-page" ref={setSlot} />
            {tab === 'manage' && (
              <RibbonGroup label="Manage">
                <RibbonButton icon="STANDARD_REBUILD" title={connected ? status?.message : undefined} label={busy === 'connect' ? 'Starting…' : connected ? 'Connected' : `Connect ${cad.name}`} disabled={busy !== null || connected} onClick={() => void connect()} />
                <RibbonStack commands={[
                  { key: 'folders', icon: 'STANDARD_OPTIONS', label: 'Save Folders', title: 'Where each kind of file is saved', pressed: dialog === 'folders', onClick: () => toggle('folders') },
                  { key: 'library', icon: 'STANDARD_OPEN', label: 'Library Set-up', title: 'Set up the library folder, and the Design Library and weldment profiles of SOLIDWORKS to use it', pressed: dialog === 'library', onClick: () => toggle('library') },
                  { key: 'data', icon: 'STANDARD_OPEN', label: 'Data Folder', title: 'Open the folder with the program’s settings', onClick: () => void api.openFolder('data').catch((e: unknown) => window.alert(message(e))) },
                  { key: 'help', icon: 'STANDARD_HELP', label: 'Help', title: 'Read about the program (opens GitHub)', onClick: () => window.open(HELP, '_blank', 'noopener,noreferrer') },
                  { key: 'diagnostics', icon: 'TOOLS_CHECK', label: 'Diagnostics', title: 'What the program finds here, this session’s builds, and a test part', pressed: dialog === 'diagnostics', onClick: () => toggle('diagnostics') },
                  { key: 'report', icon: 'STANDARD_COPY', label: copied ? 'Copied' : 'Copy Report', title: 'Copy the diagnostics as text, to paste into a message', onClick: copy },
                ]} />
              </RibbonGroup>
            )}
          </div>
        </div>

        <main>
          <RibbonSlot value={slot}>
            {FASTENER_TABS.map(
              (f) =>
                opened.includes(f.id) && (
                  <PagePane key={f.id} shown={page === f.id}>
                    <FastenerPanel active={tab === f.id} groups={[...f.groups]} startType={f.startType} startSize={f.startSize} {...panel} jump={jump?.page === f.id ? jump : undefined} />
                  </PagePane>
                ),
            )}
            {opened.includes('misc') && (
              <PagePane shown={page === 'misc'}>
                <MiscHardwarePage active={tab === 'misc'} {...panel} jump={jump?.page === 'misc' ? jump : undefined} />
              </PagePane>
            )}
            {opened.includes('profiles') && (
              <PagePane shown={page === 'profiles'}>
                <ProfilePanel active={tab === 'profiles'} {...panel} />
              </PagePane>
            )}
            {opened.includes('gears') && (
              <PagePane shown={page === 'gears'}>
                <GearPanel active={tab === 'gears'} connected={connected} busy={busy} setBusy={setBusy} />
              </PagePane>
            )}
            {opened.includes('macros') && (
              <PagePane shown={page === 'macros'}>
                <MacroPanel active={tab === 'macros'} statuses={backend.statuses} busy={busy} setBusy={setBusy} />
              </PagePane>
            )}
            {opened.includes('bearings') && (
              <PagePane shown={page === 'bearings'}>
                <BearingsPage active={tab === 'bearings'} {...panel} />
              </PagePane>
            )}
          </RibbonSlot>
          {dialog === 'folders' && <FoldersDialog key={pdmVersion} close={close} />}
          {dialog === 'library' && <LibraryDialog key={pdmVersion} close={close} />}
          {dialog === 'diagnostics' && (
            <DiagnosticsDialog close={close} systems={systems} backend={backend} look={look} connected={connected} busy={busy} setBusy={setBusy} copy={copy} copied={copied} />
          )}
        </main>

        <SaveTray busy={saving} />

        <footer className="status-bar">
          {/* Only what is wrong or awaited: that it is connected shows on the ribbon and the CAD menu */}
          {!connected && <span className={`lamp ${statusError ? 'bad' : ''}`} />}
          <span role="status">
            {!connected && (statusError ?? status?.message ?? 'Checking…')}
            {busy === 'connect' && ` Starting ${cad.name} can take a minute.`}
          </span>
          {/* Connect lives on the Manage tab; here as well while there is nothing to build in */}
          {status && !connected && tab !== 'manage' && (
            <button type="button" disabled={busy !== null} onClick={() => void connect()}>Connect {cad.name}</button>
          )}
          <span className="spacer" />
          <span>{busy === 'build' ? 'Building…' : busy === 'scan' ? 'Scanning the assembly…' : busy === 'macro' ? 'Running a macro: answer it in the CAD system if it asks' : busy === 'save' ? 'Saving…' : batch.starting ? 'Starting the batch…' : busy === 'batch' ? `Batch ${batch.progress?.done ?? 0} of ${batch.progress?.total ?? 0}` : 'Ready'}</span>
          <span>{look === 'solidworks' ? 'MMGS' : 'mm'}</span>
        </footer>
      </div>
    </CadContext>
  )
}
