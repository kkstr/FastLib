import { useState } from 'react'

/** An icon out of the SOLIDWORKS installed on this PC, served by the program (nothing of theirs is
 * shipped with it). A plain square stands in when there isn't one. */
export function Icon({ name, size = 32 }: { name: string; size?: number }) {
  const [missing, setMissing] = useState(false)
  return missing ? (
    <svg className="icon missing" width={size} height={size} viewBox="0 0 32 32" aria-hidden="true">
      <rect x="6" y="6" width="20" height="20" rx="3" />
    </svg>
  ) : (
    <img className={name.startsWith('TBSTC_') ? 'icon padded' : 'icon'} src={`/api/icons/${name}`} width={size} height={size} alt="" onError={() => setMissing(true)} />
  )
}
