import { note } from './activity'
import { pdmState } from './pdmState'
// Thin client for the local FastLib server. All values come from the server (core);
// nothing about standards is duplicated here.

export type CadStatus = {
  isConnected: boolean
  product: string
  version: string | null
  message: string
}

/** A CAD system the program has an adapter for. */
/** A material of the CAD system's library: the name requests use, and what that system calls it. */
export type CadMaterial = { name: string; label: string }

export type CadSystem = { id: string; name: string; partExtension: string; profiles: boolean; modelledThreads: boolean; assemblyScan: boolean; bearingInternals: boolean; gearTeeth: boolean; macros: boolean }

export type CheckResult = { name: string; expected: string; actual: string; pass: boolean }

export type BuildResult = { document: string; checks: CheckResult[]; warnings: string[] }

export type FastenerType = {
  id: string
  label: string
  name: string
  shortName: string
  group: string
  /** The tab that offers it. */
  page: LibraryPage
  coarseStandard: string
  fineStandard: string | null
  grades: string[]
  defaultGrade: string
  partiallyThreaded: boolean
  needsLength: boolean
  hasThread: boolean
  /** The type that is this one hardened: offered as a tick box, not as a button of its own. */
  hardenedId?: string | null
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
export type SaveResult = { status: SaveStatus; message: string; path: string | null; documentTitle: string | null; checkInFailed?: boolean
  /** Set by the page: it was saved, but the test after it failed. */
  problem?: boolean }
export type UserSettings = { outputFolder: string | null; batchFolder: string | null; profileFolder: string | null; bearingFolder: string | null; look: string | null; pdm: PdmSettings | null; libraryInProgram: boolean; autoSave: boolean
  /** With PDMLite: each tab's folder in the vault, where its parts are saved. */
  tabFolders?: Record<LibraryPage, string> | null }

/** The tabs whose parts are saved as files. */
export type LibraryPage = 'bolts' | 'nuts' | 'misc' | 'profiles' | 'bearings' | 'gears'

/** A part that is in the vault already. */
export type VaultPart = { name: string; partNumber: string | null; state: string | null; folder: string | null; checkedOutBy: string | null }

/** A property of the parts made here, and the variable of the vault's data card that shows it. */
export type CardLine = { property: string; variable: string | null }

/** The settings that are folders to save files in. */
export type FolderSetting = 'outputFolder' | 'batchFolder' | 'profileFolder' | 'bearingFolder'

/** The PDM vault mode and the names it needs. */
export type PdmSettings = {
  enabled: boolean
  /** Which vault. Null from before there was a choice, which meant SOLIDWORKS PDM. */
  system?: 'pdmlite' | 'solidworks' | null
  vaultName: string | null
  vaultRoot: string | null
  libraryFolder: string | null
  checkInComment: string | null
  partNumberVariable: string | null
  descriptionVariable: string | null
  materialVariable: string | null
  standardVariable: string | null
  stateStandard: string | null
  stateCustom: string | null
}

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
  /** Only in PDM mode: what the vault would do, or why it can't be asked. */
  vault?: {
    problem?: string | null
    plan?: { add: number; checkOut: number; lockedByOthers: number; outside: number; lockedList: string[]; limited: boolean; refused: number; refusedList: string[]
      /** How many of those in the vault are in another folder of the library, where they stay. */
      elsewhere: number; elsewhereFolders: string[] }
  } | null
  /** Files that are there under the names these profiles had before. */
  earlier?: { count: number; example: string } | null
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

export type BearingPage = { id: SupplierId; name: string; types: BearingType[] }

export type BearingRequest = {
  supplier: SupplierId
  typeId: string
  series: string
  boreCode: number
  closure: string
  material?: string
  /** Rings, balls or rollers, cage and seals in place of the plain envelope. */
  internals?: boolean
  seals?: boolean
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
  bore: number
  outside: number
  width: number
  cornerRadius: number
  properties: { name: string; value: string }[]
}

export type BearingBuildResult = BuildResult & { fileName: string; featureTree: string[] }

export type BearingBatchRequest = { supplier: SupplierId; typeId: string; series?: string; closure: string; material?: string; internals?: boolean; seals?: boolean }

export type SearchResult = {
  kind: 'fastener' | 'misc'
  page: 'bolts' | 'nuts' | 'misc'
  typeId: string
  title: string
  standard: string
  size: string | null
  length: number | null
  pitch: number | null
  detail: string
}
/** Where a search sends the page: the tab, and what to choose on it. `seq` makes the same choice twice count twice. */
export type Jump = SearchResult & { seq: number }
/** A value a gear asks for: typed, or picked where there are choices. */
export type GearField = { key: string; label: string; unit: string; default: number; choices?: { value: number; label: string }[] | null }

export type GearType = {
  id: string
  label: string
  shortName: string
  group: string
  fields: GearField[]
  materials: { id: string; label: string }[]
  needsTeethCut: boolean
}

export type GearPage = { types: GearType[] }

export type GearRequest = { typeId: string; values?: Record<string, number>; material?: string }

export type GearEvaluation = {
  valid: boolean
  problems: string[]
  deviations: string[]
  designation: string
  standard: string
  fileName: string
  material: string
  cadMaterial: string
  data: { label: string; value: string }[]
  properties: { name: string; value: string }[]
}

export type MiscType = {
  id: string
  label: string
  shortName: string
  standard: string
  group: string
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

type Problem = { title?: string; detail?: string; error?: string; errors?: Record<string, string[]> }

/** Whether the owner's own profile sizes are in, and what loading them did. */
export type ProfileCsvState = { active: boolean; report: string | null; types: number }

export type Checked<E> = { evaluation: E; sheet: DrawingSheet | null }

export class ApiError extends Error {
  /** The answer's HTTP status; undefined when there was no answer. */
  readonly status?: number
  constructor(message: string, status?: number) {
    super(message)
    this.status = status
  }
}

/** What an error answer says, in either of the shapes the program uses. */
async function said(response: Response) {
  const problem = (await response.json().catch(() => ({}))) as Problem
  const details = problem.errors ? Object.values(problem.errors).flat().join(' ') : problem.detail
  return problem.error ?? ([problem.title, details].filter(Boolean).join(': ') || `HTTP ${response.status}`)
}

// Which CAD system requests are about: the one chosen at the top right, or found open.
let cad = 'solidworks'
export const setApiCad = (id: string) => {
  cad = id
}

/** A build's answer goes into the session's log. */
function record(answer: unknown) {
  const built = answer as Partial<BuildResult> | null
  if (!built?.document || !built.checks) return
  const passed = built.checks.length > 0 && built.checks.every((c) => c.pass)
  note([`Built ${built.document}: geometry ${passed ? 'matches' : 'check FAILED'}.`, ...(built.warnings ?? [])].join(' '), passed)
}

async function call<T>(path: string, init?: RequestInit, system = cad): Promise<T> {
  let response: Response
  try {
    response = await fetch(path, { ...init, headers: { ...init?.headers, 'X-Cad': system } })
  } catch {
    throw new ApiError('The FastLib program is not running. Start it and reload this page.')
  }
  if (response.ok) {
    const answer = (await response.json()) as T
    record(answer)
    return answer
  }

  const failed = await said(response)
  note(failed, false)
  throw new ApiError(failed, response.status)
}

/** Like `call`, for an answer that is a file's text. */
async function callText(path: string, init: RequestInit): Promise<string> {
  let response: Response
  try {
    response = await fetch(path, init)
  } catch {
    throw new ApiError('The FastLib program is not running. Start it and reload this page.')
  }
  if (response.ok) return response.text()
  throw new ApiError(await said(response), response.status)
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
  /** Whether it says which bearings have a snap ring groove, and marks popular items. */
  grooves: boolean
  popular: boolean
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
  /** NSK's list only: what draws and builds it, and what to say about it. */
  request?: BearingRequest
  notes?: string[]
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
/** What to build besides the outside of a catalogue bearing. */
export type CatalogueOptions = { internals: boolean; seals: boolean }
const withOptions = (o: CatalogueOptions) => `?internals=${o.internals}&seals=${o.seals}`
export type CatalogueModel = { fileName: string; envelope: boolean; notes: string[]; sheet: DrawingSheet }

export type Macro = {
  id: string
  name: string
  group: string
  summary: string
  /** How to use it, from its page. */
  notes: string
  url: string
  /** Why it can't be run from here; null if it can. */
  blocked: string | null
  /** What it does that is hard to take back. */
  cautions: string[]
}

export type MacroSetting = {
  name: string
  type: 'text' | 'number' | 'flag' | 'choice' | 'name'
  value: string
  note: string
  choices: string[]
}

export type MacroLibrary = { date?: string; credit?: string; macros: Macro[] }
export type MacroDetail = { macro: Macro; settings: MacroSetting[]; source: string }

export const api = {
  macros: () => call<MacroLibrary>('/api/macros'),
  macro: (id: string) => call<MacroDetail>(`/api/macros/${encodeURIComponent(id)}`),
  runMacro: (id: string, values: Record<string, string>) => call<{ ran: boolean }>(`/api/macros/${encodeURIComponent(id)}/run`, post({ values }), 'solidworks'),
  /** The macros written for a CAD system, which runs them itself. */
  cadMacros: (system: string) => call<MacroLibrary>('/api/cad-macros', undefined, system),
  cadMacro: (id: string, system: string) => call<MacroDetail>(`/api/cad-macros/${encodeURIComponent(id)}`, undefined, system),
  runCadMacro: (id: string, values: Record<string, string>, system: string) =>
    call<{ ran: boolean; report: string }>(`/api/cad-macros/${encodeURIComponent(id)}/run`, post({ values }), system),
  systems: () => call<CadSystem[]>('/api/cad/systems'),
  materials: () => call<CadMaterial[]>('/api/cad/materials'),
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
  manage: () => call<ManageInfo>('/api/manage'),
  saveFolders: (folders: Partial<UserSettings>) => call<UserSettings>('/api/settings/folders', post(folders)),
  openFolder: (which: FolderKind) => call<{ opened: string }>('/api/folders/open', post({ which })),
  library: () => call<LibraryState>('/api/library'),
  libraryLocation: (inProgram: boolean) => call<LibraryState>('/api/library/location', post({ inProgram })),
  /** `expectedInVault`: what the page showed. The program refuses (409) when it would do the other thing by now. */
  libraryApply: (expectedInVault: boolean, keep?: Record<string, string[]>) => call<LibraryState>('/api/library/apply', post({ keep, expectedInVault })),
  libraryRevert: () => call<LibraryState>('/api/library/revert', post({})),
  pickFolder: (which: FolderKind) => call<UserSettings>('/api/folders/pick', post({ which })),
  pdmTest: () => call<{ connected: boolean; message: string; vault: string | null; root: string | null }>('/api/pdm/test', post({})),
  pdmInspect: (path: string) =>
    call<{ info: { inVault: boolean; checkedOutBy: string | null; checkedOutHere: boolean; state: string | null; revision: string | null } | null; message: string }>(
      '/api/pdm/inspect',
      post({ path }),
    ),
  /** The vault's part of this name, wherever it is in the vault. Null when there is none, or no such vault in use. */
  pdmFind: (name: string) => call<{ found: VaultPart | null }>('/api/pdm/find', post({ name })),
  pdmOpen: (name: string) => call<{ opened: string }>('/api/pdm/open', post({ name })),
  pdmCard: () => call<{ lines: CardLine[] }>('/api/pdm/card'),
  /** Makes the card variables that are missing, which takes an administrator of the vault. */
  pdmCardAdd: () => call<{ lines: CardLine[] }>('/api/pdm/card', post({})),
  setAutoSave: (enabled: boolean) => call<{ enabled: boolean }>('/api/settings/autosave', post({ enabled })),
  savePdm: (pdm: PdmSettings) => call<{ pdm: PdmSettings; notes: string[] }>('/api/settings/pdm', post(pdm)),
  saveLook: (look: string) => call<{ look: string }>('/api/settings/look', post({ look })),
  batchPlan: (batch: BatchRequest, folder: string) => call<BatchPlan>('/api/batch/plan', post({ batch, folder })),
  batchStart: (batch: BatchRequest, folder: string, replaceExisting: boolean) =>
    call<{ progress: BatchProgress | null }>('/api/batch/start', post({ batch, folder, replaceExisting })),
  batchProgress: () => call<{ progress: BatchProgress | null }>('/api/batch'),
  batchCancel: () => call<{ progress: BatchProgress | null }>('/api/batch/cancel', post()),
  profileTypes: () => call<ProfileType[]>('/api/profiles/types'),
  profileCsv: () => call<ProfileCsvState>('/api/profiles/csv'),
  importProfileCsv: (text: string) => call<ProfileCsvState>('/api/profiles/csv', post({ text })),
  clearProfileCsv: () => call<ProfileCsvState>('/api/profiles/csv/clear', post()),
  exportProfileCsv: () => callText('/api/profiles/csv/export', {}),
  checkProfile: (request: ProfileRequest) => call<Checked<ProfileEvaluation>>('/api/profiles/check', post(request)),
  buildProfile: (request: ProfileRequest) => call<ProfileBuildResult>('/api/profiles/build', post(request)),
  saveProfile: (documentTitle: string, folder: string, overwrite: boolean, test: boolean, system: string) =>
    call<ProfileSaveResult>('/api/profiles/save', post({ documentTitle, folder, overwrite, test, checkIn: pdmState.get().enabled ? pdmState.get().checkIn : undefined }), system),
  profileBatchPlan: (batch: ProfileBatchRequest, folder: string) =>
    call<BatchPlan>('/api/profiles/batch/plan', post({ batch, folder })),
  profileBatchStart: (batch: ProfileBatchRequest, folder: string, replaceExisting: boolean) =>
    call<{ progress: BatchProgress | null }>('/api/profiles/batch/start', post({ batch, folder, replaceExisting })),
  /** `system`: the CAD system the part was built in, which may not be the chosen one any more. */
  save: (documentTitle: string, folder: string, fileName: string, overwrite: boolean, bearing: boolean, system: string) =>
    call<SaveResult>('/api/cad/save', post({ documentTitle, folder, fileName, overwrite, bearing, checkIn: pdmState.get().enabled ? pdmState.get().checkIn : undefined }), system),
  /** The sheet as a DXF file's text. */
  exportDxf: (sheet: DrawingSheet) => callText('/api/drawing/dxf', post(sheet)),
  search: (q: string) => call<SearchResult[]>(`/api/search?q=${encodeURIComponent(q)}`),
  gearPage: () => call<GearPage>('/api/gears'),
  checkGear: (request: GearRequest) => call<Checked<GearEvaluation>>('/api/gears/check', post(request)),
  buildGear: (request: GearRequest) => call<BearingBuildResult>('/api/gears/build', post(request)),
  miscPage: () => call<MiscPage>('/api/misc'),
  checkMisc: (request: MiscRequest) => call<Checked<MiscEvaluation>>('/api/misc/check', post(request)),
  buildMisc: (request: MiscRequest) => call<BearingBuildResult>('/api/misc/build', post(request)),
  miscBatchPlan: (batch: MiscBatchRequest, folder: string) => call<BatchPlan>('/api/misc/batch/plan', post({ batch, folder })),
  miscBatchStart: (batch: MiscBatchRequest, folder: string, replaceExisting: boolean) =>
    call<{ progress: BatchProgress | null }>('/api/misc/batch/start', post({ batch, folder, replaceExisting })),
  bearingPage: (supplier: SupplierId) => call<BearingPage>(`/api/bearings/${supplier}`),

  catalogueState: (s: SupplierId) => call<CatalogueState>(`/api/${s}/catalogue`),
  searchCatalogue: (s: SupplierId, query: CatalogueQuery) => call<CatalogueMatches>(`/api/${s}/search`, post(query)),
  catalogueBearing: (s: SupplierId, b: CatalogueItem) => call<CatalogueDetail>(`/api/${s}/bearings/${b.table}/${b.row}/${b.index}`),
  scanAssembly: (s: SupplierId) => call<IdentifiedBearings>(`/api/${s}/scan`, post()),
  catalogueModel: (s: SupplierId, b: CatalogueItem, o: CatalogueOptions) =>
    call<CatalogueModel>(`/api/${s}/bearings/${b.table}/${b.row}/${b.index}/model${withOptions(o)}`),
  buildCatalogueBearing: (s: SupplierId, b: CatalogueItem, o: CatalogueOptions) =>
    call<BearingBuildResult>(`/api/${s}/bearings/${b.table}/${b.row}/${b.index}/build${withOptions(o)}`, post()),
  checkBearing: (request: BearingRequest) => call<Checked<BearingEvaluation>>('/api/bearings/check', post(request)),
  buildBearing: (request: BearingRequest) => call<BearingBuildResult>('/api/bearings/build', post(request)),
  bearingBatchPlan: (batch: BearingBatchRequest, folder: string) =>
    call<BatchPlan>('/api/bearings/batch/plan', post({ batch, folder })),
  bearingBatchStart: (batch: BearingBatchRequest, folder: string, replaceExisting: boolean) =>
    call<{ progress: BatchProgress | null }>('/api/bearings/batch/start', post({ batch, folder, replaceExisting })),
}

export type FolderKind = 'data' | 'parts' | 'batch' | 'profiles' | 'library' | LibraryPage

/** The library set-up: where it goes, what SOLIDWORKS' lists become, and the save folders. */
export type LibraryState = {
  root: string | null
  inVault: boolean
  /** The library goes next to the program instead of beside SOLIDWORKS' design library (PDM mode off). */
  inProgram: boolean
  problem: string | null
  /** Set up has been run and can be put back. */
  applied: boolean
  /** In PDMLite's vault: a folder for each tab, and the vault's folders take the place of the others in SOLIDWORKS. */
  byTab: boolean
  /** PDMLite is off, but SOLIDWORKS still uses the vault's folders. */
  vaultLeft: boolean
  folders: { path: string; exists: boolean }[] | null
  saveFolders: { label: string; current: string | null; after: string }[] | null
  locations: { key: string; label: string; current: string[]; after: string[]; changes: boolean
    /** With PDMLite: the folders that aren't in the vault, and whether they stay in SOLIDWORKS' list. */
    outside: { path: string; origin: 'Cad' | 'FastLib' | 'Own'; keep: boolean }[] }[] | null
  locationsNote: string | null
  notes: string[]
}
export type ManageInfo = {
  version: string | null
  runtime: string
  windows: string
  settingsFolder: string
  catalogue: { count: number; imported: string | null; nsk: number }
  installs: { name: string; icons: boolean; colours: boolean }[]
}
