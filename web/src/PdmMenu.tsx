import { useEffect, useState } from 'react'
import { api, type PdmSettings } from './api'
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
  'Look in the vault before building, and offer the part that is already there',
  'Audit the library folder against the standards and the property names',
  'Where used: list the assemblies that use a fastener or bearing',
  'A preview of every vault action before anything is written',
]

type Text = Exclude<keyof PdmSettings, 'enabled'>

const FIELDS: { title: string; fields: { key: Text; label: string; placeholder: string }[] }[] = [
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

/** The vault settings, edited and saved here. Opened fresh each time the menu drops. */
function PdmForm({ pdm, onSaved }: { pdm: PdmSettings; onSaved: (p: PdmSettings) => void }) {
  const [draft, setDraft] = useState(pdm)
  const [error, setError] = useState<string | null>(null)
  const [saved, setSaved] = useState(false)

  const save = async () => {
    setError(null)
    try {
      const next = await api.savePdm(draft)
      onSaved(next)
      setDraft(next)
      setSaved(true)
    } catch (e) {
      setError(message(e))
    }
  }

  return (
    <div className="pdm-form">
      {FIELDS.map((group) => (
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
export function PdmMenu() {
  const [pdm, setPdm] = useState<PdmSettings>(OFF)

  useEffect(() => {
    api.settings().then(
      (s) => {
        setPdm(s.pdm ?? OFF)
        pdmState.set({ enabled: s.pdm?.enabled === true })
      },
      () => undefined,
    )
  }, [])

  const setEnabled = async (enabled: boolean) => {
    const previous = pdm
    setPdm({ ...pdm, enabled })
    pdmState.set({ enabled })
    try {
      setPdm(await api.savePdm({ ...pdm, enabled }))
    } catch {
      setPdm(previous)
      pdmState.set({ enabled: previous.enabled })
    }
  }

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
            <input type="checkbox" checked={pdm.enabled} onChange={(e) => void setEnabled(e.target.checked)} />
            <span>Use a PDM vault</span>
          </label>
          {pdm.enabled ? (
            <>
              <p className="pdm-note">
                Not yet tried against a real vault: test in a vault that isn't your production one first. Save the
                settings, then test the connection.
              </p>
              <PdmForm key={pdm.vaultRoot ?? ''} pdm={pdm} onSaved={setPdm} />
              <PdmCheck onSettings={setPdm} />
              <details>
                <summary>What PDM mode does</summary>
                <ul>
                  {WORKING.map((p) => <li key={p}>{p}</li>)}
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
