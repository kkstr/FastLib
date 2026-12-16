import { useEffect, useState } from 'react'
import { api, type SaveResult } from './api'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

/** Explicit "Save as" for a built part. Never saves on its own; asks before overwriting. */
export function SavePanel({ documentTitle, fileName }: { documentTitle: string; fileName: string }) {
  const [folder, setFolder] = useState('')
  const [title, setTitle] = useState(documentTitle)
  const [saving, setSaving] = useState(false)
  const [outcome, setOutcome] = useState<SaveResult | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    api.settings().then(
      (s) => setFolder((f) => f || s.outputFolder || ''),
      () => {},
    )
  }, [])

  const save = async (overwrite: boolean) => {
    setSaving(true)
    setError(null)
    try {
      const r = await api.save(title, folder, fileName, overwrite)
      if (r.status === 'Exists' && !overwrite) {
        if (window.confirm(r.message)) return await save(true)
        setOutcome({ ...r, message: 'Not saved: the part is left open, unsaved.' })
        return
      }
      setOutcome(r)
      if (r.status === 'Saved' && r.documentTitle) setTitle(r.documentTitle)
    } catch (e) {
      setError(message(e))
    } finally {
      setSaving(false)
    }
  }

  const saved = outcome?.status === 'Saved'
  return (
    <div className="save">
      <label className="grow">
        Save to folder
        <input type="text" value={folder} placeholder="C:\Fasteners" onChange={(e) => setFolder(e.target.value)} disabled={saved} />
      </label>
      <button type="button" onClick={() => void save(false)} disabled={saving || saved || folder.trim() === ''}>
        {saving ? 'Saving…' : saved ? 'Saved' : `Save as ${fileName}`}
      </button>
      {outcome && <p className={`status ${saved ? 'ok' : 'bad'}`}>{outcome.message}</p>}
      {error && <p className="status bad" role="alert">{error}</p>}
    </div>
  )
}
