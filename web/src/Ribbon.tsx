import { useContext, useEffect, useRef, useState, type ReactNode } from 'react'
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

export type Menu = {
  key: string
  icon: string
  label: string
  title?: string
  pressed?: boolean
  items: { key: string; label: string; title?: string; muted?: boolean; chosen?: boolean }[]
  onChoose: (key: string) => void
}

const MENU_WIDTH = 320

/** A small button that drops a list of commands under it, as a SOLIDWORKS flyout does. The list sits outside
 * the ribbon, which would cut it off. */
function RibbonMenu({ menu }: { menu: Menu }) {
  // Where the list drops, and in what; null while it is closed
  const [at, setAt] = useState<{ left: number; top: number; host: Element } | null>(null)
  const button = useRef<HTMLButtonElement>(null)
  const list = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (!at) return
    const close = () => setAt(null)
    const outside = (e: Event) => {
      const target = e.target as Node
      if (!list.current?.contains(target) && !button.current?.contains(target)) close()
    }
    const escape = (e: KeyboardEvent) => {
      if (e.key !== 'Escape') return
      close()
      button.current?.focus()
    }
    const ribbon = button.current?.closest('.ribbon')
    list.current?.querySelector('button')?.focus()
    document.addEventListener('pointerdown', outside)
    document.addEventListener('focusin', outside)
    document.addEventListener('keydown', escape)
    window.addEventListener('resize', close)
    ribbon?.addEventListener('scroll', close)
    return () => {
      document.removeEventListener('pointerdown', outside)
      document.removeEventListener('focusin', outside)
      document.removeEventListener('keydown', escape)
      window.removeEventListener('resize', close)
      ribbon?.removeEventListener('scroll', close)
    }
  }, [at])

  const toggle = () => {
    const from = button.current
    if (at || !from) {
      setAt(null)
      return
    }
    const box = from.getBoundingClientRect()
    setAt({ left: Math.max(0, Math.min(box.left, window.innerWidth - MENU_WIDTH - 4)), top: box.bottom, host: from.closest('.app') ?? document.body })
  }

  return (
    <>
      <button ref={button} type="button" className="rb-small" title={menu.title ?? menu.label} aria-haspopup="menu" aria-expanded={at !== null} aria-pressed={menu.pressed} onClick={toggle}>
        <Icon name={menu.icon} size={16} />
        <span>{menu.label}</span>
        <span className="rb-drop" aria-hidden="true">▾</span>
      </button>
      {at &&
        createPortal(
          <div ref={list} className="rb-menu" role="menu" aria-label={menu.label} style={{ left: at.left, top: at.top, width: MENU_WIDTH, maxHeight: window.innerHeight - at.top - 8 }}>
            {menu.items.map((i) => (
              <button
                key={i.key}
                type="button"
                role="menuitemradio"
                aria-checked={i.chosen ?? false}
                className={i.muted ? 'muted' : undefined}
                title={i.title}
                onClick={() => {
                  setAt(null)
                  menu.onChoose(i.key)
                }}
              >
                {i.label}
              </button>
            ))}
          </div>,
          at.host,
        )}
    </>
  )
}

/** Drop-down buttons stacked three high. */
export function RibbonMenus({ menus }: { menus: Menu[] }) {
  const columns: Menu[][] = []
  for (let i = 0; i < menus.length; i += 3) columns.push(menus.slice(i, i + 3))
  return (
    <>
      {columns.map((column) => (
        <div className="rb-stack" key={column[0].key}>
          {column.map((m) => (
            <RibbonMenu key={m.key} menu={m} />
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
