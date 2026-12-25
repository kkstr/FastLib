import { useState } from 'react'
import { api, type MiscBatchRequest, type MiscRequest, type MiscType } from './api'
import { useBatchPlan, type Batch, type BatchKind } from './batch'
import { BatchStart } from './BatchStart'
import type { Busy } from './busy'
import { useRememberedFolder } from './folders'
import { Field } from './Workspace'

const KIND: BatchKind<MiscBatchRequest> = { plan: api.miscBatchPlan, start: api.miscBatchStart }

/** A range of standard sizes of one type, in the material chosen above. */
export function MiscBatchPanel(props: { type: MiscType; request: MiscRequest; connected: boolean; busy: Busy; batch: Batch }) {
  const { type, request, busy } = props
  const { running, occupied } = props.batch
  const [open, setOpen] = useState(false)
  const [folder, setFolder] = useRememberedFolder('batchFolder', 'misc')
  const [range, setRange] = useState<{ typeId: string; from: string; to: string } | null>(null)
  const [replace, setReplace] = useState(false)

  // Every size of the type until a range is chosen; a new type starts again with all of them
  const sizes = type.sizes.map((s) => s.key)
  const mine = range?.typeId === type.id ? range : null
  const from = mine?.from ?? sizes[0]
  const to = mine?.to ?? sizes[sizes.length - 1]
  const material = request.material
  const typeId = type.id

  const wanted: MiscBatchRequest = { typeId, from, to, material }
  const planned = useBatchPlan({ batch: props.batch, kind: KIND, wanted, folder, replace, open, noun: 'part' })

  return (
    <details className="group batch" open={open || running} onToggle={(e) => setOpen(e.currentTarget.open)}>
      <summary>Batch: build a range of sizes</summary>
      <div className="group-body">
        <p className="hint">Standard sizes only, in the material chosen above, saved to one folder.</p>
        <Field icon="CONFIGURATION_TABLE" label="From size">
          <select aria-label="From size" value={from} disabled={occupied} onChange={(e) => setRange({ typeId, from: e.target.value, to })}>
            {type.sizes.map((s) => <option key={s.key} value={s.key}>From {s.label}</option>)}
          </select>
        </Field>
        <Field icon="CONFIGURATION_TABLE" label="To size">
          <select aria-label="To size" value={to} disabled={occupied} onChange={(e) => setRange({ typeId, from, to: e.target.value })}>
            {type.sizes.map((s) => <option key={s.key} value={s.key}>To {s.label}</option>)}
          </select>
        </Field>
        <Field icon="STANDARD_OPEN" label="Save to folder">
          <input aria-label="Save to folder" type="text" value={folder} placeholder="C:\Parts" disabled={occupied} onChange={(e) => setFolder(e.target.value)} />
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
