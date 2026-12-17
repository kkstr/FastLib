import { api, type BearingBuildResult, type CatalogueDetail, type CatalogueItem, type CatalogueMatches, type CatalogueModel, type CatalogueOptions, type CatalogueQuery, type CatalogueState, type SupplierId } from './api'
import { skfPage } from './skf'

/** A supplier's bearings as a list to search: what the list page needs, however the program holds them. */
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
  /** SKF's table lines also say which have a snap ring groove and which are popular. */
  moreFilters: boolean
  /** Its own page for a bearing, where there is one. */
  page?: (designation: string) => string
  /** The bearings in an open assembly can be looked for. */
  canScan: boolean
  /** What the build options are estimates within. */
  outside: string
}

const sealing = (shields: string) => [
  { value: 'open', label: 'No seals or shields' },
  { value: 'shields', label: `Shields both sides (${shields})` },
  { value: 'seals', label: 'Seals both sides' },
]

export const SKF_LIST: BearingList = {
  supplier: 'skf',
  name: 'SKF',
  state: api.skfCatalogue,
  search: api.searchCatalogue,
  bearing: api.catalogueBearing,
  model: (chosen, options) => api.catalogueModel(chosen.bearing, options),
  build: (chosen, options) => api.buildCatalogueBearing(chosen.bearing, options),
  sealing: [...sealing('2Z'), { value: 'one-side', label: 'Seal or shield one side' }],
  moreFilters: true,
  page: skfPage,
  canScan: true,
  outside: 'the catalogue’s outside figures',
}

export const NSK_LIST: BearingList = {
  supplier: 'nsk',
  name: 'NSK',
  state: api.nskCatalogue,
  search: api.searchNsk,
  bearing: api.nskBearing,
  // A standard bearing is drawn and built by the ordinary bearing requests
  model: async (chosen, options) => {
    const { evaluation, sheet } = await api.checkBearing({ ...chosen.request!, ...options })
    if (!sheet) throw new Error(evaluation.problems.join(' '))
    return { fileName: evaluation.fileName, envelope: false, notes: chosen.notes ?? [], sheet }
  },
  build: (chosen, options) => api.buildBearing({ ...chosen.request!, ...options }),
  sealing: sealing('ZZ'),
  moreFilters: false,
  canScan: false,
  outside: 'the standard outside sizes',
}
