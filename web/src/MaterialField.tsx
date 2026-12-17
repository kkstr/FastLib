import { useState } from 'react'
import { useCad } from './cad'
import { Field } from './Workspace'

const OTHER = '(other)'
const ICON = 'CW_MATERIAL_SELECTED_ITEMS'

/** The material of a part: the usual one, a few more from the connected CAD system's library, or any name typed. */
export function MaterialField(props: {
  /** What the request asks for; undefined = the usual one, '' = about to be typed. */
  value: string | undefined
  onChange: (material: string | undefined) => void
  /** The part's own materials, the usual one first, where it has some. */
  own?: { id: string; label: string }[]
  /** The name of the usual material, where the part has none of its own. */
  usual?: string
}) {
  const { materials, name } = useCad()
  const { value, own, usual, onChange } = props
  const [typing, setTyping] = useState(false)

  const first = own?.[0]?.id ?? ''
  const isOwn = own?.some((m) => m.id === value) ?? false
  const listed = isOwn || materials.some((m) => m.name === value)
  // Still typing while the request has a text, even one that is also in the list
  const other = value !== undefined && (typing || !listed)

  const choose = (chosen: string) => {
    setTyping(chosen === OTHER)
    onChange(chosen === OTHER ? '' : chosen === first ? undefined : chosen)
  }

  return (
    <>
      <Field icon={ICON} label="Material">
        <select aria-label="Material" value={other ? OTHER : value ?? first} onChange={(e) => choose(e.target.value)}>
          {own
            ? own.map((m) => <option key={m.id} value={m.id}>{m.label}</option>)
            : <option value="">{value === undefined && usual ? `${usual} (usual)` : 'Usual material'}</option>}
          {materials.length > 0 && (
            <optgroup label={`${name} library`}>
              {materials.map((m) => <option key={m.name} value={m.name}>{m.label}</option>)}
            </optgroup>
          )}
          <option value={OTHER}>Other (type its name)…</option>
        </select>
      </Field>
      {other && (
        <Field icon={ICON} label="Material name">
          <input aria-label="Material name" type="text" autoFocus placeholder={`A ${name} material name`} value={isOwn ? '' : value} onChange={(e) => onChange(e.target.value)} />
        </Field>
      )}
    </>
  )
}
