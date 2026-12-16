import { useEffect, useState } from 'react'
import { api, type SaveResult, type UserSettings } from './api'
import { Field } from './Workspace'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

/** Explicit "Save as" for a built part. Never saves on its own; asks before overwriting. */
export function SavePanel<T extends SaveResult>(props: {
  label: string
  fileName: string
  placeholder: string
  /** The last folder used for this kind of file. */
  remembered: keyof UserSettings
  save: (folder: string, overwrite: boolean) => Promise<T>
  onSaved?: (result: T) => void
}) {
  const { remembered } = props
  const [folder, setFolder] = useState('')
  const [saving, setSaving] = useState(false)
  const [outcome, setOutcome] = useState<SaveResult | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    api.settings().then(
      (s) => setFolder((f) => f || s[remembered] || ''),
      () => {},
    )
  }, [remembered])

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
      {outcome && <p className={`status ${saved ? 'ok' : 'bad'}`}>{outcome.message}</p>}
      {error && <p className="status bad" role="alert">{error}</p>}
    </div>
  )
}
