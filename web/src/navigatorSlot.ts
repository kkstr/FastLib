import { createContext } from 'react'

/** Where NX's look shows what was built: rows in the Part Navigator and the name on the document tab.
 * Null in the other looks, which fly the feature tree out over the graphics area. */
export const NavigatorSlot = createContext<{ tree: HTMLElement | null; title: HTMLElement | null } | null>(null)
