import { useState } from 'react'
import { useCad } from './cad'
import { PartIcon } from './PartIcon'

/** An icon out of a CAD system installed on this PC, the one the page is dressed as, served by the program
 * (nothing of theirs is shipped with it). All are asked for by their SOLIDWORKS names. A plain square stands
 * in when there isn't one. A name starting "part:" is a picture of a kind of part (see PartPicture). */
export function Icon({ name, size = 32 }: { name: string; size?: number }) {
  const cad = useCad()
  const src = `/api/icons/${name}?look=${cad.look}`
  const [missing, setMissing] = useState('')
  if (name.startsWith('part:')) return <PartPicture id={name.slice(5)} size={size} />
  return missing === src ? (
    <svg className="icon missing" width={size} height={size} viewBox="0 0 32 32" aria-hidden="true">
      <rect x="6" y="6" width="20" height="20" rx="3" />
    </svg>
  ) : (
    <img className={name.startsWith('TBSTC_') && cad.look === 'solidworks' ? 'icon padded' : 'icon'} src={src} width={size} height={size} alt="" onError={() => setMissing(src)} />
  )
}

// Toolbox draws these the same as their plain neighbours, so they get a letter
const LETTERS: Record<string, string> = { iso4018: 'C', iso4016: 'C', iso4034: 'C', iso8734: 'H' }

/** A kind of part: SOLIDWORKS Toolbox's own picture of it in the SOLIDWORKS look, read from this PC, else the
 * program's drawing (the other looks' installs have none, and Toolbox not every type). */
function PartPicture({ id, size }: { id: string; size: number }) {
  const cad = useCad()
  const [missing, setMissing] = useState('')
  if (cad.look !== 'solidworks' || missing === id) return <PartIcon id={id} size={size} />
  return (
    <span className="icon part-picture" style={{ width: size, height: size }}>
      <img src={`/api/part-pictures/${id}`} width={size} height={size} alt="" onError={() => setMissing(id)} />
      {LETTERS[id] && <span aria-hidden="true">{LETTERS[id]}</span>}
    </span>
  )
}
