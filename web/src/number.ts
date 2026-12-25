/** What a number box says, with a comma or a point for the decimals: undefined when it is empty, NaN when it can't be read. */
export function readNumber(text: string): number | undefined {
  const plain = text.trim()
  if (plain === '') return undefined
  const value = /^[+-]?(\d+([.,]\d*)?|[.,]\d+)(e[+-]?\d+)?$/i.test(plain) ? Number(plain.replace(',', '.')) : NaN
  return Number.isFinite(value) ? value : NaN
}

/** Whether any of a request's numbers is one that couldn't be read. Such a request is never sent. */
export const unreadable = (request: unknown): boolean =>
  typeof request === 'number' ? Number.isNaN(request) : typeof request === 'object' && request !== null && Object.values(request).some(unreadable)

export const UNREADABLE = 'A number can’t be read. Correct the box marked in red.'
