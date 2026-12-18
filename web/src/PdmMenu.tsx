import { useEffect, useState } from 'react'
import { api, type PdmSettings } from './api'
import { TitleMenu } from './TitleMenu'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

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

/** What PDM mode is meant to do (docs/pdm-features.md has the full list). None of it is built yet. */
const PLANNED = [
  'Check out, replace and check in files in a batch, instead of skipping read-only ones',
  'Save a new part into the vault and check it in, with a comment',
  'Fill the vault card variables, and set the state of new library parts',
  'Look in the vault before building, and offer the part that is already there',
  'Audit the library folder against the standards and the property names',
  'Show who has a file checked out, and its state and revision, before a batch',
  'Where used: list the assemblies that use a fastener or bearing',
  'A preview of every vault action before anything is written',
]

type Text = Exclude<keyof PdmSettings, 'enabled'>

const FIELDS: { title: string; fields: { key: Text; label: string; placeholder: string }[] }[] = [
  {
    title: 'Vault',
    fields: [
      { key: 'vaultName', label: 'Vault name', placeholder: 'As shown in PDM' },
      { key: 'vaultRoot', label: 'Vault local folder', placeholder: 'C:\\Vault' },
      { key: 'libraryFolder', label: 'Library folder in the vault', placeholder: 'Library\\Fasteners' },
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
 * vault's locations and names are kept here for the vault features, which are not built yet (so nothing else on
 * the page changes).
 */
export function PdmMenu() {
  const [pdm, setPdm] = useState<PdmSettings>(OFF)

  useEffect(() => {
    api.settings().then((s) => setPdm(s.pdm ?? OFF), () => undefined)
  }, [])

  const setEnabled = async (enabled: boolean) => {
    const previous = pdm
    setPdm({ ...pdm, enabled })
    try {
      setPdm(await api.savePdm({ ...pdm, enabled }))
    } catch {
      setPdm(previous)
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
                The vault features below are planned and not built yet. These settings are saved for them.
              </p>
              <PdmForm pdm={pdm} onSaved={setPdm} />
              <details>
                <summary>Planned vault features</summary>
                <ul>
                  {PLANNED.map((p) => <li key={p}>{p}</li>)}
                </ul>
              </details>
            </>
          ) : (
            <p className="pdm-note">
              Turn this on only if your files live in a PDM vault. It adds the vault settings and, later, the vault
              features. With it off none of that is shown.
            </p>
          )}
        </div>
      )}
    </TitleMenu>
  )
}
