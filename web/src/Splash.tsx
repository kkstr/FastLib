import { useState } from 'react'

/** CAD systems without an adapter yet: names only (their logos belong to their makers). */
const LATER = {
  inventor: 'Autodesk Inventor',
  nx: 'Siemens NX',
}

/** The first screen: which CAD system to work in. Only SOLIDWORKS can be chosen so far. */
export function Splash(props: { status: string; connected: boolean; onChoose: () => void }) {
  // The logo is read from the local SOLIDWORKS install, so it may not be there
  const [hasLogo, setHasLogo] = useState(true)

  return (
    <main className="splash" aria-labelledby="splash-heading">
      <h1 id="splash-heading">FastenerStudio</h1>
      <p>Choose your CAD system</p>
      <div className="splash-tiles">
        <Placeholder name={LATER.inventor} />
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
        <Placeholder name={LATER.nx} />
      </div>
    </main>
  )
}

function Placeholder(props: { name: string }) {
  return (
    <button type="button" className="splash-tile" disabled>
      <span className="splash-art"><strong>{props.name}</strong></span>
      <span className="splash-note">Coming later</span>
    </button>
  )
}
