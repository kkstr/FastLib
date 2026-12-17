// Thin client for the local FastenerStudio server. All values come from the server (core);
// nothing about standards is duplicated here.

export type CadStatus = {
  isConnected: boolean
  product: string
  version: string | null
  message: string
}

/** A CAD system the program has an adapter for. */
export type CadSystem = { id: string; name: string; partExtension: string; profiles: boolean; modelledThreads: boolean; assemblyScan: boolean }

export type CheckResult = { name: string; expected: string; actual: string; pass: boolean }

export type BuildResult = { document: string; checks: CheckResult[]; warnings: string[] }

export type FastenerType = {
  id: string
  label: string
  name: string
  shortName: string
  group: string
  coarseStandard: string
  fineStandard: string | null
  grades: string[]
  defaultGrade: string
  partiallyThreaded: boolean
  needsLength: boolean
  hasThread: boolean
  optionFlags: ('tip' | 'head' | 'headFinish' | 'nutChamfer' | 'countersink' | 'washerFace')[]
  sizes: string[]
}

export type PitchOption = { value: number; kind: 'Coarse' | 'Fine' | 'NonStandard'; label: string }
export type SizeOptions = { pitches: PitchOption[]; lengths: number[]; defaultLength: number }
export type ThreadMode = 'None' | 'Cosmetic' | 'Modelled'

export type FastenerRequest = {
  typeId: string
  size: string
  pitch?: number
  length?: number
  grade?: string
  material?: string
  threadMode: ThreadMode
  leftHand: boolean
  tipChamfer: boolean
  headChamfer: boolean
  nutChamfer: boolean
  nutCountersink: boolean
  washerFace: boolean
  dimensions?: Record<string, number>
}

export type DimensionValue = { key: string; label: string; value: number; standardValue: number; applies: boolean }

export type Evaluation = {
  valid: boolean
  problems: string[]
  deviations: string[]
  suggestion: { typeId: string; message: string } | null
  standard: string
  fileName: string
  description: string
  isCustom: boolean
  dimensions: DimensionValue[]
  properties: Record<string, string>
  grade: string | null
  material: string | null
  length: number | null
  pitch: number | null
}

/** A finished 2D drawing from the program: paths and text in sheet millimetres, y down. */
export type DrawingSheet = {
  width: number
  height: number
  scale: string
  paths: { style: 'Visible' | 'Hidden' | 'Centre' | 'Thin' | 'Dimension' | 'Arrow' | 'Section' | 'Frame'; data: string }[]
  logoBox: { x: number; y: number; width: number; height: number }
  texts: { x: number; y: number; text: string; size: number; anchor: 'start' | 'middle' | 'end'; rotate: number; bold: boolean }[]
}

export type SaveStatus = 'Saved' | 'Exists' | 'ReadOnly' | 'OpenInCad' | 'NotFound' | 'Failed'
export type SaveResult = { status: SaveStatus; message: string; path: string | null; documentTitle: string | null }
export type UserSettings = { outputFolder: string | null; batchFolder: string | null; profileFolder: string | null; bearingFolder: string | null; look: string | null }

export type ProfileType = { key: string; region: string; label: string; standard: string; unit: 'mm' | 'in'; sizes: string[] }

export type ProfileRequest = {
  typeKey: string
  size: string
  grade?: string
  dimensions?: Record<string, number>
  fileName?: string
}

export type ProfileEvaluation = {
  isValid: boolean
  problems: string[]
  deviations: string[]
  typeKey: string
  size: string
  unit: string
  grade: string
  grades: string[]
  dimensions: { key: string; label: string; value: number; standardValue: number }[]
  isCustom: boolean
  standard: string
  description: string
  fileStem: string
  defaultFileStem: string
  regionFolder: string
  typeFolder: string
  areaMm2: number
  massPerMetreKg: number | null
  properties: { name: string; value: string }[]
}

export type ProfileBuildResult = BuildResult & { fileName: string; subFolder: string; featureTree: string[] }
export type ProfileSaveResult = SaveResult & { test: CheckResult | null }

export type ProfileBatchRequest = {
  typeKey: string
  scope: 'Type' | 'Region' | 'All'
  grade?: string
  testMembers: boolean
}

export type BatchRequest = {
  template: FastenerRequest
  includeFine: boolean
  fromSize?: string
  toSize?: string
}

export type BatchPlan = {
  total: number
  valid: number
  invalid: { label: string; message: string }[]
  /** Null until the folder exists. */
  folder: { new: number; replaceable: number; readOnly: number } | null
}

export type BatchProgress = {
  state: 'Running' | 'Finished' | 'Cancelled' | 'Stopped'
  folder: string
  total: number
  done: number
  current: string
  counts: { created: number; replaced: number; skipped: number; readOnly: number; invalid: number; failed: number; inUse: number }
  problems: { label: string; outcome: 'ReadOnly' | 'Invalid' | 'Failed' | 'InUse'; message: string }[]
  warnings: { message: string; parts: number }[]
  stopReason: string
}

export type FastenerBuildResult = BuildResult & {
  fileName: string
  measuredVolumeMm3: number | null
  featureTree: string[]
}

export type SupplierId = 'skf' | 'nsk'

export type BearingType = {
  id: string
  label: string
  shortName: string
  standard: string
  closures: { id: string; label: string }[]
  series: { key: string; label: string; sizes: { boreCode: number; label: string }[] }[]
}

/** The owner's catalogue file for a supplier. */
export type BearingDataState = { path: string; exists: boolean; listed: number; problems: string[] }

export type BearingPage = { id: SupplierId; name: string; types: BearingType[]; data: BearingDataState }

export type BearingRequest = {
  supplier: SupplierId
  typeId: string
  series: string
  boreCode: number
  closure: string
  dimensions?: Record<string, number>
  material?: string
}

export type BearingRating = {
  orderCode: string | null
  dynamicKn: number | null
  staticKn: number | null
  referenceRpm: number | null
  limitingRpm: number | null
  massKg: number | null
}

export type BearingEvaluation = {
  valid: boolean
  problems: string[]
  deviations: string[]
  designation: string
  standard: string
  fileName: string
  description: string
  material: string
  isCustom: boolean
  dimensions: DimensionValue[]
  bore: number
  outside: number
  width: number
  cornerRadius: number
  properties: { name: string; value: string }[]
  rating: BearingRating | null
}

export type BearingBuildResult = BuildResult & { fileName: string; featureTree: string[] }

export type BearingBatchRequest = { supplier: SupplierId; typeId: string; series?: string; closure: string; material?: string }

export type MiscType = {
  id: string
  label: string
  shortName: string
  standard: string
  materials: { id: string; label: string }[]
  sizes: { key: string; label: string }[]
}

export type MiscPage = { types: MiscType[] }

export type MiscRequest = { typeId: string; size: string; dimensions?: Record<string, number>; material?: string }

export type MiscEvaluation = {
  valid: boolean
  problems: string[]
  deviations: string[]
  designation: string
  standard: string
  fileName: string
  description: string
  material: string
  cadMaterial: string
  isCustom: boolean
  dimensions: DimensionValue[]
  groove: DimensionValue[]
  properties: { name: string; value: string }[]
}

export type MiscBatchRequest = { typeId: string; from?: string; to?: string; material?: string }

type Problem = { title?: string; detail?: string; errors?: Record<string, string[]> }

export type Checked<E> = { evaluation: E; sheet: DrawingSheet | null }

export class ApiError extends Error {}

// Which CAD system requests are about: the one chosen at the top right, or found open.
let cad = 'solidworks'
export const setApiCad = (id: string) => {
  cad = id
}

async function call<T>(path: string, init?: RequestInit, system = cad): Promise<T> {
  let response: Response
  try {
    response = await fetch(path, { ...init, headers: { ...init?.headers, 'X-Cad': system } })
  } catch {
    throw new ApiError('The FastenerStudio program is not running. Start it and reload this page.')
  }
  if (response.ok) return (await response.json()) as T

  const problem = (await response.json().catch(() => ({}))) as Problem
  const details = problem.errors ? Object.values(problem.errors).flat().join(' ') : problem.detail
  throw new ApiError([problem.title, details].filter(Boolean).join(': ') || `HTTP ${response.status}`)
}

const post = (body?: unknown): RequestInit => ({
  method: 'POST',
  headers: { 'Content-Type': 'application/json' },
  body: body === undefined ? undefined : JSON.stringify(body),
})

export type CatalogueState = {
  loaded: boolean
  count: number
  imported: string | null
  chapters: { number: number; name: string; styles: { section: string; title: string; count: number }[] }[]
}

export type CatalogueItem = {
  table: number
  row: number
  index: number
  designation: string
  popular: boolean
  section: string
  bore: number | null
  outside: number | null
  width: number | null
  dynamic: number | null
  static: number | null
  speed: number | null
  mass: number | null
  closure: 'open' | 'shields' | 'seals' | 'one-side'
  groove: boolean
}

export type CatalogueSort = 'designation' | 'bore' | 'outside' | 'width' | 'dynamic' | 'static' | 'speed' | 'mass'

export type CatalogueQuery = {
  chapter?: number
  section?: string
  text?: string
  boreMin?: number
  boreMax?: number
  outsideMin?: number
  outsideMax?: number
  widthMin?: number
  widthMax?: number
  closure?: string
  snapRingGroove?: boolean
  popularOnly?: boolean
  sort?: CatalogueSort
  descending?: boolean
  take?: number
}

export type CatalogueMatches = { total: number; items: CatalogueItem[] }

export type CatalogueDetail = {
  bearing: CatalogueItem
  title: string
  page: number
  figures: { label: string; symbol: string; unit: string; value: string }[]
  sameLine: CatalogueItem[]
}

export type FoundBearing = {
  file: string
  instances: string[]
  foundBy: string
  certain: boolean
  size: { bore: number; outside: number; width: number } | null
  candidates: CatalogueItem[]
  totalCandidates: number
  note: string | null
}
export type IdentifiedBearings = { assembly: string; bearings: FoundBearing[]; checked: number; warnings: string[] }
export type CatalogueModel = { fileName: string; envelope: boolean; notes: string[]; sheet: DrawingSheet }

export const api = {
  systems: () => call<CadSystem[]>('/api/cad/systems'),
  status: () => call<CadStatus>('/api/cad/status'),
  statusOf: (system: string) => call<CadStatus>('/api/cad/status', undefined, system),
  connect: () => call<CadStatus>('/api/cad/connect', post()),
  testCylinder: (diameterMm: number, lengthMm: number) =>
    call<BuildResult>('/api/cad/test-cylinder', post({ diameterMm, lengthMm })),
  fastenerTypes: () => call<FastenerType[]>('/api/fasteners/types'),
  sizeOptions: (typeId: string, size: string) =>
    call<SizeOptions>(`/api/fasteners/${encodeURIComponent(typeId)}/${encodeURIComponent(size)}/options`),
  checkFastener: (request: FastenerRequest) => call<Checked<Evaluation>>('/api/fasteners/check', post(request)),
  buildFastener: (request: FastenerRequest) => call<FastenerBuildResult>('/api/fasteners/build', post(request)),
  settings: () => call<UserSettings>('/api/settings'),
  saveLook: (look: string) => call<{ look: string }>('/api/settings/look', post({ look })),
  batchPlan: (batch: BatchRequest, folder: string) => call<BatchPlan>('/api/batch/plan', post({ batch, folder })),
  batchStart: (batch: BatchRequest, folder: string, replaceExisting: boolean) =>
    call<{ progress: BatchProgress | null }>('/api/batch/start', post({ batch, folder, replaceExisting })),
  batchProgress: () => call<{ progress: BatchProgress | null }>('/api/batch'),
  batchCancel: () => call<{ progress: BatchProgress | null }>('/api/batch/cancel', post()),
  profileTypes: () => call<ProfileType[]>('/api/profiles/types'),
  checkProfile: (request: ProfileRequest) => call<Checked<ProfileEvaluation>>('/api/profiles/check', post(request)),
  buildProfile: (request: ProfileRequest) => call<ProfileBuildResult>('/api/profiles/build', post(request)),
  saveProfile: (documentTitle: string, folder: string, overwrite: boolean, test: boolean) =>
    call<ProfileSaveResult>('/api/profiles/save', post({ documentTitle, folder, overwrite, test })),
  profileBatchPlan: (batch: ProfileBatchRequest, folder: string) =>
    call<BatchPlan>('/api/profiles/batch/plan', post({ batch, folder })),
  profileBatchStart: (batch: ProfileBatchRequest, folder: string, replaceExisting: boolean) =>
    call<{ progress: BatchProgress | null }>('/api/profiles/batch/start', post({ batch, folder, replaceExisting })),
  save: (documentTitle: string, folder: string, fileName: string, overwrite: boolean, bearing = false) =>
    call<SaveResult>('/api/cad/save', post({ documentTitle, folder, fileName, overwrite, bearing })),
  miscPage: () => call<MiscPage>('/api/misc'),
  checkMisc: (request: MiscRequest) => call<Checked<MiscEvaluation>>('/api/misc/check', post(request)),
  buildMisc: (request: MiscRequest) => call<BearingBuildResult>('/api/misc/build', post(request)),
  miscBatchPlan: (batch: MiscBatchRequest, folder: string) => call<BatchPlan>('/api/misc/batch/plan', post({ batch, folder })),
  miscBatchStart: (batch: MiscBatchRequest, folder: string, replaceExisting: boolean) =>
    call<{ progress: BatchProgress | null }>('/api/misc/batch/start', post({ batch, folder, replaceExisting })),
  bearingPage: (supplier: SupplierId) => call<BearingPage>(`/api/bearings/${supplier}`),
  createBearingDataFile: (supplier: SupplierId) => call<BearingDataState>(`/api/bearings/${supplier}/data-file`, post()),
  skfCatalogue: () => call<CatalogueState>('/api/skf/catalogue'),
  readCatalogue: (pdf: Blob) =>
    call<CatalogueState>('/api/skf/catalogue', { method: 'POST', headers: { 'Content-Type': 'application/pdf' }, body: pdf }),
  searchCatalogue: (query: CatalogueQuery) => call<CatalogueMatches>('/api/skf/search', post(query)),
  catalogueBearing: (b: CatalogueItem) => call<CatalogueDetail>(`/api/skf/bearings/${b.table}/${b.row}/${b.index}`),
  scanAssembly: () => call<IdentifiedBearings>('/api/skf/scan', post()),
  catalogueModel: (b: CatalogueItem) => call<CatalogueModel>(`/api/skf/bearings/${b.table}/${b.row}/${b.index}/model`),
  buildCatalogueBearing: (b: CatalogueItem) =>
    call<BearingBuildResult>(`/api/skf/bearings/${b.table}/${b.row}/${b.index}/build`, post()),
  checkBearing: (request: BearingRequest) => call<Checked<BearingEvaluation>>('/api/bearings/check', post(request)),
  buildBearing: (request: BearingRequest) => call<BearingBuildResult>('/api/bearings/build', post(request)),
  bearingBatchPlan: (batch: BearingBatchRequest, folder: string) =>
    call<BatchPlan>('/api/bearings/batch/plan', post({ batch, folder })),
  bearingBatchStart: (batch: BearingBatchRequest, folder: string, replaceExisting: boolean) =>
    call<{ progress: BatchProgress | null }>('/api/bearings/batch/start', post({ batch, folder, replaceExisting })),
}
