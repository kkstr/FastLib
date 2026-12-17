import { LOOKS, type Look } from './cad'
import { TitleMenu } from './TitleMenu'

/** The menu at the top right that dresses the page. It doesn't change which CAD system builds the parts. */
export function LookMenu({ look, onChoose }: { look: Look; onChoose: (look: Look) => void }) {
  const current = LOOKS.find((l) => l.id === look)!
  return (
    <TitleMenu title="How the page looks" label={<span>Appearance: <strong>{current.name}</strong></span>}>
      {(close) =>
        LOOKS.map((l) => (
          <button
            key={l.id}
            type="button"
            role="menuitemradio"
            aria-checked={l.id === look}
            data-look-choice={l.id}
            onClick={() => {
              onChoose(l.id)
              close()
            }}
          >
            <span>{l.name}</span>
          </button>
        ))
      }
    </TitleMenu>
  )
}
