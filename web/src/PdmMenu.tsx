import { useEffect, useState } from 'react'
import { api, type CardLine, type PdmSettings } from './api'
import { foldersChanged } from './folders'
import { TitleMenu } from './TitleMenu'
import { message } from './message'
import { pdmState } from './pdmState'

const OFF: PdmSettings = {
  enabled: false,
  vaultName: null,
  vaultRoot: null,
  libraryFolder: null,
  checkInComment: null,
  partNumberVariable: null,
  descriptionVariable: null,
  materialVariable: null,
  standardVariable: null,
  stateStandard: null,
  stateCustom: null,
}

/** What PDM mode does now. */
const WORKING = [
  'A batch checks out the parts already in the vault, replaces them and checks them in; new parts are added',
  'Save has a tick to check the new part in to the vault',
  'Part number, description, material and standard go into the card variables named below',
  'Parts checked out by someone else are never touched; the batch plan says what the vault will do first',
]

/** What is planned and not built (docs/pdm-features.md has the full list). */
const PLANNED = [
  'Set the state of new library parts',
  'Audit the library folder against the standards and the property names',
  'Where used: list the assemblies that use a fastener or bearing',
  'A preview of every vault action before anything is written',
]

/** The same for PDMLite, which reads the card from the part itself. */
const WITH_PDMLITE = [
  'New parts are saved into the vault and checked in, each with its part number, in a folder for each tab of the ribbon',
  'A batch checks out the parts already in the vault, replaces them and checks them in',
  'A part of the same name is offered instead, wherever it is in the vault',
  'Released parts and parts checked out by someone else are never touched; the batch plan says so first',
]

type Text = Exclude<keyof PdmSettings, 'enabled' | 'system'>
type Fields = { title: string; fields: { key: Text; label: string; placeholder: string }[] }[]

const PDMLITE_FIELDS: Fields = [
  {
    title: 'Vault',
    fields: [
      { key: 'libraryFolder', label: 'Library folder in the vault', placeholder: 'Hardware' },
      { key: 'checkInComment', label: 'Check-in comment', placeholder: 'FastLib' },
    ],
  },
]

const FIELDS: Fields = [
  {
    title: 'Vault',
    fields: [
      { key: 'vaultName', label: 'Vault name', placeholder: 'As shown in PDM' },
      { key: 'vaultRoot', label: 'Vault local folder', placeholder: 'Left empty, Test connection fills it in' },
      { key: 'libraryFolder', label: 'Library folder in the vault', placeholder: 'FastLib Library (inside the vault folder)' },
      { key: 'checkInComment', label: 'Check-in comment', placeholder: 'FastLib batch' },
    ],
  },
  {
    title: 'Card variables',
    fields: [
      { key: 'partNumberVariable', label: 'Part number', placeholder: 'PartNumber' },
      { key: 'descriptionVariable', label: 'Description', placeholder: 'Description' },
      { key: 'materialVariable', label: 'Material', placeholder: 'Material' },
      { key: 'standardVariable', label: 'Standard', placeholder: 'Standard' },
    ],
  },
  {
    title: 'States',
    fields: [
      { key: 'stateStandard', label: 'New standard parts', placeholder: 'Released' },
      { key: 'stateCustom', label: 'New custom parts', placeholder: 'In Work' },
    ],
  },
]

/** Logs in with the saved settings, and looks at one file: both read-only, for checking the setup. */
function PdmCheck({ onSettings }: { onSettings: (p: PdmSettings) => void }) {
  const [path, setPath] = useState('')
  const [text, setText] = useState<{ ok: boolean; text: string } | null>(null)
  const [working, setWorking] = useState(false)

  const run = async (job: () => Promise<{ ok: boolean; text: string }>) => {
    setWorking(true)
    try {
      setText(await job())
    } catch (e) {
      setText({ ok: false, text: message(e) })
    } finally {
      setWorking(false)
    }
  }

  const test = () =>
    run(async () => {
      const r = await api.pdmTest()
      // the vault's folder is filled in when it was left empty
      void api.settings().then((s) => s.pdm && onSettings(s.pdm), () => undefined)
      return { ok: r.connected, text: r.connected && r.root ? `${r.message} Vault folder: ${r.root}` : r.message }
    })
  const inspect = () =>
    run(async () => {
      const r = await api.pdmInspect(path)
      const i = r.info
      if (!i) return { ok: false, text: r.message }
      if (!i.inVault) return { ok: true, text: 'Not in the vault.' }
      const lock = i.checkedOutBy ? (i.checkedOutHere ? 'checked out by you here' : `checked out by ${i.checkedOutBy}`) : 'checked in'
      return { ok: true, text: `In the vault, ${lock}. State ${i.state ?? '?'}, revision ${i.revision ?? '?'}.` }
    })

  return (
    <div className="pdm-check">
      <button type="button" onClick={() => void test()} disabled={working}>Test connection</button>
      <input type="text" aria-label="A file in the vault" placeholder="Check one file: C:\Vault\Library\part.SLDPRT" value={path} onChange={(e) => setPath(e.target.value)} />
      <button type="button" onClick={() => void inspect()} disabled={working || path.trim() === ''}>Look up file</button>
      {text && <p className={`status ${text.ok ? 'ok' : 'bad'}`} role="status">{text.text}</p>}
    </div>
  )
}

/** Which properties of the parts made here show on PDMLite's data card, and the button that adds the missing ones. */
function PdmCard() {
  const [lines, setLines] = useState<CardLine[]>([])
  const [error, setError] = useState<string | null>(null)
  const [working, setWorking] = useState(false)

  useEffect(() => {
    api.pdmCard().then((r) => setLines(r.lines), (e: unknown) => setError(message(e)))
  }, [])

  const missing = lines.filter((l) => !l.variable).map((l) => l.property)
  const add = async () => {
    if (!window.confirm(`Add these to the data card of every part in the vault: ${missing.join(', ')}?\n\nThey can be retired in PDM Admin, but not removed.`)) return
    setWorking(true)
    setError(null)
    try {
      setLines((await api.pdmCardAdd()).lines)
    } catch (e) {
      setError(message(e))
    } finally {
      setWorking(false)
    }
  }

  return (
    <fieldset>
      <legend>Data card</legend>
      {lines.some((l) => l.variable) && (
        <p className="pdm-note">On the card: {lines.filter((l) => l.variable).map((l) => (l.variable === l.property ? l.property : `${l.property} (as ${l.variable})`)).join(', ')}.</p>
      )}
      {missing.length > 0 && (
        <>
          <p className="pdm-note">Only in the file, not on the card: {missing.join(', ')}.</p>
          <button type="button" onClick={() => void add()} disabled={working}>Add them to the card</button>
        </>
      )}
      {error && <p className="status bad" role="alert">{error}</p>}
    </fieldset>
  )
}

/** The vault settings, edited and saved here. Opened fresh each time the menu drops. */
function PdmForm({ pdm, onSaved }: { pdm: PdmSettings; onSaved: (p: PdmSettings, notes: string[]) => void }) {
  const [draft, setDraft] = useState(pdm)
  const [error, setError] = useState<string | null>(null)
  const [saved, setSaved] = useState(false)

  const save = async () => {
    setError(null)
    try {
      const { pdm: next, notes } = await api.savePdm(draft)
      onSaved(next, notes)
      pdmState.set({ version: pdmState.get().version + 1 })
      foldersChanged(await api.settings())
      setDraft(next)
      setSaved(true)
    } catch (e) {
      setError(message(e))
    }
  }

  return (
    <div className="pdm-form">
      {(pdm.system === 'pdmlite' ? PDMLITE_FIELDS : FIELDS).map((group) => (
        <fieldset key={group.title}>
          <legend>{group.title}</legend>
          {group.fields.map((f) => (
            <label key={f.key}>
              <span>{f.label}</span>
              <input
                type="text"
                maxLength={260}
                placeholder={f.placeholder}
                value={draft[f.key] ?? ''}
                onChange={(e) => {
                  setSaved(false)
                  setDraft({ ...draft, [f.key]: e.target.value })
                }}
              />
            </label>
          ))}
        </fieldset>
      ))}
      <button type="button" className="primary" onClick={() => void save()}>{saved ? 'Saved' : 'Save vault settings'}</button>
      {error && <p className="status bad" role="alert">{error}</p>}
    </div>
  )
}

/**
 * The PDM mode switch at the top right. With it off nothing about a vault shows or is asked for. With it on the
 * vault's locations and names are kept here, batches and saves go through the vault, and the connection can be tested.
 */
export function PdmMenu({ openLibrary }: { openLibrary: () => void }) {
  const [pdm, setPdm] = useState<PdmSettings>(OFF)
  const [error, setError] = useState<string | null>(null)
  const [notes, setNotes] = useState<string[]>([])

  useEffect(() => {
    api.settings().then(
      (s) => {
        setPdm(s.pdm ?? OFF)
        pdmState.set({ enabled: s.pdm?.enabled === true, pdmLite: s.pdm?.system === 'pdmlite' })
      },
      () => undefined,
    )
  }, [])

  // The folders to save in move into PDMLite's vault, and back when it is switched off
  const use = async (change: Partial<PdmSettings>) => {
    const previous = pdm
    const show = (next: PdmSettings) => {
      setPdm(next)
      pdmState.set({ enabled: next.enabled, pdmLite: next.system === 'pdmlite' })
    }
    setError(null)
    setNotes([])
    show({ ...pdm, ...change })
    try {
      const saved = await api.savePdm({ ...pdm, ...change })
      show(saved.pdm)
      setNotes(saved.notes)
      pdmState.set({ version: pdmState.get().version + 1 })
      foldersChanged(await api.settings())
    } catch (e) {
      show(previous)
      setError(message(e))
    }
  }
  const lite = pdm.system === 'pdmlite'

  return (
    <TitleMenu
      title="PDM vault mode: the extra settings and features for a vault"
      label={
        <>
          <span className={`lamp ${pdm.enabled ? 'ok' : ''}`} />
          <span>PDM <strong>{pdm.enabled ? 'On' : 'Off'}</strong></span>
        </>
      }
    >
      {() => (
        <div className="pdm-list">
          <label className="pdm-switch">
            <input type="checkbox" checked={pdm.enabled} onChange={(e) => void use({ enabled: e.target.checked, system: pdm.system ?? (pdm.vaultName ? 'solidworks' : 'pdmlite') })} />
            <span>Use a PDM vault</span>
          </label>
          {error && <p className="status bad" role="alert">{error}</p>}
          {notes.map((n) => <p key={n} className="status idle">{n}</p>)}
          {pdm.enabled ? (
            <>
              <fieldset>
                <legend>Which vault</legend>
                <label>
                  <input type="radio" name="pdm-system" checked={lite} onChange={() => void use({ system: 'pdmlite' })} />
                  PDMLite, as it is set up on this computer
                </label>
                <label>
                  <input type="radio" name="pdm-system" checked={!lite} onChange={() => void use({ system: 'solidworks' })} />
                  SOLIDWORKS PDM
                </label>
              </fieldset>
              {!lite && (
                <p className="pdm-note">
                  Not yet tried against a real vault: test in a vault that isn't your production one first. Save the
                  settings, then test the connection.
                </p>
              )}
              <PdmForm key={`${pdm.system} ${pdm.vaultRoot}`} pdm={pdm} onSaved={(next, said) => { setPdm(next); setNotes(said) }} />
              {lite && (
                <fieldset>
                  <legend>SOLIDWORKS</legend>
                  <p className="pdm-note">Library Set-up makes SOLIDWORKS' Design Library and weldment profiles come from the vault. Switching PDMLite off puts them back.</p>
                  <button type="button" onClick={openLibrary}>Library Set-up</button>
                </fieldset>
              )}
              {lite && <PdmCard />}
              <PdmCheck onSettings={setPdm} />
              <details>
                <summary>What PDM mode does</summary>
                <ul>
                  {(lite ? WITH_PDMLITE : WORKING).map((p) => <li key={p}>{p}</li>)}
                </ul>
              </details>
              <details>
                <summary>Planned vault features</summary>
                <ul>
                  {PLANNED.map((p) => <li key={p}>{p}</li>)}
                </ul>
              </details>
            </>
          ) : (
            <p className="pdm-note">
              Turn this on only if your files live in a PDM vault. It adds the vault settings and makes batches and
              saves check parts in and out. With it off none of that is shown.
            </p>
          )}
        </div>
      )}
    </TitleMenu>
  )
}
