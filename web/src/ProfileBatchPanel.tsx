import { useEffect, useState } from 'react'
import { api, type BatchPlan, type ProfileBatchRequest, type ProfileType } from './api'
import type { Batch } from './batch'
import { BatchReport } from './BatchReport'
import { PdmPlanLine } from './PdmPlanLine'
import type { Busy } from './busy'
import { useRememberedFolder } from './folders'
import { Field } from './Workspace'
import { message } from './message'

/** Saves many catalogue profiles into the standard / type folders of a weldment profiles folder. */
export function ProfileBatchPanel(props: {
  type: ProfileType
  grade: string | undefined
  connected: boolean
  busy: Busy
  batch: Batch
}) {
  const { type, grade, busy } = props
  const { progress, setProgress, running } = props.batch
  const [open, setOpen] = useState(false)
  const [folder, setFolder] = useRememberedFolder('profileFolder', 'profiles')
  const [scope, setScope] = useState<ProfileBatchRequest['scope']>('Type')
  const [replace, setReplace] = useState(false)
  const [test, setTest] = useState(false)
  const [plan, setPlan] = useState<BatchPlan | null>(null)
  const [error, setError] = useState<string | null>(null)

  // What the batch would do, kept up to date while the panel is open
  useEffect(() => {
    if (!open || running) return
    let active = true
    const timer = setTimeout(() => {
      api.profileBatchPlan({ typeKey: type.key, scope, grade, testMembers: false }, folder).then(
        (p) => {
          if (active) setPlan(p)
        },
        () => {
          if (active) setPlan(null)
        },
      )
    }, 250)
    return () => {
      active = false
      clearTimeout(timer)
    }
  }, [open, running, type.key, scope, grade, folder, progress?.done])

  const existing = plan?.folder ? plan.folder.replaceable + plan.folder.readOnly : 0
  const count = plan?.folder ? plan.folder.new + (replace ? plan.folder.replaceable : 0) : 0

  const start = async () => {
    if (replace && plan?.folder && plan.folder.replaceable > 0) {
      const question =
        `${plan.folder.replaceable} profile(s) with the same names already in\n${folder}\nwill be replaced ` +
        '(read-only / checked-in files are left alone).\n\nContinue?'
      if (!window.confirm(question)) return
    }
    setError(null)
    try {
      setProgress((await api.profileBatchStart({ typeKey: type.key, scope, grade, testMembers: test }, folder, replace)).progress)
    } catch (e) {
      setError(message(e))
    }
  }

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
          <select aria-label="What" value={scope} disabled={running} onChange={(e) => setScope(e.target.value as ProfileBatchRequest['scope'])}>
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
            disabled={running}
            onChange={(e) => setFolder(e.target.value)}
          />
        </Field>
      </div>

      <div>
        <label className="check">
          <input type="checkbox" checked={replace} disabled={running} onChange={(e) => setReplace(e.target.checked)} />
          Replace existing files
        </label>
        <label className="check">
          <input type="checkbox" checked={test} disabled={running} onChange={(e) => setTest(e.target.checked)} />
          Test each file as a structural member (about twice as long)
        </label>
      </div>

      {!running && plan && (
        <p className="status idle">
          {plan.total} profiles
          {plan.folder
            ? `. In this folder: ${plan.folder.new} new, ${existing} already there${
                plan.folder.readOnly > 0 ? ` (${plan.folder.readOnly} read-only, never replaced)` : ''
              }.`
            : '. Enter the full path of an existing folder.'}
        </p>
      )}

      {!running && plan?.earlier && (
        <p className="status idle">
          {plan.earlier.count} of these profiles {plan.earlier.count === 1 ? 'is' : 'are'} there under the earlier name too, such as{' '}
          {plan.earlier.example}. Those files stay as they are, and the new ones are made beside them.
        </p>
      )}

      {!running && plan && <PdmPlanLine plan={plan} />}

      {!running && (
        <button type="button" className="primary" onClick={() => void start()} disabled={!props.connected || busy !== null || count === 0}>
          Build and save {count} profile{count === 1 ? '' : 's'}
        </button>
      )}
      {error && <p className="status bad" role="alert">{error}</p>}

      <BatchReport batch={props.batch} />
      </div>
    </details>
  )
}
