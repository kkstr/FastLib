import { api, type BearingBuildResult, type CatalogueDetail, type CatalogueItem, type CatalogueMatches, type CatalogueModel, type CatalogueOptions, type CatalogueQuery, type CatalogueState, type IdentifiedBearings, type SupplierId } from './api'
import { skfPage } from './skf'

/** A supplier's bearings as a list to search: what the list page needs. The program holds its catalogue, or
 * for NSK in a copy built without one, the standard ISO sizes. */
export type BearingList = {
  supplier: SupplierId
  name: string
  state: () => Promise<CatalogueState>
  search: (query: CatalogueQuery) => Promise<CatalogueMatches>
  bearing: (item: CatalogueItem) => Promise<CatalogueDetail>
  model: (chosen: CatalogueDetail, options: CatalogueOptions) => Promise<CatalogueModel>
  build: (chosen: CatalogueDetail, options: CatalogueOptions) => Promise<BearingBuildResult>
  /** The sealing choices of the filter, after "Any". */
  sealing: { value: string; label: string }[]
  /** Its own page for a bearing, where there is one. */
  page?: (designation: string) => string
  /** Looks for its bearings in the open assembly. */
  scan: () => Promise<IdentifiedBearings>
}

const sealing = (shields: string) => [
  { value: 'open', label: 'No seals or shields' },
  { value: 'shields', label: `Shields both sides (${shields})` },
  { value: 'seals', label: 'Seals both sides' },
]

const list = (supplier: SupplierId) => ({
  supplier,
  name: supplier.toUpperCase(),
  state: () => api.catalogueState(supplier),
  scan: () => api.scanAssembly(supplier),
  search: (query: CatalogueQuery) => api.searchCatalogue(supplier, query),
  bearing: (item: CatalogueItem) => api.catalogueBearing(supplier, item),
  // A standard size (one with a request) is drawn and built by the ordinary bearing requests
  model: async (chosen: CatalogueDetail, options: CatalogueOptions): Promise<CatalogueModel> => {
    if (!chosen.request) return api.catalogueModel(supplier, chosen.bearing, options)
    const { evaluation, sheet } = await api.checkBearing({ ...chosen.request, ...options })
    if (!sheet) throw new Error(evaluation.problems.join(' '))
    return { fileName: evaluation.fileName, envelope: false, notes: chosen.notes ?? [], sheet }
  },
  build: (chosen: CatalogueDetail, options: CatalogueOptions) =>
    chosen.request ? api.buildBearing({ ...chosen.request, ...options }) : api.buildCatalogueBearing(supplier, chosen.bearing, options),
})

export const SKF_LIST: BearingList = {
  ...list('skf'),
  sealing: [...sealing('2Z'), { value: 'one-side', label: 'Seal or shield one side' }],
  page: skfPage,
}

export const NSK_LIST: BearingList = {
  ...list('nsk'),
  sealing: sealing('ZZ'),
}
