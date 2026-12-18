import { useEffect, useRef, useState } from 'react'
import { api, type ProfileCsvState } from './api'
import { Group } from './Workspace'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

/** Your own profile sizes: a CSV of types and sizes put over the built-in catalogue, as the macro's "Extra sizes CSV". */
export function ProfileCsvBox({ onChanged }: { onChanged: () => void }) {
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
      setState(await api.importProfileCsv(await chosen.text()))
      onChanged()
    } catch (e) {
      setError(message(e))
    }
  }

  const clear = async () => {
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
