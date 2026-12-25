import { useEffect, useRef, useState } from 'react'
import { api, type ProfileCsvState, type ProfileType } from './api'
import { Group } from './Workspace'
import { message } from './message'

/** Whether any row can be a size: the program keeps whatever it is given, in the place of what it had. */
const hasSizes = (text: string, types: ProfileType[]) =>
  text.split(/\r?\n/).some((line) => {
    const key = line.split(/[,;]/)[0].replaceAll('"', '').replace('\uFEFF', '').trim().toUpperCase()
    return key === '#TYPE' || types.some((t) => t.key.toUpperCase() === key)
  })

/** Your own profile sizes: a CSV of types and sizes put over the built-in catalogue, as the macro's "Extra sizes CSV". */
export function ProfileCsvBox({ types, onChanged }: { types: ProfileType[]; onChanged: () => void }) {
  const [state, setState] = useState<ProfileCsvState | null>(null)
  const [error, setError] = useState<string | null>(null)
  const file = useRef<HTMLInputElement>(null)

  useEffect(() => {
    api.profileCsv().then(setState, () => undefined)
  }, [])

  const importFile = async (chosen: File | undefined) => {
    if (!chosen) return
    setError(null)
    try {
      const text = await chosen.text()
      if (!hasSizes(text, types)) {
        setError(`${chosen.name} has no sizes in it: a row starts with a type’s key, as in Export catalogue. Nothing was changed.`)
        return
      }
      if (state?.active && !window.confirm(`Your sizes that are loaded now are replaced by the ones in ${chosen.name}. Continue?`)) return
      setState(await api.importProfileCsv(text))
      onChanged()
    } catch (e) {
      setError(message(e))
    }
  }

  const clear = async () => {
    if (!window.confirm('Remove your own sizes? They are only kept here: to use them again you need your CSV file.')) return
    setError(null)
    try {
      setState(await api.clearProfileCsv())
      onChanged()
    } catch (e) {
      setError(message(e))
    }
  }

  const exportFile = async () => {
    setError(null)
    try {
      const url = URL.createObjectURL(new Blob([await api.exportProfileCsv()], { type: 'text/csv' }))
      const link = document.createElement('a')
      link.href = url
      link.download = 'FastLib-profiles.csv'
      link.click()
      URL.revokeObjectURL(url)
    } catch (e) {
      setError(message(e))
    }
  }

  return (
    <Group title="Your own sizes" closed>
      <p className="hint">
        Add sizes or whole types from a CSV file. Export the catalogue to see the format, keep the rows you add or change, and import it
        again. A row with an existing type and size label replaces that size; a new type needs a #TYPE line first.
      </p>
      <div className="csv-buttons">
        <button type="button" onClick={() => file.current?.click()}>Import CSV…</button>
        <button type="button" onClick={() => void exportFile()}>Export catalogue</button>
        {state?.active && <button type="button" onClick={() => void clear()}>Remove my sizes</button>}
      </div>
      <input
        ref={file}
        type="file"
        accept=".csv,.txt,text/csv,text/plain"
        hidden
        aria-label="Profile sizes CSV"
        onChange={(e) => {
          void importFile(e.target.files?.[0])
          e.target.value = ''
        }}
      />
      {state?.active && state.report && <p className="status idle">{state.report}</p>}
      {error && <p className="status bad" role="alert">{error}</p>}
    </Group>
  )
}
