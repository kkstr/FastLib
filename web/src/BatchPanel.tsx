import { useState } from 'react'
import { api, type BatchRequest, type FastenerRequest, type FastenerType } from './api'
import { useBatchPlan, type Batch, type BatchKind } from './batch'
import { BatchStart } from './BatchStart'
import type { Busy } from './busy'
import { useRememberedFolder } from './folders'
import { Field } from './Workspace'

const KIND: BatchKind<BatchRequest> = { plan: api.batchPlan, start: api.batchStart }

/** Generates a library of the chosen type with the current settings. The batch runs in the program, so
 * reloading the page shows it still running. */
export function BatchPanel(props: {
  type: FastenerType
  request: FastenerRequest
  connected: boolean
  busy: Busy
  batch: Batch
}) {
  const { type, request, busy } = props
  const { running, occupied } = props.batch
  const [open, setOpen] = useState(false)
  const [folder, setFolder] = useRememberedFolder('batchFolder', type.page)
  const [range, setRange] = useState({ typeId: '', from: '', to: '' })
  const [includeFine, setIncludeFine] = useState(false)
  const [replace, setReplace] = useState(false)

  // The size range belongs to the type it was chosen for.
  const { from, to } = range.typeId === type.id ? range : { from: '', to: '' }
  const fine = includeFine && type.fineStandard !== null

  const wanted: BatchRequest = { template: request, includeFine: fine, fromSize: from || undefined, toSize: to || undefined }
  const planned = useBatchPlan({ batch: props.batch, kind: KIND, wanted, folder, replace, open, noun: 'part' })

  const sizeSelect = (label: string, value: string, key: 'from' | 'to', fallback: string | undefined) => (
    <Field icon="FEAT_CYLINDRICAL_FACE" label={`${label} size`}>
      <select aria-label={`${label} size`} value={value || fallback} disabled={occupied} onChange={(e) => setRange({ typeId: type.id, from, to, [key]: e.target.value })}>
        {type.sizes.map((s) => (
          <option key={s} value={s}>{label} {s}</option>
        ))}
      </select>
    </Field>
  )

  return (
    <details className="group batch" open={open || running} onToggle={(e) => setOpen(e.currentTarget.open)}>
      <summary>Batch: build a library of this type</summary>
      <div className="group-body">
      <p className="hint">
        Every size{type.needsLength ? ' and standard length' : ''} of {type.coarseStandard} with the settings above
        (grade{type.hasThread ? ', thread' : ''}, options, material), saved to one folder. Changed dimensions are not used.
      </p>

      <div>
        {sizeSelect('From', from, 'from', type.sizes[0])}
        {sizeSelect('To', to, 'to', type.sizes[type.sizes.length - 1])}
        <Field icon="STANDARD_OPEN" label="Save to folder">
          <input aria-label="Save to folder" type="text" value={folder} placeholder="C:\Fasteners" disabled={occupied} onChange={(e) => setFolder(e.target.value)} />
        </Field>
      </div>

      <div>
        {type.fineStandard && (
          <label className="check">
            <input type="checkbox" checked={includeFine} disabled={occupied} onChange={(e) => setIncludeFine(e.target.checked)} />
            Also the fine pitches ({type.fineStandard})
          </label>
        )}
        <label className="check">
          <input type="checkbox" checked={replace} disabled={occupied} onChange={(e) => setReplace(e.target.checked)} />
          Replace existing files
        </label>
      </div>

      <BatchStart batch={props.batch} planned={planned} noun="part" connected={props.connected} busy={busy} />
      </div>
    </details>
  )
}
