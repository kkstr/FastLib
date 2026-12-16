import { useContext, useState, type ReactNode, type Ref } from 'react'
import { createPortal } from 'react-dom'
import { useCad } from './cad'
import { Icon } from './Icon'
import { NavigatorSlot } from './navigatorSlot'
import { PartNavigator } from './Nx'

/** The SOLIDWORKS-like working area: a PropertyManager on the left, the graphics area on the right.
 * NX's look puts its Part Navigator on the left and floats the panel over the graphics as a dialog. */
export function Workspace(props: { panel: ReactNode; panelRef?: Ref<HTMLElement>; children: ReactNode }) {
  const { panel, panelRef, children } = props
  const nx = useCad().look === 'nx'
  const [tree, setTree] = useState<HTMLElement | null>(null)
  const [title, setTitle] = useState<HTMLElement | null>(null)
  // Switching looks must not remount the panel or the drawing: the NX parts come and go around them.
  return (
    <div className="workspace">
      {nx && <PartNavigator treeRef={setTree} />}
      {nx && (
        <div className="doc-tabs">
          <span className="doc-tab"><Icon name="NX_PART_NAVIGATOR" size={16} /><span className="doc-name" ref={setTitle} /></span>
        </div>
      )}
      <aside className="property-manager" ref={panelRef}>
        {/* The tab of a docked panel, shown with Inventor's look */}
        <div className="panel-tab" aria-hidden="true"><span>Properties</span></div>
        {panel}
      </aside>
      <div className="graphics">
        <NavigatorSlot value={nx ? { tree, title } : null}>{children}</NavigatorSlot>
      </div>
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

/** A picture for a row of the Part Navigator, guessed from the feature's name. */
function featureIcon(name: string) {
  if (/thread/i.test(name)) return 'FEATURES_THREAD_WIZARD'
  if (/cut|hole/i.test(name)) return 'FEATURES_HOLE_WIZARD'
  if (/revol/i.test(name)) return 'FEATURES_REVOLVED_BOSS_BASE'
  if (/extru/i.test(name)) return 'FEATURES_EXTRUDE_BOSS'
  if (/plane|origin/i.test(name)) return 'NX_CSYS'
  return 'NX_PART_NAVIGATOR'
}

/** The part's feature tree, shown over the graphics area like the flyout FeatureManager, or in NX's Part
 * Navigator. */
export function FeatureTree({ name, features }: { name: string; features: string[] }) {
  const navigator = useContext(NavigatorSlot)
  const listed = features.filter((f) => !f.includes('___EndTag___'))
  if (navigator) {
    return (
      <>
        {navigator.title && createPortal(name, navigator.title)}
        {navigator.tree && createPortal(
          listed.map((f, i) => (
            <li key={`${i} ${f}`} className="nav-row">
              <span className="nav-name"><Icon name={featureIcon(f)} size={16} /> {f}</span>
              <span />
              <span className="nav-tick">✓</span>
            </li>
          )),
          navigator.tree,
        )}
      </>
    )
  }
  return (
    <details className="feature-tree" open>
      <summary>{name}</summary>
      <ol>
        {listed.map((f, i) => <li key={`${i} ${f}`}>{f}</li>)}
      </ol>
    </details>
  )
}
