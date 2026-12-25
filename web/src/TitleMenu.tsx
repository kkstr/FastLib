import { useEffect, useRef, useState, type ReactNode } from 'react'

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
  const menu = useRef<HTMLDivElement>(null)
  // A click beside it closes it. One on plain text in it doesn't, though it takes the focus from a box in it.
  useEffect(() => {
    if (!shown) return
    const outside = (e: PointerEvent) => {
      if (e.target instanceof Node && !menu.current?.contains(e.target)) setShown(false)
    }
    document.addEventListener('pointerdown', outside)
    return () => document.removeEventListener('pointerdown', outside)
  }, [shown])

  return (
    <div
      ref={menu}
      className="title-menu"
      onBlur={(e) => {
        if (e.relatedTarget && !e.currentTarget.contains(e.relatedTarget)) setShown(false)
      }}
      onKeyDown={(e) => {
        if (e.key !== 'Escape' || !shown) return
        e.stopPropagation()
        setShown(false)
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
