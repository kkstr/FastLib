import { createContext } from 'react'

/** Where the page shown right now puts its buttons in the CommandManager. */
export const RibbonSlot = createContext<HTMLElement | null>(null)
