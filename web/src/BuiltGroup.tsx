import type { ReactNode } from 'react'
import { api, type BuildResult, type FolderSetting, type LibraryPage } from './api'
import type { Built } from './built'
import { useCad } from './cad'
import { CheckTable } from './CheckTable'
import { SavePanel } from './SavePanel'
import type { SaveCall } from './saves'
import { Group } from './Workspace'

/** The part that was built: whether it is right, the box to save it, and its measurements. Or why it wasn't built. */
export function BuiltGroup<R extends BuildResult & { fileName: string }>(props: {
  built: Built<R> | null
  error: string | null
  /** What was checked. */
  checked?: 'geometry' | 'sketch'
  /** Say the file's name beside the document's. */
  naming?: boolean
  /** Where it is saved: see `SavePanel`. */
  label?: string
  placeholder: string
  remembered: FolderSetting
  page: LibraryPage
  /** How it is saved, when that isn't the usual way. */
  save?: SaveCall
  /** Above the save box, and below it. */
  before?: ReactNode
  after?: ReactNode
}) {
  const cad = useCad().id
  const { built, checked = 'geometry' } = props
  if (props.error) return <p className="status bad" role="alert">{props.error}</p>
  if (!built) return null
  const { part } = built
  const allPass = part.checks.length > 0 && part.checks.every((c) => c.pass)
  return (
    <Group title="Result">
      <p className={`status ${allPass ? 'ok' : 'bad'}`}>
        Built <strong>{part.document}</strong>{props.naming && ` (${part.fileName})`}:{' '}
        {allPass ? `${checked} matches the core.` : `${checked} check FAILED, see below.`}
      </p>
      {part.warnings.map((w) => <p key={w} className="status idle">{w}</p>)}
      {props.before}
      <SavePanel
        key={built.id}
        id={built.id}
        label={props.label ?? 'Save to folder'}
        placeholder={props.placeholder}
        remembered={props.remembered}
        page={props.page}
        fileName={part.fileName}
        save={props.save ?? ((folder, overwrite, title) => api.save(title ?? part.document, folder, part.fileName, overwrite, props.page === 'bearings', cad))}
      />
      {props.after}
      <CheckTable checks={part.checks} />
    </Group>
  )
}
