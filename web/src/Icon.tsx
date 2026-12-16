import { useState } from 'react'
import { useCad } from './cad'

/** An icon out of a CAD system installed on this PC, the one the page is dressed as, served by the program
 * (nothing of theirs is shipped with it). All are asked for by their SOLIDWORKS names. A plain square stands
 * in when there isn't one. */
export function Icon({ name, size = 32 }: { name: string; size?: number }) {
  const cad = useCad()
  const src = `/api/icons/${name}?${cad.look === 'nx' ? 'look=nx' : `cad=${cad.id}`}`
  const [missing, setMissing] = useState('')
  return missing === src ? (
    <svg className="icon missing" width={size} height={size} viewBox="0 0 32 32" aria-hidden="true">
      <rect x="6" y="6" width="20" height="20" rx="3" />
    </svg>
  ) : (
    <img className={name.startsWith('TBSTC_') && cad.look === 'solidworks' ? 'icon padded' : 'icon'} src={src} width={size} height={size} alt="" onError={() => setMissing(src)} />
  )
}
