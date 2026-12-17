import { useContext, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { Icon } from './Icon'
import { RibbonSlot } from './ribbonSlot'

/** The buttons of one tab of the CommandManager, shown only while its page is. */
export function Ribbon({ active, children }: { active: boolean; children: ReactNode }) {
  const slot = useContext(RibbonSlot)
  return active && slot ? createPortal(children, slot) : null
}

export type Command = {
  key: string
  icon: string
  label: string
  title?: string
  pressed?: boolean
  disabled?: boolean
  onClick: () => void
}

/** A large CommandManager button: icon above its label. */
export function RibbonButton(props: Omit<Command, 'key'>) {
  return (
    <button type="button" className="rb-big" title={props.title ?? props.label} aria-pressed={props.pressed} disabled={props.disabled} onClick={props.onClick}>
      <Icon name={props.icon} />
      <span>{props.label}</span>
    </button>
  )
}

/** Small buttons stacked three high, as SOLIDWORKS does for the less used commands. */
export function RibbonStack({ commands }: { commands: Command[] }) {
  const columns: Command[][] = []
  for (let i = 0; i < commands.length; i += 3) columns.push(commands.slice(i, i + 3))
  return (
    <>
      {columns.map((column) => (
        <div className="rb-stack" key={column[0].key}>
          {column.map((c) => (
            <button key={c.key} type="button" className="rb-small" title={c.title ?? c.label} aria-pressed={c.pressed} disabled={c.disabled} onClick={c.onClick}>
              <Icon name={c.icon} size={16} />
              <span>{c.label}</span>
            </button>
          ))}
        </div>
      ))}
    </>
  )
}

/** Buttons that belong together, with a separator after them. The caption shows where the CAD system's
 * ribbon has captioned panels (Inventor). */
export function RibbonGroup({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="rb-group">
      <div className="rb-row">{children}</div>
      <span className="rb-caption" aria-hidden="true">{label}</span>
    </div>
  )
}
