import { useState } from 'react'
import { isOpen, type CadStatuses } from './backend'
import type { Look } from './cad'

/** The first screen: which CAD system the page should look like. It only dresses the page; the parts are
 * built in whichever CAD system is open, or the one chosen at the top right. */
export function Splash(props: { statuses: CadStatuses; current: Look; onChoose: (look: Look) => void }) {
  const tile = (look: Look, name: string) => {
    const answer = look === 'nx' ? undefined : props.statuses[look]
    return (
      <button type="button" className="splash-tile" data-system={look} autoFocus={look === props.current} onClick={() => props.onChoose(look)}>
        <Art id={look} name={name} />
        <span className="splash-note">
          {look === 'nx'
            ? 'No NX adapter: builds in SOLIDWORKS or Inventor'
            : (
              <>
                <span className={`lamp ${isOpen(answer) ? 'ok' : ''}`} />
                {answer === undefined ? 'Checking…' : typeof answer === 'string' ? answer : answer.message}
              </>
            )}
        </span>
      </button>
    )
  }

  return (
    <main className="splash" aria-labelledby="splash-heading">
      <h1 id="splash-heading">FastenerStudio</h1>
      <p>Choose a look. Parts are built in whichever CAD system is open; change it at the top right.</p>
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
