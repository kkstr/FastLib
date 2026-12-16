import { createContext, useContext } from 'react'
import type { CadSystem } from './api'

/** What the page starts with, until the program says which CAD systems it has. */
export const SOLIDWORKS: CadSystem = { id: 'solidworks', name: 'SOLIDWORKS', partExtension: '.SLDPRT', profiles: true, modelledThreads: true }

/** The CAD system chosen on the start screen. */
export const CadContext = createContext<CadSystem>(SOLIDWORKS)

export const useCad = () => useContext(CadContext)
