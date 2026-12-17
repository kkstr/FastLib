import type { ReactNode, Ref } from 'react'
import { useCad } from './cad'
import { Icon } from './Icon'

/** The working area: a PropertyManager on the left, the graphics area on the right. NX's look floats the panel
 * on the graphics as a dialog. */
export function Workspace(props: { panel: ReactNode; panelRef?: Ref<HTMLElement>; children: ReactNode }) {
  return (
    <div className="workspace">
      <aside className="property-manager" ref={props.panelRef}>{props.panel}</aside>
      <div className="graphics">{props.children}</div>
    </div>
  )
}

/** A PropertyManager row: an icon in the left column with its control beside it, as SOLIDWORKS lays them out.
 * The name shows on hover; give the control the same name as its aria-label. */
export function Field({ icon, label, unit, children }: { icon: string; label: string; unit?: string; children: ReactNode }) {
  return (
    <label className="pm-field" title={label} data-label={label}>
      <Icon name={icon} size={24} />
      <span className="pm-control">
        {children}
        {unit && <span className="pm-unit" aria-hidden="true">{unit}</span>}
      </span>
    </label>
  )
}

/** A collapsible PropertyManager group box. */
export function Group({ title, closed, children }: { title: string; closed?: boolean; children: ReactNode }) {
  return (
    <details className="group" open={!closed}>
      <summary>{title}</summary>
      <div className="group-body">{children}</div>
    </details>
  )
}

/** The box at the top of a PropertyManager: can the part be made, and is it the standard one? */
export function DesignChecker(props: {
  problems: string[]
  deviations: string[]
  /** What the part is measured against, e.g. "ISO 4017". */
  standard: string
  /** File name and the like, shown when the part can be built. */
  details: ReactNode
  /** A way out offered with a problem. */
  action?: ReactNode
}) {
  const { problems, deviations } = props
  const impossible = problems.length > 0
  const level = impossible ? 'bad' : deviations.length > 0 ? 'warn' : 'ok'
  const count = `${deviations.length} deviation${deviations.length === 1 ? '' : 's'}`
  return (
    <Group title="Design checker">
      <div className={`status ${level}`} role={impossible ? 'alert' : 'status'}>
        <strong>
          {impossible ? '✖ Not possible' : deviations.length > 0 ? `⚠ ${count} from ${props.standard}` : `✔ Matches ${props.standard}`}
        </strong>
        {(impossible || deviations.length > 0) && (
          <ul>
            {problems.map((p) => <li key={p} className="problem">{p}</li>)}
            {deviations.map((d) => <li key={d}>{d}</li>)}
          </ul>
        )}
        {props.action}
        {!impossible && <span className="hint">{props.details}</span>}
      </div>
    </Group>
  )
}

/** The part's feature tree, shown over the graphics area like the flyout FeatureManager. NX's look has none. */
export function FeatureTree({ name, features }: { name: string; features: string[] }) {
  if (useCad().look === 'nx') return null
  return (
    <details className="feature-tree" open>
      <summary>{name}</summary>
      <ol>
        {features
          .filter((f) => !f.includes('___EndTag___'))
          .map((f, i) => <li key={`${i} ${f}`}>{f}</li>)}
      </ol>
    </details>
  )
}
