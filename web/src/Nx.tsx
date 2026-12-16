import { useState } from 'react'
import { Icon } from './Icon'

/* The parts of NX's window that only its look has. Every button does something: nothing is there for show. */

type Command = { icon: string; label: string; onClick: () => void; disabled?: boolean; pressed?: boolean }

/** The bar between the ribbon and the work area, with the "Menu" button NX has there. */
export function NxMenuBar({ commands }: { commands: Command[] }) {
  const [open, setOpen] = useState(false)
  return (
    <div className="nx-menu-bar">
      <div
        className="nx-menu"
        onBlur={(e) => {
          if (!e.currentTarget.contains(e.relatedTarget)) setOpen(false)
        }}
        onKeyDown={(e) => {
          if (e.key === 'Escape') setOpen(false)
        }}
      >
        <button type="button" aria-expanded={open} onClick={() => setOpen((o) => !o)}>☰ Menu ▾</button>
        {open && (
          <div className="nx-menu-list">
            {commands.map((c) => (
              <button
                key={c.label}
                type="button"
                disabled={c.disabled}
                onClick={() => {
                  setOpen(false)
                  c.onClick()
                }}
              >
                <Icon name={c.icon} size={16} />
                <span>{c.label}</span>
              </button>
            ))}
          </div>
        )}
      </div>
    </div>
  )
}

/** The icons down the left edge. */
export function NxResourceBar({ commands }: { commands: Command[] }) {
  return (
    <div className="nx-resource-bar" role="toolbar" aria-label="Resource bar" aria-orientation="vertical">
      {commands.map((c) => (
        <button key={c.label} type="button" title={c.label} aria-label={c.label} aria-pressed={c.pressed} disabled={c.disabled} onClick={c.onClick}>
          <Icon name={c.icon} size={22} />
        </button>
      ))}
    </div>
  )
}

/** The Part Navigator: the features of the part just built, in the columns NX shows. */
export function PartNavigator({ treeRef }: { treeRef: (element: HTMLElement | null) => void }) {
  return (
    <section className="part-navigator" aria-label="Part Navigator">
      <h2><Icon name="NX_PART_NAVIGATOR" size={16} /> Part Navigator</h2>
      <div className="nav-row nav-head" aria-hidden="true">
        <span>Name ▲</span><span>C.</span><span>U.</span><span>Comment</span>
      </div>
      <div className="nav-tree">
        <div className="nav-row">
          <span className="nav-name"><Icon name="NX_HISTORY" size={16} /> History Modeling Mode</span>
        </div>
        <div className="nav-row">
          <span className="nav-name"><span className="nav-dot" /> Model History</span>
        </div>
        <ol ref={treeRef} />
      </div>
    </section>
  )
}

/** The view triad in the corner of the graphics window. */
export function Triad() {
  return (
    <svg viewBox="0 0 100 100" aria-hidden="true">
      <path className="cube" d="M14 50 44 34 70 50 70 76 42 92 14 76ZM14 50 42 66 70 50M42 66V92" />
      <path stroke="#0a2a9e" fill="#0a2a9e" d="M42 62 45 18M45 8 40 22 50 23Z" />
      <path stroke="#3a9a34" fill="#3a9a34" d="M50 50 76 30M86 22 72 27 79 36Z" />
      <path stroke="#c8302c" fill="#c8302c" d="M54 70 80 84M92 90 82 78 77 89Z" />
      <text x="30" y="13">Z</text>
      <text x="90" y="21">Y</text>
      <text x="93" y="99">X</text>
    </svg>
  )
}
