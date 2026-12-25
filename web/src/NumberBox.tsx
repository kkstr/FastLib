import { useState } from 'react'
import { readNumber } from './number'

/** A box for a number. It keeps what is typed, with a comma or a point, and gives NaN while that can't be read. */
export function NumberBox(props: {
  label: string
  /** Undefined while it is empty, and the usual value is used. */
  value: number | undefined
  onChange: (value: number | undefined) => void
  /** The value used while nothing is entered. */
  usual?: number
  /** Show the usual value as the box's own, not in grey. */
  filled?: boolean
  /** Take only numbers over 0. */
  positive?: boolean
  /** The id of a datalist with values to offer. */
  list?: string
  disabled?: boolean
}) {
  const { value, usual } = props
  // What was typed counts for as long as it still means the value: a reset or another size replaces it
  const [typed, setTyped] = useState<string | null>(null)
  const read = (text: string) => {
    const v = readNumber(text)
    return props.positive && v !== undefined && v <= 0 ? NaN : v
  }
  const kept = typed !== null && Object.is(read(typed), value) ? typed : null
  const text = kept ?? String(value ?? (props.filled ? usual : undefined) ?? '')
  const bad = value !== undefined && Number.isNaN(value)

  const change = (next: string) => {
    setTyped(next)
    props.onChange(read(next))
  }
  const step = (by: number) => {
    const from = bad ? 0 : (value ?? usual ?? 0)
    const next = Number(Math.max(0, from + by).toPrecision(12))
    if (next > 0 || !props.positive) change(String(next))
  }

  return (
    <span className="number-box">
      <input
        type="text"
        inputMode="decimal"
        autoComplete="off"
        aria-label={props.label}
        aria-invalid={bad || undefined}
        title={bad ? (props.positive ? 'Enter a number over 0' : 'Enter a number') : undefined}
        list={props.list}
        disabled={props.disabled}
        placeholder={usual === undefined ? undefined : String(usual)}
        value={text}
        onChange={(e) => change(e.target.value)}
        onBlur={() => value === undefined && setTyped(null)}
        onKeyDown={(e) => {
          if ((e.key !== 'ArrowUp' && e.key !== 'ArrowDown') || props.list) return
          e.preventDefault()
          step(e.key === 'ArrowUp' ? 1 : -1)
        }}
      />
      <span className="spin" aria-hidden="true">
        <button type="button" tabIndex={-1} disabled={props.disabled} onClick={() => step(1)} />
        <button type="button" tabIndex={-1} disabled={props.disabled} onClick={() => step(-1)} />
      </span>
    </span>
  )
}
