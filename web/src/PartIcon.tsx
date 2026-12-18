import type { ReactNode } from 'react'

// One picture per kind of part, drawn for this program: the CAD systems have a single bolt, nut and washer
// icon each, which can't tell the types apart. Colours are the classes in index.css, so each look can tint
// them. Drawn on a 32 x 32 box and legible at 16.

const body = (d: string, kind = 'pi-steel') => <path className={kind} d={d} />
const detail = (d: string) => <path className="pi-detail" d={d} />
const accent = (d: string) => <path className="pi-accent" d={d} />
const badge = (text: string, x = 27, y = 30) => <text className="pi-text" x={x} y={y}>{text}</text>

/** A threaded shank from `top` down to its chamfered tip, threaded from `from`. */
function shank(top: number, from: number) {
  const threads: string[] = []
  for (let y = from + 1; y <= 26; y += 3.5) threads.push(`M11.5 ${y + 2}L20.5 ${y}`)
  return (
    <>
      {from > top && body(`M11.5 ${top}H20.5V${from}H11.5Z`)}
      {body(`M11.5 ${from}H20.5V28L18.5 30H13.5L11.5 28Z`, 'pi-shade')}
      {detail(threads.join(''))}
    </>
  )
}

function hexScrew(partThread: boolean, gradeC: boolean) {
  const kind = gradeC ? 'pi-rough' : 'pi-steel'
  return (
    <>
      {shank(11, partThread ? 21 : 11)}
      {body('M7 4L9 2H23L25 4V11H7Z', kind)}
      {detail('M11.5 2V11M20.5 2V11')}
      {gradeC && badge('C')}
    </>
  )
}

/** A socket head screw: its head, then the hexagon recess picked out. */
function socketScrew(head: ReactNode, neck: number, socketTop: number) {
  return (
    <>
      {shank(neck, neck)}
      {head}
      {accent(`M12.5 ${socketTop}H19.5V${socketTop + 4}L16 ${socketTop + 6}L12.5 ${socketTop + 4}Z`)}
    </>
  )
}

/** A set screw, told apart by its point. */
function setScrew(point: string) {
  return (
    <>
      {body('M9.5 4L11.5 2H20.5L22.5 4V16H9.5Z')}
      {detail('M9.5 10L22.5 8M9.5 14L22.5 12')}
      {accent('M12.5 2H19.5V5L16 7L12.5 5Z')}
      {body(point, 'pi-accent')}
    </>
  )
}

/** A nut seen from a little above, `height` tall. */
function nut(height: number, extra?: { flange?: boolean; insert?: boolean; gradeC?: boolean }) {
  const kind = extra?.gradeC ? 'pi-rough' : 'pi-steel'
  const top = (32 - height - 10) / 2 + (extra?.insert ? 2 : 0) - (extra?.flange ? 2 : 0)
  const mid = top + 5
  const low = top + 10
  return (
    <>
      {extra?.flange && <ellipse className={kind} cx="16" cy={mid + height + 2} rx="15" ry="6.5" />}
      {body(`M3 ${mid}V${mid + height}L9.5 ${low + height}H22.5L29 ${mid + height}V${mid}Z`, 'pi-shade')}
      {detail(`M9.5 ${low}V${low + height}M22.5 ${low}V${low + height}`)}
      {body(`M3 ${mid}L9.5 ${top}H22.5L29 ${mid}L22.5 ${low}H9.5Z`, kind)}
      {extra?.insert && <ellipse className="pi-nylon" cx="16" cy={mid - 2} rx="9" ry="4.5" />}
      <ellipse className="pi-hole" cx="16" cy={mid - (extra?.insert ? 2 : 0)} rx="5.5" ry="2.6" />
      {extra?.gradeC && badge('C')}
    </>
  )
}

/** A washer lying at a slant: outside and hole radius, and thickness. */
function washer(outer: number, hole: number, thick: number, chamfer = false) {
  const tilt = 0.6
  const cy = 16 - thick / 2
  return (
    <>
      <path className="pi-shade" d={`M${16 - outer} ${cy}v${thick}a${outer} ${outer * tilt} 0 0 0 ${outer * 2} 0v${-thick}Z`} />
      <ellipse className="pi-steel" cx="16" cy={cy} rx={outer} ry={outer * tilt} />
      {chamfer && <ellipse className="pi-mark" cx="16" cy={cy} rx={outer - 2} ry={(outer - 2) * tilt} />}
      <ellipse className="pi-hole" cx="16" cy={cy} rx={hole} ry={hole * tilt} />
    </>
  )
}

function pin(kind: string) {
  return body('M11 5L13.5 2H18.5L21 5V27L18.5 30H13.5L11 27Z', kind)
}

/** A rolling bearing cut through: outer ring above, inner ring below. */
function section(element: ReactNode) {
  return (
    <>
      {body('M4 3H28V10H4Z')}
      {body('M4 22H28V29H4Z')}
      {element}
    </>
  )
}

/** A ball bearing closed on the side we look at. */
function closed(kind: string, gap: number) {
  return section(<path className={kind} d={`M8 10H24V${22 - gap}H8Z`} />)
}

/** A weldment section with the region's letters beside it. */
function profile(shape: string, letters: string) {
  return (
    <>
      {body(shape)}
      {badge(letters, 31, 30)}
    </>
  )
}

/** A toothed wheel about (16, 16): `teeth` flat-topped teeth, turned by `lean` radians across their height. */
function cog(teeth: number, outer: number, root: number, lean = 0) {
  const at = (r: number, a: number) => `${(16 + r * Math.cos(a)).toFixed(1)} ${(16 + r * Math.sin(a)).toFixed(1)}`
  const step = (2 * Math.PI) / teeth
  const points = Array.from({ length: teeth }, (_, i) => {
    const a = i * step
    return [at(root, a - 0.32 * step), at(outer, a - 0.17 * step + lean), at(outer, a + 0.17 * step + lean), at(root, a + 0.32 * step)].join('L')
  })
  return `M${points.join('L')}Z`
}

const ICONS: Record<string, () => ReactNode> = {
  spur: () => (
    <>
      {body(cog(10, 15, 11))}
      <circle className="pi-hole" cx="16" cy="16" r="4.5" />
    </>
  ),
  helical: () => (
    <>
      {body(cog(10, 15, 11, 0.22))}
      {detail('M13 6L17 3M22 9L27 9M25 18L28 23')}
      <circle className="pi-hole" cx="16" cy="16" r="4.5" />
    </>
  ),
  internal: () => (
    <>
      <circle className="pi-steel" cx="16" cy="16" r="15" />
      <path className="pi-hole" d={cog(12, 11, 8)} />
    </>
  ),
  rack: () => (
    <>
      {body('M2 25V17H4L6 11H9L11 17H13L15 11H18L20 17H22L24 11H27L29 17H30V25Z')}
      {detail('M2 14H30')}
    </>
  ),
  worm: () => (
    <>
      {body('M2 13H5V19H2ZM27 13H30V19H27Z', 'pi-shade')}
      {body('M5 9H27V23H5Z')}
      {accent('M7 9H10L14 23H11ZM15 9H18L22 23H19Z')}
    </>
  ),
  wheel: () => (
    <>
      {body(cog(12, 12, 9))}
      <circle className="pi-hole" cx="16" cy="16" r="3.5" />
      {accent('M2 26H30V31H2Z')}
    </>
  ),
  iso4017: () => hexScrew(false, false),
  iso4014: () => hexScrew(true, false),
  iso4018: () => hexScrew(false, true),
  iso4016: () => hexScrew(true, true),
  iso4162: () => (
    <>
      {shank(13, 13)}
      {body('M9 4L11 2H21L23 4V9H9Z')}
      {detail('M13 2V9M19 2V9')}
      {body('M9 9H23L28 12V14H4V12Z')}
    </>
  ),

  catalogue: () => (
    <>
      {body('M5 4H21L25 8V28H5Z')}
      {detail('M9 10H21M9 15H17M9 20H14')}
      <circle className="pi-accent" cx="21" cy="20" r="6" />
      <path className="pi-mark" d="M25 24L30 29" />
    </>
  ),
  iso4762: () => socketScrew(body('M8 4L10 2H22L24 4V13H8Z'), 13, 2),
  iso10642: () => socketScrew(body('M3 4H29V6L20.5 13H11.5L3 6Z'), 13, 4),
  'iso7380-1': () => socketScrew(body('M5 12C5 6 10 3 16 3S27 6 27 12Z'), 12, 3),
  'iso7380-2': () => socketScrew(
    <>
      {body('M7 10C7 5 11 3 16 3S25 5 25 10Z')}
      {body('M3 10H29V14H3Z')}
    </>, 14, 3),

  iso4026: () => setScrew('M9.5 16H22.5L19 28H13Z'),
  iso4027: () => setScrew('M9.5 16H22.5L16 31Z'),
  iso4028: () => setScrew('M9.5 16H22.5L19.5 19V30H12.5V19Z'),
  iso4029: () => setScrew('M9.5 16H22.5L22 30H19Q16 18 13 30H10Z'),

  iso4032: () => nut(9),
  iso4035: () => nut(4),
  iso4033: () => nut(15),
  iso4034: () => nut(9, { gradeC: true }),
  iso4161: () => nut(8, { flange: true }),
  iso7040: () => nut(10, { insert: true }),

  iso7089: () => washer(12, 5.5, 3),
  iso7090: () => washer(12, 5.5, 3, true),
  iso7092: () => washer(10, 5, 3),
  iso7093: () => washer(15, 5.5, 3),
  iso7094: () => washer(15, 3, 6),

  iso2338: () => pin('pi-steel'),
  iso8734: () => (
    <>
      {pin('pi-rough')}
      {badge('H', 28)}
    </>
  ),

  // External circlip: lugs outside the ring. Internal: lugs inside it.
  din471: () => (
    <>
      {body('M13 27.5C7 26.5 3 21 3 15C3 8 9 3 16 3S29 8 29 15C29 21 25 26.5 19 27.5L18 23C22 22 24 19 24 15.5C24 11.5 20.5 9 16 9S8 11.5 8 15.5C8 19 10 22 14 23Z')}
      <circle className="pi-accent" cx="11" cy="27" r="3.5" />
      <circle className="pi-accent" cx="21" cy="27" r="3.5" />
      <circle className="pi-hole" cx="11" cy="27" r="1.2" />
      <circle className="pi-hole" cx="21" cy="27" r="1.2" />
    </>
  ),
  din472: () => (
    <>
      {body('M13 29C7 28 3 22 3 16C3 9 9 3 16 3S29 9 29 16C29 22 25 28 19 29L18 24.5C22 23.5 24 20 24 16.5C24 12 20.5 9 16 9S8 12 8 16.5C8 20 10 23.5 14 24.5Z')}
      <circle className="pi-accent" cx="12" cy="21.5" r="3.5" />
      <circle className="pi-accent" cx="20" cy="21.5" r="3.5" />
      <circle className="pi-hole" cx="12" cy="21.5" r="1.2" />
      <circle className="pi-hole" cx="20" cy="21.5" r="1.2" />
    </>
  ),
  iso3601: () => (
    <>
      <path className="pi-rubber" fillRule="evenodd" d="M16 2a14 14 0 1 0 0 28a14 14 0 1 0 0 -28ZM16 8a8 8 0 1 1 0 16a8 8 0 1 1 0 -16Z" />
      {detail('M7 13C8 9 11 7 14 6')}
    </>
  ),
  // The two halves of a lip seal's section
  iso6194: () => (
    <>
      {body('M2 4H14V10H8V22H14V24L10 28H2Z', 'pi-rubber')}
      {body('M30 4H18V10H24V22H18V24L22 28H30Z', 'pi-rubber')}
      <circle className="pi-accent" cx="11.5" cy="20" r="2.2" />
      <circle className="pi-accent" cx="20.5" cy="20" r="2.2" />
    </>
  ),

  'deep-groove': () => section(<circle className="pi-accent" cx="16" cy="16" r="7.5" />),
  'angular-contact': () => (
    <>
      {body('M4 3H28V14L23 10H4Z')}
      {body('M4 29H28V22H9L4 18Z')}
      <circle className="pi-accent" cx="16" cy="16" r="7" />
      {detail('M9 24L23 8')}
    </>
  ),
  'cylindrical-nu': () => section(body('M9 10H23V22H9Z', 'pi-accent')),
  thrust: () => (
    <>
      {body('M2 4H30V10H2Z')}
      {body('M2 22H30V28H2Z')}
      <circle className="pi-accent" cx="7.5" cy="16" r="5" />
      <circle className="pi-accent" cx="16" cy="16" r="5" />
      <circle className="pi-accent" cx="24.5" cy="16" r="5" />
    </>
  ),

  open: () => section(<circle className="pi-accent" cx="16" cy="16" r="6" />),
  shields: () => closed('pi-shade', 2.5),
  seals: () => closed('pi-rubber', 0),
  noncontact: () => closed('pi-rubber', 4),

  'region-au': () => profile('M3 3H23V7H15.5V22H23V26H3V22H10.5V7H3Z', 'AS'),
  'region-eu': () => profile('M4 3H22V8H10V21H22V26H4Z', 'EN'),
  'region-us': () => profile('M4 3H10V20H24V26H4Z', 'US'),
  'region-own': () => profile('M5 3H21V8H12V12H19V17H12V26H5Z', 'IN'),
  'region-al': () => (
    <>
      {profile('M2 2H9V5H7L11 9H15L19 5H17V2H24V9H21V7L17 11V15L21 19V17H24V24H17V21H19L15 17H11L7 21H9V24H2V17H5V19L9 15V11L5 7V9H2Z', 'AL')}
    </>
  ),
  'tool-fit': () => (
    <>
      {body('M3 4H15V28H3Z')}
      {body('M17 9H29V28H17Z', 'pi-accent')}
      {detail('M2 18H30')}
    </>
  ),
  'tool-joint': () => (
    <>
      {body('M5 3H27V9H5Z')}
      {body('M7 9H25V17H7Z', 'pi-accent')}
      {body('M7 17H25V23H7Z', 'pi-accent')}
      {body('M13 9H19V29H13Z', 'pi-shade')}
    </>
  ),
  'tool-hole': () => (
    <>
      {body('M3 6H29V26H3Z')}
      {body('M11 6H21V26H11Z', 'pi-hole')}
      {detail('M11 16H21')}
    </>
  ),
  'macro-assembly': () => (
    <>
      {body('M3 13H18V29H3Z')}
      {body('M13 3H29V20H13Z', 'pi-accent')}
    </>
  ),
  'macro-custom-properties': () => (
    <>
      {body('M3 3H17L29 16L16 29L3 17Z')}
      {body('M7 7H12V12H7Z', 'pi-accent')}
    </>
  ),
  'macro-cut-list': () => (
    <>
      {body('M4 3H28V29H4Z')}
      {detail('M13 9H24M13 16H24M13 23H24')}
      {accent('M7 7H11V11H7ZM7 14H11V18H7ZM7 21H11V25H7Z')}
    </>
  ),
  'macro-developers': () => <path className="pi-mark" d="M11 8L3 16L11 24M21 8L29 16L21 24M19 5L13 27" />,
  'macro-drawing': () => (
    <>
      {body('M3 5H29V27H3Z')}
      {detail('M7 9H18V18H7Z')}
      {accent('M17 20H29V27H17Z')}
    </>
  ),
  'macro-frame': () => (
    <>
      {body('M4 4H11V29H4Z')}
      {body('M11 4H29V11H11Z', 'pi-shade')}
      {accent('M11 11H19L11 19Z')}
    </>
  ),
  'macro-geometry': () => (
    <>
      {body('M16 3L28 9L16 15L4 9Z', 'pi-accent')}
      {body('M4 9L16 15V29L4 23Z')}
      {body('M28 9L16 15V29L28 23Z', 'pi-shade')}
    </>
  ),
  'macro-import-export': () => (
    <>
      {body('M3 7H19V3L29 10L19 17V13H3Z', 'pi-accent')}
      {body('M29 19H13V15L3 22L13 29V25H29Z')}
    </>
  ),
  'macro-materials': () => (
    <>
      {body('M4 4H28V28H4Z')}
      {detail('M4 14L14 4M4 24L24 4M10 28L28 10M20 28L28 20')}
      {accent('M19 19H28V28H19Z')}
    </>
  ),
  'macro-model': () => (
    <>
      {body('M3 10H22V29H3Z')}
      {body('M3 10L10 3H29L22 10Z', 'pi-shade')}
      {body('M22 10L29 3V22L22 29Z', 'pi-shade')}
      {body('M12.5 14.5A5 5 0 1 0 12.6 14.5Z', 'pi-accent')}
    </>
  ),
  'macro-motion-study': () => (
    <>
      {body('M16 3A13 13 0 1 0 16.1 3Z')}
      {body('M12 9L24 16L12 23Z', 'pi-accent')}
    </>
  ),
  'macro-options': () => (
    <>
      {body('M13 3H19L20 8L25 6L29 11L25 14L29 19L25 25L20 23L19 29H13L12 23L7 25L3 19L7 16L3 11L7 6L12 8Z')}
      {body('M16 11.5A4.5 4.5 0 1 0 16.1 11.5Z', 'pi-accent')}
    </>
  ),
  'macro-part': () => (
    <>
      {body('M5 3H15V19H29V29H5Z')}
      {accent('M5 3H15V8H5Z')}
    </>
  ),
  'macro-performance': () => (
    <>
      {body('M3 25A13 13 0 0 1 29 25Z')}
      <path className="pi-mark" d="M16 24L23 15" />
    </>
  ),
  'macro-security': () => (
    <>
      <path className="pi-mark" d="M10 15V10A6 6 0 0 1 22 10V15" />
      {body('M6 14H26V29H6Z', 'pi-accent')}
      {body('M14 19H18V25H14Z', 'pi-shade')}
    </>
  ),
}

export function PartIcon({ id, size }: { id: string; size: number }) {
  return (
    <svg className="icon part-icon" width={size} height={size} viewBox="0 0 32 32" aria-hidden="true">
      {ICONS[id]?.() ?? body('M6 6H26V26H6Z')}
    </svg>
  )
}
