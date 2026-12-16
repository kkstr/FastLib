/** A cross-section through the simplified bearing with its dimensions. The numbers are the core's. */
export function BearingDrawing(props: { bore: number; outside: number; width: number; cornerRadius: number; thrust: boolean }) {
  const { bore, outside, width, cornerRadius: r } = props
  const ri = bore / 2
  const ro = outside / 2
  const h = width / 2
  const unit = outside / 100 // everything that isn't the bearing is sized from this
  const tick = 2 * unit
  const dBore = h + 9 * unit
  const dOutside = h + 21 * unit
  const dWidth = ro + 9 * unit
  const box = [-ro - 6 * unit, -h - 6 * unit, outside + 28 * unit, width + 38 * unit]

  const dimension = (key: string, x1: number, y1: number, x2: number, y2: number) => {
    const across = y1 === y2
    return (
      <g className="dimension" key={key}>
        <line x1={x1} y1={y1} x2={x2} y2={y2} />
        {[
          [x1, y1],
          [x2, y2],
        ].map(([x, y], i) => (
          <line key={i} x1={x - (across ? 0 : tick)} y1={y - (across ? tick : 0)} x2={x + (across ? 0 : tick)} y2={y + (across ? tick : 0)} />
        ))}
      </g>
    )
  }

  return (
    <div className="drawing">
      <svg viewBox={box.join(' ')} role="img" aria-label="Cross-section with dimensions">
        <defs>
          <pattern id="bearing-hatch" patternUnits="userSpaceOnUse" width={4 * unit} height={4 * unit} patternTransform="rotate(45)">
            <rect width={4 * unit} height={4 * unit} fill="#dfe4ea" />
            <line x1="0" y1="0" x2="0" y2={4 * unit} stroke="#7b8593" strokeWidth={0.6 * unit} />
          </pattern>
        </defs>
        {[-ro, ri].map((x) => (
          <rect key={x} className="section" x={x} y={-h} width={ro - ri} height={width} rx={r} />
        ))}
        <line className="axis" x1="0" y1={-h - 4 * unit} x2="0" y2={h + 4 * unit} />
        {dimension('d', -ri, dBore, ri, dBore)}
        {dimension('D', -ro, dOutside, ro, dOutside)}
        {dimension('B', dWidth, -h, dWidth, h)}
        <g fontSize={6.5 * unit}>
          <text x="0" y={dBore - 1.5 * unit}>d {bore}</text>
          <text x="0" y={dOutside - 1.5 * unit}>D {outside}</text>
          <text transform={`translate(${dWidth + 7 * unit} 0) rotate(-90)`}>
            {props.thrust ? 'H' : 'B'} {width}
          </text>
          <text x="0" y={dOutside + 9 * unit}>r {r}</text>
        </g>
      </svg>
    </div>
  )
}
