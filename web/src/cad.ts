import { createContext, useContext } from 'react'
import type { CadMaterial, CadSystem } from './api'

/** What the page starts with, until the program says which CAD systems it has. */
export const SOLIDWORKS: CadSystem = { id: 'solidworks', name: 'SOLIDWORKS', partExtension: '.SLDPRT', profiles: true, modelledThreads: true, assemblyScan: true, bearingInternals: true, gearTeeth: true, macros: true }

/** What the page is dressed as. NX is a look only: it has no adapter, so its parts are built in SOLIDWORKS. */
export type Look = 'solidworks' | 'inventor' | 'nx'

export const LOOKS: { id: Look; name: string }[] = [
  { id: 'solidworks', name: 'SOLIDWORKS' },
  { id: 'inventor', name: 'Inventor' },
  { id: 'nx', name: 'NX' },
]

/** The two choices at the top right: the CAD system that builds the parts, and the look of the page. With them,
 * the materials that system offers. */
export type Cad = CadSystem & { look: Look; materials: CadMaterial[] }

export const CadContext = createContext<Cad>({ ...SOLIDWORKS, look: 'solidworks', materials: [] })

export const useCad = () => useContext(CadContext)
