import { useState, type ReactNode } from 'react'

/** A button in the title bar that drops a list under it. */
export function TitleMenu(props: {
  label: ReactNode
  title: string
  disabled?: boolean
  children: (close: () => void) => ReactNode
  /** Shown under the button while its list is closed. */
  below?: ReactNode
}) {
  const [shown, setShown] = useState(false)
  return (
    <div
      className="title-menu"
      onBlur={(e) => {
        if (!e.currentTarget.contains(e.relatedTarget)) setShown(false)
      }}
      onKeyDown={(e) => {
        if (e.key === 'Escape') setShown(false)
      }}
    >
      <button type="button" className="title-button" aria-haspopup="menu" aria-expanded={shown} disabled={props.disabled} title={props.title} onClick={() => setShown((s) => !s)}>
        {props.label}
        <span aria-hidden="true">▾</span>
      </button>
      {shown && !props.disabled && (
        <div className="title-list" role="menu">
          {props.children(() => setShown(false))}
        </div>
      )}
      {!shown && props.below}
    </div>
  )
}
