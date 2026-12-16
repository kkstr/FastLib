/** The view triad in the corner of NX's graphics window. */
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
