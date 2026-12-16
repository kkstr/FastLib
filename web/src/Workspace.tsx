import type { ReactNode, Ref } from 'react'
import { Icon } from './Icon'

/** The SOLIDWORKS-like working area: a PropertyManager on the left, the graphics area on the right. */
export function Workspace(props: { panel: ReactNode; panelRef?: Ref<HTMLElement>; children: ReactNode }) {
  const { panel, panelRef, children } = props
  return (
    <div className="workspace">
      <aside className="property-manager" ref={panelRef}>{panel}</aside>
      <div className="graphics">{children}</div>
    </div>
  )
}

/** PropertyManager title, with the green tick (do it) and red cross (start again) under it. */
export function PropertyHeader(props: {
  icon: string
  title: string
  okTitle: string
  okDisabled: boolean
  onOk: () => void
  onReset: () => void
}) {
  return (
    <header className="pm-header">
      <div className="pm-title">
        <Icon name={props.icon} size={22} />
        <h2>{props.title}</h2>
      </div>
      <div className="pm-actions">
        <button type="button" className="pm-ok" title={props.okTitle} aria-label={props.okTitle} disabled={props.okDisabled} onClick={props.onOk}>
          <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M1.5 8.5 4 6.5 6 9 13.5 1.5 15 3.5 6 14.5z" /></svg>
        </button>
        <button type="button" className="pm-cancel" title="Reset to the defaults" aria-label="Reset to the defaults" onClick={props.onReset}>
          <svg viewBox="0 0 16 16" aria-hidden="true"><path d="M1.5 3.5 3.5 1.5 8 5.8l4.5-4.3 2 2L10.2 8l4.3 4.5-2 2L8 10.2l-4.5 4.3-2-2L5.8 8z" /></svg>
        </button>
      </div>
    </header>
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

/** The part's feature tree, shown over the graphics area like the flyout FeatureManager. */
export function FeatureTree({ name, features }: { name: string; features: string[] }) {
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
