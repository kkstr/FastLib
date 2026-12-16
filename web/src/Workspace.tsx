import type { ReactNode, Ref } from 'react'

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

/** PropertyManager title with the green tick (do it) and red cross (start again). */
export function PropertyHeader(props: {
  title: string
  okTitle: string
  okDisabled: boolean
  onOk: () => void
  onReset: () => void
}) {
  return (
    <header className="pm-header">
      <h2>{props.title}</h2>
      <div className="pm-actions">
        <button type="button" className="pm-ok" title={props.okTitle} aria-label={props.okTitle} disabled={props.okDisabled} onClick={props.onOk}>
          ✔
        </button>
        <button type="button" className="pm-cancel" title="Reset to the defaults" aria-label="Reset to the defaults" onClick={props.onReset}>
          ✖
        </button>
      </div>
    </header>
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
