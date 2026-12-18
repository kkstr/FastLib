/** The text of anything thrown: the message of an Error, else the value as text. */
export const message = (e: unknown) => (e instanceof Error ? e.message : String(e))
