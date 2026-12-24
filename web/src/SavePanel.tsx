import { useEffect, useRef, useState } from 'react'
import { api, type FolderSetting, type SaveResult, type VaultPart } from './api'
import { useRememberedFolder } from './folders'
import { Field } from './Workspace'
import { message } from './message'
import { pdmState, usePdmState } from './pdmState'
import { useAutoSave } from './autoSave'

/** Explicit "Save as" for a built part. Never saves on its own; asks before overwriting. */
export function SavePanel<T extends SaveResult>(props: {
  label: string
  fileName: string
  placeholder: string
  /** The last folder used for this kind of file. */
  remembered: FolderSetting
  save: (folder: string, overwrite: boolean) => Promise<T>
  onSaved?: (result: T) => void
}) {
  const pdm = usePdmState()
  const [auto, setAuto] = useAutoSave()
  const tried = useRef(false)
  const [folder, setFolder] = useRememberedFolder(props.remembered)
  const [saving, setSaving] = useState(false)
  const [outcome, setOutcome] = useState<SaveResult | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [found, setFound] = useState<VaultPart | null>(null)

  // `byItself`: saved because the tick box is on, so it never asks to replace a file, it just says it was left alone
  const save = async (overwrite: boolean, byItself = false) => {
    setSaving(true)
    setError(null)
    try {
      const r = await props.save(folder, overwrite)
      if (r.status === 'Exists' && !overwrite) {
        if (byItself) {
          setOutcome({ ...r, message: `Not saved automatically: ${r.message} The part is left open; use the button to replace it.` })
          return
        }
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

  // PDMLite keeps names unique in the whole vault, so the same part may be there already, in any folder
  useEffect(() => {
    if (!pdm.enabled || !pdm.pdmLite) return
    let current = true
    api.pdmFind(props.fileName).then((r) => current && setFound(r.found), () => undefined)
    return () => {
      current = false
    }
  }, [pdm.enabled, pdm.pdmLite, props.fileName])

  const openFound = async () => {
    setError(null)
    try {
      await api.pdmOpen(props.fileName)
    } catch (e) {
      setError(message(e))
    }
  }

  // With the tick box on, a part that has just been built is saved into the folder once, without a click
  useEffect(() => {
    if (!auto || tried.current || folder.trim() === '') return
    tried.current = true
    void Promise.resolve().then(() => save(false, true))
    // runs once per built part (guarded by `tried`); `save` is rebuilt every render and must not retrigger it
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [auto, folder])
  return (
    <div className="save">
      <p className="pm-caption">{props.label}</p>
      <Field icon="STANDARD_OPEN" label={props.label}>
        <input aria-label={props.label} type="text" value={folder} placeholder={props.placeholder} onChange={(e) => setFolder(e.target.value)} disabled={saved} />
      </Field>
      <button type="button" onClick={() => void save(false)} disabled={saving || saved || folder.trim() === ''}>
        {saving ? 'Saving…' : saved ? 'Saved' : `Save as ${props.fileName}`}
      </button>
      <label className="check">
        <input type="checkbox" checked={auto} onChange={(e) => void setAuto(e.target.checked)} />
        Save new parts here automatically
      </label>
      {pdm.enabled && (
        <label className="check">
          <input type="checkbox" checked={pdm.checkIn} disabled={saved} onChange={(e) => pdmState.set({ checkIn: e.target.checked })} />
          Check in to the vault (the folder must be inside it)
        </label>
      )}
      {pdm.enabled && found && !saved && (
        <p className="status idle">
          The vault has this part already: {[found.partNumber, found.state, found.folder || 'top folder', found.checkedOutBy && `checked out by ${found.checkedOutBy}`].filter(Boolean).join(', ')}.{' '}
          <button type="button" onClick={() => void openFound()}>Open that one</button>
        </p>
      )}
      {outcome && <p className={`status ${saved ? 'ok' : 'bad'}`}>{outcome.message}</p>}
      {error && <p className="status bad" role="alert">{error}</p>}
    </div>
  )
}
