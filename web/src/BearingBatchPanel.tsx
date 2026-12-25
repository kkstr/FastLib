import { useState } from 'react'
import { api, type BearingBatchRequest, type BearingRequest, type BearingType } from './api'
import { useBatchPlan, type Batch, type BatchKind } from './batch'
import { BatchStart } from './BatchStart'
import type { Busy } from './busy'
import { useRememberedFolder } from './folders'
import { Field } from './Workspace'

const KIND: BatchKind<BearingBatchRequest> = { plan: api.bearingBatchPlan, start: api.bearingBatchStart }

/** Every size of the chosen series, or of every series of the type, with the closure chosen above. */
export function BearingBatchPanel(props: {
  type: BearingType
  request: BearingRequest
  connected: boolean
  busy: Busy
  batch: Batch
}) {
  const { type, request, busy } = props
  const { running, occupied } = props.batch
  const [open, setOpen] = useState(false)
  const [folder, setFolder] = useRememberedFolder('bearingFolder', 'bearings')
  const [whole, setWhole] = useState(false)
  const [replace, setReplace] = useState(false)

  const { supplier, typeId, series, closure, material, internals, seals } = request

  const wanted: BearingBatchRequest = { supplier, typeId, series: whole ? undefined : series, closure, material, internals, seals }
  const planned = useBatchPlan({ batch: props.batch, kind: KIND, wanted, folder, replace, open, noun: 'part' })

  return (
    <details className="group batch" open={open || running} onToggle={(e) => setOpen(e.currentTarget.open)}>
      <summary>Batch: build a series</summary>
      <div className="group-body">
        <p className="hint">Standard sizes only, with the seals, material and detail chosen above, saved to one folder.</p>
        <Field icon="CONFIGURATION_TABLE" label="Sizes">
          <select aria-label="Sizes" value={whole ? 'type' : 'series'} disabled={occupied} onChange={(e) => setWhole(e.target.value === 'type')}>
            <option value="series">Every size of this series</option>
            {type.series.length > 1 && <option value="type">Every series of this type</option>}
          </select>
        </Field>
        <Field icon="STANDARD_OPEN" label="Save to folder">
          <input aria-label="Save to folder" type="text" value={folder} placeholder="C:\Bearings" disabled={occupied} onChange={(e) => setFolder(e.target.value)} />
        </Field>
        <label className="check">
          <input type="checkbox" checked={replace} disabled={occupied} onChange={(e) => setReplace(e.target.checked)} />
          Replace existing files
        </label>

        <BatchStart batch={props.batch} planned={planned} noun="part" connected={props.connected} busy={busy} />
      </div>
    </details>
  )
}
