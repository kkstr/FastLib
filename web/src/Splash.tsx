import { useEffect, useState } from 'react'
import { api, type CadStatus, type CadSystem } from './api'

/** The first screen: which CAD system to work in. */
export function Splash(props: { systems: CadSystem[]; current: string; onChoose: (system: CadSystem) => void }) {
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

  const tile = (id: string) => {
    const system = systems.find((s) => s.id === id)
    if (!system) return null
    const status = statuses[id]
    const connected = typeof status === 'object' && status.isConnected
    return (
      <button type="button" className="splash-tile" data-system={id} autoFocus={id === props.current} onClick={() => props.onChoose(system)}>
        <Art id={id} name={id === 'inventor' ? 'Autodesk Inventor' : system.name} />
        <span className="splash-note">
          <span className={`lamp ${connected ? 'ok' : ''}`} />
          {status === undefined ? 'Checking…' : typeof status === 'string' ? status : status.message}
        </span>
      </button>
    )
  }

  return (
    <main className="splash" aria-labelledby="splash-heading">
      <h1 id="splash-heading">FastenerStudio</h1>
      <p>Choose your CAD system</p>
      <div className="splash-tiles">
        {tile('inventor')}
        {tile('solidworks')}
        <button type="button" className="splash-tile" disabled>
          <Art id="nx" name="Siemens NX" />
          <span className="splash-note">Coming later</span>
        </button>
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
