import type { PlanePoint, ProfilePreviewLoop } from './api'

/** The cross-section as the sketch will draw it: material filled, construction dashed, pierce points. */
export function SectionView({ loops, points }: { loops: ProfilePreviewLoop[]; points: PlanePoint[] }) {
  const all = loops.flatMap((l) => l.points)
  if (all.length === 0) return <svg className="section-view" aria-label="No preview" />

  const xs = all.map((p) => p.x)
  const ys = all.map((p) => -p.y) // SVG y runs down
  const size = Math.max(Math.max(...xs) - Math.min(...xs), Math.max(...ys) - Math.min(...ys))
  const pad = size * 0.08
  const box = [Math.min(...xs) - pad, Math.min(...ys) - pad, Math.max(...xs) - Math.min(...xs) + 2 * pad, Math.max(...ys) - Math.min(...ys) + 2 * pad]
  const path = (l: ProfilePreviewLoop) => `M${l.points.map((p) => `${p.x} ${-p.y}`).join('L')}Z`
  const dot = size * 0.012

  return (
    <svg className="section-view" viewBox={box.join(' ')} role="img" aria-label="Cross-section preview">
      <path className="material" d={loops.filter((l) => !l.construction).map(path).join(' ')} fillRule="evenodd" />
      {loops.filter((l) => l.construction).map((l, i) => (
        <path key={i} className="construction" d={path(l)} />
      ))}
      {points.map((p, i) => (
        <circle key={i} className="pierce" cx={p.x} cy={-p.y} r={dot} />
      ))}
    </svg>
  )
}
