import { useEffect, useState } from 'react'
import { api, type CadStatus, type CadSystem } from './api'
import type { Look } from './cad'

/** The first screen: which CAD system to work in. NX has no adapter yet: its tile is the NX look, and the
 * parts are built in SOLIDWORKS. */
export function Splash(props: { systems: CadSystem[]; current: Look; onChoose: (system: CadSystem, look: Look) => void }) {
  const { systems } = props
  const [statuses, setStatuses] = useState<Record<string, CadStatus | string>>({})

  // Ask each system whether it is running while the screen is up
  useEffect(() => {
    let active = true
    const asking = new Set<string>()
    const poll = () => {
      if (document.hidden) return
      for (const { id } of systems) {
        if (asking.has(id)) continue
        asking.add(id)
        api.statusOf(id).then(
          (s) => active && setStatuses((all) => ({ ...all, [id]: s })),
          (e: unknown) => active && setStatuses((all) => ({ ...all, [id]: e instanceof Error ? e.message : String(e) })),
        ).finally(() => asking.delete(id))
      }
    }
    poll()
    const timer = setInterval(poll, 5000)
    return () => {
      active = false
      clearInterval(timer)
    }
  }, [systems])

  const tile = (look: Look, name: string) => {
    const system = systems.find((s) => s.id === (look === 'nx' ? 'solidworks' : look))
    if (!system) return null
    const status = statuses[system.id]
    const connected = typeof status === 'object' && status.isConnected
    const message = status === undefined ? 'Checking…' : typeof status === 'string' ? status : status.message
    return (
      <button type="button" className="splash-tile" data-system={look} autoFocus={look === props.current} onClick={() => props.onChoose(system, look)}>
        <Art id={look} name={name} />
        <span className="splash-note">
          <span className={`lamp ${connected ? 'ok' : ''}`} />
          {look !== 'nx' ? message : connected ? 'NX look, builds in SOLIDWORKS' : `NX look, builds in SOLIDWORKS. ${message}`}
        </span>
      </button>
    )
  }

  return (
    <main className="splash" aria-labelledby="splash-heading">
      <h1 id="splash-heading">FastenerStudio</h1>
      <p>Choose your CAD system</p>
      <div className="splash-tiles">
        {tile('inventor', 'Autodesk Inventor')}
        {tile('solidworks', 'SOLIDWORKS')}
        {tile('nx', 'Siemens NX')}
      </div>
    </main>
  )
}

/** Logos are read from the installs on this computer, so any of them may not be there. SOLIDWORKS has a
 * wordmark; the others show their application icon over their name. */
function Art({ id, name }: { id: string; name: string }) {
  const [hasLogo, setHasLogo] = useState(true)
  const wordmark = id === 'solidworks'
  return (
    <span className="splash-art">
      {hasLogo && <img src={wordmark ? '/api/cad/logo?cad=solidworks' : `/api/cad/logo/${id}`} alt={wordmark ? name : ''} onError={() => setHasLogo(false)} />}
      {(!wordmark || !hasLogo) && <strong>{name}</strong>}
    </span>
  )
}
