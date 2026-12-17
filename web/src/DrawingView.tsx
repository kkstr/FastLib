import { memo, useEffect, useId, useRef, useState, type PointerEvent } from 'react'
import type { DrawingSheet } from './api'
import { useCad } from './cad'
import { Icon } from './Icon'
import { Triad } from './Nx'

type View = { zoom: number; x: number; y: number }

const FIT: View = { zoom: 1, x: 0, y: 0 }

/** The part's 2D drawing on its sheet. Every line and dimension comes from the program; this only
 * draws them, with pan (drag) and zoom (wheel). */
export function DrawingView({ sheet, empty }: { sheet: DrawingSheet | null; empty?: string }) {
  const [view, setView] = useState(FIT)
  const nx = useCad().look === 'nx'
  // Every tab keeps its own sheet: a shared id would point at the pattern on a hidden one, which doesn't paint.
  const hatch = `hatch${useId().replace(/\W/g, '')}`
  const area = useRef<HTMLDivElement>(null)
  const drag = useRef<{ x: number; y: number } | null>(null)

  useEffect(() => {
    const element = area.current
    if (!element) return
    // Zoom about the pointer. Not an onWheel prop: that one can't stop the page scrolling.
    const wheel = (e: globalThis.WheelEvent) => {
      e.preventDefault()
      const box = element.getBoundingClientRect()
      const px = e.clientX - box.left - box.width / 2
      const py = e.clientY - box.top - box.height / 2
      setView((v) => {
        const zoom = Math.min(8, Math.max(0.5, v.zoom * (e.deltaY < 0 ? 1.15 : 1 / 1.15)))
        const scale = zoom / v.zoom
        return { zoom, x: px - (px - v.x) * scale, y: py - (py - v.y) * scale }
      })
    }
    element.addEventListener('wheel', wheel, { passive: false })
    return () => element.removeEventListener('wheel', wheel)
  }, [])

  const down = (e: PointerEvent<HTMLDivElement>) => {
    drag.current = { x: e.clientX - view.x, y: e.clientY - view.y }
    e.currentTarget.setPointerCapture(e.pointerId)
  }
  const move = (e: PointerEvent<HTMLDivElement>) => {
    const from = drag.current
    if (from) setView((v) => ({ ...v, x: e.clientX - from.x, y: e.clientY - from.y }))
  }
  const up = () => {
    drag.current = null
  }

  const zoomBy = (factor: number) => setView((v) => ({ ...v, zoom: Math.min(8, Math.max(0.5, v.zoom * factor)) }))

  return (
    <>
      <div className="sheet-area" ref={area} onPointerDown={down} onPointerMove={move} onPointerUp={up} onPointerCancel={up} onDoubleClick={() => setView(FIT)}>
        {sheet ? (
          <svg
            className="sheet"
            viewBox={`0 0 ${sheet.width} ${sheet.height}`}
            style={{ transform: `translate(${view.x}px, ${view.y}px) scale(${view.zoom})` }}
            role="img"
            aria-label="Technical drawing of the part"
          >
            <SheetContent sheet={sheet} hatch={hatch} />
          </svg>
        ) : (
          <p className="sheet-empty">{empty ?? 'The drawing appears once the settings are valid.'}</p>
        )}
      </div>
      {/* Inventor's ViewCube or NX's triad: a drawing has only its front, so either fits the sheet */}
      <button type="button" className="view-cube" title="Front view: fit the sheet" onClick={() => setView(FIT)}>{nx ? <Triad /> : 'FRONT'}</button>
      <div className="view-tools" role="toolbar" aria-label="View">
        <button type="button" title="Zoom to fit (or double-click the sheet)" onClick={() => setView(FIT)}>
          <Icon name="I3DVIEW_ZOOM_FIT" size={20} />
        </button>
        <button type="button" title="Zoom in" onClick={() => zoomBy(1.25)}>+</button>
        <button type="button" title="Zoom out" onClick={() => zoomBy(1 / 1.25)}>−</button>
        <button type="button" title="Print the drawing (or save it as PDF)" onClick={() => window.print()} disabled={!sheet}>
          <Icon name="STANDARD_PRINT" size={20} />
        </button>
      </div>
    </>
  )
}

/** Everything on the sheet. Kept apart so panning and zooming, which only move the sheet, don't redraw it. */
const SheetContent = memo(function SheetContent({ sheet, hatch }: { sheet: DrawingSheet; hatch: string }) {
  const cad = useCad()
  return (
    <>
      <defs>
        <pattern id={hatch} width="2.4" height="2.4" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
          <line x1="0" y1="0" x2="0" y2="2.4" />
        </pattern>
      </defs>
      <rect className="paper" width={sheet.width} height={sheet.height} />
      {/* The logo of the CAD system that builds the part, in the template's box over the title. NX builds
          nothing yet: its look shows NX's own, from before the Designcenter name. */}
      <image
        href={cad.look === 'nx' ? '/api/cad/logo/nx-classic' : `/api/cad/logo?cad=${cad.id}`}
        x={sheet.logoBox.x + sheet.logoBox.width * 0.1}
        y={sheet.logoBox.y + sheet.logoBox.height * 0.15}
        width={sheet.logoBox.width * 0.8}
        height={sheet.logoBox.height * 0.7}
        preserveAspectRatio="xMidYMid meet"
      />
      {sheet.paths.map((p, i) => (
        <path key={i} className={p.style.toLowerCase()} d={p.data} style={p.style === 'Section' ? { fill: `url(#${hatch})` } : undefined} />
      ))}
      {sheet.texts.map((t, i) => (
        <text
          key={i}
          x={t.x}
          y={t.y}
          fontSize={t.size}
          textAnchor={t.anchor}
          fontWeight={t.bold ? 700 : undefined}
          transform={t.rotate ? `rotate(${t.rotate} ${t.x} ${t.y})` : undefined}
        >
          {t.text}
        </text>
      ))}
    </>
  )
})
