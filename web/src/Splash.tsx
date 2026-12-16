import { useState } from 'react'

/** CAD systems without an adapter yet. */
const LATER = [
  { id: 'inventor', name: 'Autodesk Inventor' },
  { id: 'nx', name: 'Siemens NX' },
] as const

/** The first screen: which CAD system to work in. Only SOLIDWORKS can be chosen so far. */
export function Splash(props: { status: string; connected: boolean; onChoose: () => void }) {
  const [inventor, nx] = LATER
  // Logos are read from the installs on this computer, so any of them may not be there
  const [hasLogo, setHasLogo] = useState(true)

  return (
    <main className="splash" aria-labelledby="splash-heading">
      <h1 id="splash-heading">FastenerStudio</h1>
      <p>Choose your CAD system</p>
      <div className="splash-tiles">
        <Placeholder {...inventor} />
        <button type="button" className="splash-tile" autoFocus onClick={props.onChoose}>
          <span className="splash-art">
            {hasLogo
              ? <img src="/api/cad/logo" alt="SOLIDWORKS" onError={() => setHasLogo(false)} />
              : <strong>SOLIDWORKS</strong>}
          </span>
          <span className="splash-note">
            <span className={`lamp ${props.connected ? 'ok' : ''}`} />
            {props.status}
          </span>
        </button>
        <Placeholder {...nx} />
      </div>
    </main>
  )
}

function Placeholder(props: { id: string; name: string }) {
  const [hasLogo, setHasLogo] = useState(true)
  return (
    <button type="button" className="splash-tile" disabled>
      <span className="splash-art">
        {hasLogo && <img src={`/api/cad/logo/${props.id}`} alt="" onError={() => setHasLogo(false)} />}
        <strong>{props.name}</strong>
      </span>
      <span className="splash-note">Coming later</span>
    </button>
  )
}
