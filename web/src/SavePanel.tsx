import { useContext, useEffect, useRef, useState } from 'react'
import { api, type FolderSetting, type LibraryPage, type VaultPart } from './api'
import { useRememberedFolder } from './folders'
import { Field } from './Workspace'
import { message } from './message'
import { pdmState, usePdmState } from './pdmState'
import { useAutoSave } from './autoSave'
import { done, showBox, startSave, useSaves, went, type SaveCall } from './saves'
import { Shown } from './shown'

/** Explicit "Save as" for a built part. Never saves on its own; asks before overwriting. */
export function SavePanel(props: {
  /** The built part (`Built.id`). */
  id: number
  label: string
  fileName: string
  placeholder: string
  /** The last folder used for this kind of file. */
  remembered: FolderSetting
  /** The tab the part belongs to, which has its own folder in a PDMLite vault. */
  page: LibraryPage
  save: SaveCall
}) {
  const { id, fileName } = props
  const pdm = usePdmState()
  const [auto, setAuto] = useAutoSave()
  const tried = useRef(false)
  const [folder, setFolder] = useRememberedFolder(props.remembered, props.page)
  const [typing, setTyping] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [found, setFound] = useState<VaultPart | null>(null)
  const saves = useSaves()
  const mine = saves.find((s) => s.id === id)
  const saving = saves.some((s) => s.running)
  const saved = done(mine)
  const waiting = mine?.waiting ?? null
  const written = saved || waiting !== null
  const save = (overwrite: boolean, byItself = false) => startSave({ id, fileName, folder, call: props.save }, overwrite, byItself)

  const shown = useContext(Shown)
  useEffect(() => (shown ? showBox(id) : undefined), [shown, id])

  // PDMLite keeps names unique in the whole vault, so the same part may be there already, in any folder
  useEffect(() => {
    if (!pdm.enabled || !pdm.pdmLite) return
    let current = true
    api.pdmFind(fileName).then((r) => current && setFound(r.found), () => undefined)
    return () => {
      current = false
    }
  }, [pdm.enabled, pdm.pdmLite, fileName])

  const openFound = async () => {
    setError(null)
    try {
      await api.pdmOpen(fileName)
    } catch (e) {
      setError(message(e))
    }
  }

  // With the tick box on, a part that has just been built is saved into the folder once, without a click. A folder
  // that is being typed counts when the box is left.
  useEffect(() => {
    if (!auto || typing || tried.current || folder.trim() === '') return
    tried.current = true
    void Promise.resolve().then(() => save(false, true))
    // runs once per built part (guarded by `tried`); `save` is rebuilt every render and must not retrigger it
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [auto, folder, typing])
  return (
    <div className="save">
      <p className="pm-caption">{props.label}</p>
      <Field icon="STANDARD_OPEN" label={props.label}>
        <input
          aria-label={props.label}
          type="text"
          value={folder}
          placeholder={props.placeholder}
          onChange={(e) => {
            setTyping(true)
            setFolder(e.target.value)
          }}
          onBlur={() => setTyping(false)}
          disabled={written || mine?.running}
        />
      </Field>
      <button type="button" onClick={() => void save(waiting !== null)} disabled={saving || saved || folder.trim() === ''}>
        {mine?.running ? 'Saving…' : waiting ? 'Check in again' : saved ? 'Saved' : `Save as ${fileName}`}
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
      {pdm.enabled && found && !written && (
        <p className="status idle">
          The vault already has a file of this name: {[found.partNumber, found.state, found.folder || 'top folder', found.checkedOutBy && `checked out by ${found.checkedOutBy}`].filter(Boolean).join(', ')}.{' '}
          <button type="button" onClick={() => void openFound()}>Open that one</button>
        </p>
      )}
      {mine?.outcome && <p className={`status ${went(mine) ? 'ok' : 'bad'}`}>{mine.outcome.message}</p>}
      {(mine?.error ?? error) && <p className="status bad" role="alert">{mine?.error ?? error}</p>}
    </div>
  )
}
