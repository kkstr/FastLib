import { useState } from 'react'
import { api, type ProfileBatchRequest, type ProfileType } from './api'
import { useBatchPlan, type Batch, type BatchKind } from './batch'
import { BatchStart } from './BatchStart'
import type { Busy } from './busy'
import { useRememberedFolder } from './folders'
import { Field } from './Workspace'

const KIND: BatchKind<ProfileBatchRequest> = {
  // Testing them doesn't change what is made
  plan: (batch, folder) => api.profileBatchPlan({ ...batch, testMembers: false }, folder),
  start: api.profileBatchStart,
}

/** Saves many catalogue profiles into the standard / type folders of a weldment profiles folder. */
export function ProfileBatchPanel(props: {
  type: ProfileType
  grade: string | undefined
  connected: boolean
  busy: Busy
  batch: Batch
}) {
  const { type, grade, busy } = props
  const { running, occupied } = props.batch
  const [open, setOpen] = useState(false)
  const [folder, setFolder] = useRememberedFolder('profileFolder', 'profiles')
  const [scope, setScope] = useState<ProfileBatchRequest['scope']>('Type')
  const [replace, setReplace] = useState(false)
  const [test, setTest] = useState(false)

  const wanted: ProfileBatchRequest = { typeKey: type.key, scope, grade, testMembers: test }
  const planned = useBatchPlan({ batch: props.batch, kind: KIND, wanted, folder, replace, open, noun: 'profile' })
  const earlier = planned.plan?.earlier

  return (
    <details className="group batch" open={open || running} onToggle={(e) => setOpen(e.currentTarget.open)}>
      <summary>Batch: build a profile library</summary>
      <div className="group-body">
      <p className="hint">
        Catalogue sizes only (changed dimensions are not used), in folders by standard and type. The chosen grade applies to
        this type; other types get their usual grade.
      </p>

      <div>
        <Field icon="CONFIGURATION_TABLE" label="What">
          <select aria-label="What" value={scope} disabled={occupied} onChange={(e) => setScope(e.target.value as ProfileBatchRequest['scope'])}>
            <option value="Type">Every size of {type.label}</option>
            <option value="Region">Every type of {type.region}</option>
            <option value="All">The whole catalogue</option>
          </select>
        </Field>
        <Field icon="STANDARD_OPEN" label="Weldment profiles folder">
          <input
            aria-label="Weldment profiles folder"
            type="text"
            value={folder}
            placeholder="C:\Weldment Profiles"
            disabled={occupied}
            onChange={(e) => setFolder(e.target.value)}
          />
        </Field>
      </div>

      <div>
        <label className="check">
          <input type="checkbox" checked={replace} disabled={occupied} onChange={(e) => setReplace(e.target.checked)} />
          Replace existing files
        </label>
        <label className="check">
          <input type="checkbox" checked={test} disabled={occupied} onChange={(e) => setTest(e.target.checked)} />
          Test each file as a structural member (about twice as long)
        </label>
      </div>

      <BatchStart batch={props.batch} planned={planned} noun="profile" connected={props.connected} busy={busy}>
        {earlier && (
          <p className="status idle">
            {earlier.count} of these profiles {earlier.count === 1 ? 'is' : 'are'} there under the earlier name too, such as{' '}
            {earlier.example}. Those files stay as they are, and the new ones are made beside them.
          </p>
        )}
      </BatchStart>
      </div>
    </details>
  )
}
