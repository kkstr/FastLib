import { createContext } from 'react'

/** Where NX's look puts the name of the part just built: its document tab. Null in the other looks, which fly
 * the feature tree out over the graphics area instead. */
export const DocTitleSlot = createContext<{ element: HTMLElement | null } | null>(null)
