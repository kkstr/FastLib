import { useState } from 'react'
import type { FolderSetting, SaveResult } from './api'
import { useRememberedFolder } from './folders'
import { Field } from './Workspace'
import { message } from './message'
import { pdmState, usePdmState } from './pdmState'

/** Explicit "Save as" for a built part. Never saves on its own; asks before overwriting. */
export function SavePanel<T extends SaveResult>(props: {
  label: string
  fileName: string
  placeholder: string
  /** The last folder used for this kind of file. */
  remembered: FolderSetting
  save: (folder: string, overwrite: boolean) => Promise<T>
  onSaved?: (result: T) => void
  /** Whether PDM mode applies to this kind of file (weldment profiles are saved outside the vault flow). */
  vault?: boolean
}) {
  const pdm = usePdmState()
  const [folder, setFolder] = useRememberedFolder(props.remembered)
  const [saving, setSaving] = useState(false)
  const [outcome, setOutcome] = useState<SaveResult | null>(null)
  const [error, setError] = useState<string | null>(null)

  const save = async (overwrite: boolean) => {
    setSaving(true)
    setError(null)
    try {
      const r = await props.save(folder, overwrite)
      if (r.status === 'Exists' && !overwrite) {
        if (window.confirm(r.message)) return await save(true)
        setOutcome({ ...r, message: 'Not saved: the part is left open, unsaved.' })
        return
      }
      setOutcome(r)
      if (r.status === 'Saved') props.onSaved?.(r)
    } catch (e) {
      setError(message(e))
    } finally {
      setSaving(false)
    }
  }

  const saved = outcome?.status === 'Saved'
  return (
    <div className="save">
      <p className="pm-caption">{props.label}</p>
      <Field icon="STANDARD_OPEN" label={props.label}>
        <input aria-label={props.label} type="text" value={folder} placeholder={props.placeholder} onChange={(e) => setFolder(e.target.value)} disabled={saved} />
      </Field>
      <button type="button" onClick={() => void save(false)} disabled={saving || saved || folder.trim() === ''}>
        {saving ? 'Saving…' : saved ? 'Saved' : `Save as ${props.fileName}`}
      </button>
      {pdm.enabled && props.vault !== false && (
        <label className="check">
          <input type="checkbox" checked={pdm.checkIn} disabled={saved} onChange={(e) => pdmState.set({ checkIn: e.target.checked })} />
          Check in to the vault (the folder must be inside it)
        </label>
      )}
      {outcome && <p className={`status ${saved ? 'ok' : 'bad'}`}>{outcome.message}</p>}
      {error && <p className="status bad" role="alert">{error}</p>}
    </div>
  )
}
