import { expect, test } from '@playwright/test'
import { asked, box, buildPart, later, library, open, pdm, plan, progress, Refused, saved, settings, shown, tab } from './program'
import type { BatchRequest, FastenerRequest, GearRequest, SearchResult, SaveResult } from '../src/api'

type Start = { folder: string; replaceExisting: boolean; batch: BatchRequest }

test.describe('batch', () => {
  test('never starts with a plan of other settings, and asks about what will be replaced', async ({ page }) => {
    const starts: Start[] = []
    const questions: string[] = []
    await open(page, {
      'POST /batch/plan': (r) => (asked<Start>(r).batch.template.typeId === 'iso4014' ? later(1500, plan(0, 1446)) : plan(2)),
      'POST /batch/start': (r) => {
        starts.push(asked<Start>(r))
        return { progress: progress() }
      },
    })
    page.on('dialog', (d) => {
      questions.push(d.message())
      void d.accept()
    })
    await page.getByRole('button', { name: 'Batch Library' }).click()
    await page.getByLabel('Replace existing files').check()
    const start = page.getByRole('button', { name: /^Build and save/ })
    await expect(start).toHaveText('Build and save 2 parts')

    await page.getByRole('button', { name: 'Hex Bolt' }).click()
    await expect(shown(page, 'iso4014_M10x1.5x40.SLDPRT')).toBeVisible()
    await page.locator('details.batch button.primary').click({ timeout: 1000 }).catch(() => undefined)
    expect(starts).toEqual([])

    await expect(start).toHaveText('Build and save 1446 parts')
    await start.click()
    await expect.poll(() => starts.length).toBe(1)
    expect(questions).toHaveLength(1)
    expect(questions[0]).toContain('1446 part(s)')
  })

  test('asks about the files that are there when it starts, not when the plan was made', async ({ page }) => {
    const questions: string[] = []
    let there = 0
    await open(page, { 'POST /batch/plan': () => plan(5 - there, there), 'POST /batch/start': () => ({ progress: progress() }) })
    page.on('dialog', (d) => {
      questions.push(d.message())
      void d.dismiss()
    })
    await page.getByRole('button', { name: 'Batch Library' }).click()
    await page.getByLabel('Replace existing files').check()
    await expect(page.getByRole('button', { name: 'Build and save 5 parts' })).toBeEnabled()
    there = 3
    await page.getByRole('button', { name: 'Build and save 5 parts' }).click()
    await expect.poll(() => questions.length).toBe(1)
    expect(questions[0]).toContain('3 part(s)')
  })

  test('leaves out what the vault won’t let go of when it asks', async ({ page }) => {
    const questions: string[] = []
    const vault = { add: 0, checkOut: 5, lockedByOthers: 3, outside: 0, lockedList: [], limited: false, refused: 2, refusedList: [], elsewhere: 0, elsewhereFolders: [] }
    await open(page, { 'POST /batch/plan': () => ({ ...plan(0, 10), vault: { plan: vault } }) })
    page.on('dialog', (d) => {
      questions.push(d.message())
      void d.dismiss()
    })
    await page.getByRole('button', { name: 'Batch Library' }).click()
    await page.getByLabel('Replace existing files').check()
    await page.getByRole('button', { name: 'Build and save 5 parts' }).click()
    await expect.poll(() => questions.length).toBe(1)
    expect(questions[0]).toContain('5 part(s)')
  })

  test('starts once on a double click, and keeps Build Part waiting meanwhile', async ({ page }) => {
    let starts = 0
    let running = false
    await open(page, {
      'GET /batch': () => ({ progress: running ? progress() : null }),
      'POST /batch/start': async () => {
        starts++
        await later(800, null)
        running = true
        return { progress: progress() }
      },
    })
    await page.getByRole('button', { name: 'Batch Library' }).click()
    await page.getByRole('button', { name: 'Build and save 10 parts' }).dblclick()
    await expect(buildPart(page)).toBeDisabled({ timeout: 500 })
    await expect(shown(page, 'Building one 1 of 10 done')).toBeVisible()
    expect(starts).toBe(1)
  })

  test('says when cancelling failed', async ({ page }) => {
    await open(page, { 'GET /batch': () => ({ progress: progress() }), 'POST /batch/cancel': () => new Refused(500, { title: 'It went wrong' }) })
    await page.getByRole('button', { name: 'Cancel after this part' }).click()
    await expect(shown(page, 'It went wrong')).toBeVisible()
  })
})

test.describe('saving', () => {
  const failed = saved({ message: 'Saved, but the vault check-in failed', documentTitle: 'iso4017_M10.SLDPRT', checkInFailed: true })

  test('a failed check-in stays in sight when the settings and the tab change, and can be tried again', async ({ page }) => {
    const saves: { documentTitle: string; overwrite: boolean; folder: string }[] = []
    await open(page, {
      'POST /cad/save': (r): Promise<SaveResult> => {
        saves.push(asked(r))
        return later(700, saves.length === 1 ? failed : saved({ message: 'Checked in as P-1' }))
      },
    })
    await buildPart(page).click()
    await page.getByRole('button', { name: 'Save as iso4017_M10.SLDPRT' }).click()
    await expect(buildPart(page)).toBeDisabled({ timeout: 500 })
    await box(page, 'Size').selectOption('M12')
    await expect(shown(page, 'the vault check-in failed')).toBeVisible()
    await tab(page, 'Gears')
    await expect(shown(page, 'the vault check-in failed')).toBeVisible()

    await page.getByRole('button', { name: 'Check in again' }).click()
    await expect(shown(page, 'Checked in as P-1')).toBeVisible()
    await expect(page.getByText('the vault check-in failed').filter({ visible: true })).toHaveCount(0)
    expect(saves[1]).toMatchObject({ documentTitle: 'iso4017_M10.SLDPRT', overwrite: true, folder: 'C:\\Parts' })
  })

  test('a failed check-in is shown until it is dismissed', async ({ page }) => {
    await open(page, { 'POST /cad/save': () => failed })
    await buildPart(page).click()
    await page.getByRole('button', { name: 'Save as iso4017_M10.SLDPRT' }).click()
    await expect(shown(page, 'the vault check-in failed')).toBeVisible()
    await tab(page, 'Nuts & Washers')
    await page.getByRole('button', { name: 'Dismiss' }).click()
    await expect(page.getByText('the vault check-in failed').filter({ visible: true })).toHaveCount(0)
  })

  test('automatic saving waits until the folder has been typed', async ({ page }) => {
    const folders: string[] = []
    await open(page, {
      'GET /settings': () => settings({ autoSave: true, outputFolder: null }),
      'POST /cad/save': (r) => {
        folders.push(asked<{ folder: string }>(r).folder)
        return saved()
      },
    })
    await buildPart(page).click()
    await box(page, 'Save to folder').pressSequentially('C:\\Lib', { delay: 30 })
    await box(page, 'Save to folder').press('Tab')
    await expect(shown(page, 'Saved it')).toBeVisible()
    expect(folders).toEqual(['C:\\Lib'])
  })
})

test.describe('Library Set-up', () => {
  const inVault = library({ root: 'C:\\Vault\\Hardware', inVault: true, byTab: true })

  test('is read again when PDMLite is switched on, and says which one it showed', async ({ page }) => {
    let on = false
    const applied: unknown[] = []
    const questions: string[] = []
    await open(page, {
      'GET /library': () => (on ? inVault : library()),
      'POST /settings/pdm': () => {
        on = true
        return { pdm: pdm({ enabled: true }), notes: [] }
      },
      'POST /library/apply': (r) => {
        applied.push(r.postDataJSON())
        return { ...inVault, applied: true }
      },
    })
    page.on('dialog', (d) => {
      questions.push(d.message())
      void d.accept()
    })
    await tab(page, 'Manage')
    await page.getByRole('button', { name: 'Library Set-up' }).click()
    await expect(shown(page, 'C:\\Program\\Library')).toBeVisible()
    await page.getByRole('button', { name: /^PDM/ }).click()
    await page.getByLabel('Use a PDM vault').check()
    await expect(page.locator('.library-root')).toHaveText('C:\\Vault\\Hardware')
    await page.keyboard.press('Escape') // the menu, not the dialog under it
    await page.getByRole('button', { name: 'Set up', exact: true }).click()
    await expect.poll(() => applied.length).toBe(1)
    expect(questions[0]).toContain('C:\\Vault\\Hardware')
    expect(applied[0]).toMatchObject({ expectedInVault: true })
  })

  test('shows what the program has now after it refused', async ({ page }) => {
    let reads = 0
    await open(page, {
      'GET /library': () => (reads++ < 2 ? library() : inVault), // the page asks twice on opening (StrictMode)
      'POST /library/apply': () => new Refused(409, { error: 'The library would go somewhere else now' }),
    })
    page.on('dialog', (d) => void d.accept())
    await tab(page, 'Manage')
    await page.getByRole('button', { name: 'Library Set-up' }).click()
    await expect(shown(page, 'C:\\Program\\Library')).toBeVisible()
    await page.getByRole('button', { name: 'Set up', exact: true }).click()
    await expect(shown(page, 'The library would go somewhere else now')).toBeVisible()
    await expect(page.locator('.library-root')).toHaveText('C:\\Vault\\Hardware')
  })
})

test('a check that fails takes the old part off the page', async ({ page }) => {
  let broken = true
  const { size } = { size: 'M12' }
  await open(page, {
    'POST /fasteners/check': (r) => {
      const f = asked<FastenerRequest>(r)
      if (f.size === size && broken) return new Refused(500, { title: 'It went wrong' })
      const name = `${f.typeId}_${f.size}x1.5x40`
      return {
        sheet: null,
        evaluation: { valid: true, problems: [], deviations: [], suggestion: null, standard: '', fileName: `${name}.SLDPRT`, description: '', isCustom: false, dimensions: [], properties: {}, grade: '', material: '', length: 40, pitch: 1.5 },
      }
    },
  })
  await box(page, 'Size').selectOption(size)
  await expect(shown(page, 'It went wrong')).toBeVisible()
  await expect(page.getByText('iso4017_M10x1.5x40.SLDPRT')).toHaveCount(0)
  await expect(buildPart(page)).toBeDisabled()
  broken = false
  await page.getByRole('button', { name: 'Check again' }).click()
  await expect(shown(page, 'iso4017_M12x1.5x40.SLDPRT')).toBeVisible()
  await expect(buildPart(page)).toBeEnabled()
})

test.describe('numbers', () => {
  const type = async (page: Parameters<typeof box>[0], name: string, text: string) => {
    await box(page, name).press('Control+A')
    if (text === '') await box(page, name).press('Delete')
    else await box(page, name).pressSequentially(text, { delay: 20 })
  }

  test('a length is read with a comma or a point, as it was typed', async ({ page }) => {
    await open(page)
    for (const [text, read] of [['22,5', '22.5'], ['22.5', '22.5'], ['30', '30']]) {
      await type(page, 'Length (mm)', text)
      await expect(shown(page, `iso4017_M10x1.5x${read}.SLDPRT`)).toBeVisible()
      await expect(box(page, 'Length (mm)')).toHaveValue(text)
    }
  })

  test('an emptied length stays empty while something else is typed', async ({ page }) => {
    await open(page)
    await box(page, 'Length (mm)').press('End')
    await box(page, 'Length (mm)').press('Backspace')
    await box(page, 'Length (mm)').press('Backspace')
    await box(page, 'Length (mm)').pressSequentially('35')
    await expect(shown(page, 'iso4017_M10x1.5x35.SLDPRT')).toBeVisible()
    await type(page, 'Length (mm)', '')
    await box(page, 'Length (mm)').press('Tab')
    await expect(box(page, 'Length (mm)')).toHaveValue('40') // the usual one, which is what is built
  })

  test('a dimension below 1 is not eaten while it is typed', async ({ page }) => {
    let height: number | undefined
    await open(page)
    page.on('request', (r) => {
      if (r.url().endsWith('/fasteners/check')) height = asked<FastenerRequest>(r).dimensions?.k
    })
    await page.locator('summary').filter({ hasText: 'Dimensions', visible: true }).click()
    const field = page.locator('tr').filter({ hasText: 'Head height k' }).locator('input')
    await field.pressSequentially('0,05', { delay: 20 })
    await expect.poll(() => height).toBe(0.05)
    await expect(field).toHaveValue('0,05')
  })

  test('nothing is built from a box that can’t be read', async ({ page }) => {
    const sent: (number | null | undefined)[] = []
    await open(page)
    page.on('request', (r) => {
      if (r.url().endsWith('/gears/check')) sent.push(asked<GearRequest>(r).values?.module)
    })
    await tab(page, 'Gears')
    await expect(shown(page, 'module 2.SLDPRT')).toBeVisible()
    await type(page, 'Module', '2,5')
    await expect(shown(page, 'module 2.5.SLDPRT')).toBeVisible()
    for (const text of ['-', '2..5', '1,250.5', 'two']) {
      await type(page, 'Module', text)
      await expect(shown(page, /can’t be read/)).toBeVisible()
      await expect(buildPart(page)).toBeDisabled()
      await expect(box(page, 'Module')).toHaveValue(text)
    }
    expect(sent).not.toContain(null)
    await type(page, 'Module', '3')
    await expect(shown(page, 'module 3.SLDPRT')).toBeVisible()
    await expect(buildPart(page)).toBeEnabled()
  })
})

test.describe('the rest of the page', () => {
  test('the first search opens the part that was picked', async ({ page }) => {
    await open(page)
    await page.getByLabel('Search parts').fill('o-ring')
    await page.getByRole('option', { name: /O-ring/ }).click()
    await expect(shown(page, 'iso3601.SLDPRT')).toBeVisible()
  })

  test('a slow answer to an older search is dropped', async ({ page }) => {
    const hit = (title: string): SearchResult => ({ kind: 'misc', page: 'misc', typeId: 'iso3601', title, standard: '', size: null, length: null, pitch: null, detail: '' })
    await open(page, { 'GET /search': (r) => (r.url().endsWith('q=nut') ? later(600, [hit('old')]) : [hit('new')]) })
    await page.getByLabel('Search parts').fill('nut')
    await page.waitForTimeout(250)
    await page.getByLabel('Search parts').fill('nut m8')
    await expect(page.getByRole('option', { name: 'new' })).toBeVisible()
    await page.waitForTimeout(600)
    await expect(page.getByRole('option', { name: 'new' })).toBeVisible()
  })

  test('the offer of another type keeps the length', async ({ page }) => {
    await open(page)
    await page.getByRole('button', { name: 'Hex Bolt' }).click()
    await box(page, 'Length (mm)').fill('20')
    await page.getByRole('button', { name: 'Build it fully threaded instead?' }).click()
    await expect(shown(page, 'iso4017_M10x1.5x20.SLDPRT')).toBeVisible()
  })

  test('own sizes are only removed or replaced after a question', async ({ page }) => {
    const sent: string[] = []
    const csv = (r: { url: () => string }) => {
      sent.push(r.url())
      return { active: true, report: 'CSV: 1 sizes added', types: 1 }
    }
    await open(page, { 'GET /profiles/csv': () => ({ active: true, report: 'CSV: 1 sizes added', types: 1 }), 'POST /profiles/csv': csv, 'POST /profiles/csv/clear': csv })
    const questions: string[] = []
    page.on('dialog', (d) => {
      questions.push(d.message())
      void d.dismiss()
    })
    await tab(page, 'Weldments')
    await page.locator('summary').filter({ hasText: 'Your own sizes' }).click()
    await page.getByRole('button', { name: 'Remove my sizes' }).click()
    await expect.poll(() => questions.length).toBe(1)
    const file = page.getByLabel('Profile sizes CSV')
    await file.setInputFiles({ name: 'a.csv', mimeType: 'text/csv', buffer: Buffer.from('some,other\nfile,1') })
    await expect(shown(page, /no sizes/)).toBeVisible()
    await file.setInputFiles({ name: 'a.csv', mimeType: 'text/csv', buffer: Buffer.from('AU_SHS,51 x 51 x 3,,51,51,3,6,3') })
    await expect.poll(() => questions.length).toBe(2)
    expect(sent).toEqual([])
  })

  test('the PDM menu keeps what is typed until something else is clicked', async ({ page }) => {
    await open(page, { 'GET /settings': () => settings({ pdm: pdm({ enabled: true, system: 'solidworks', vaultName: 'V' }) }) })
    await page.getByRole('button', { name: /^PDM/ }).click()
    await page.getByLabel('Library folder in the vault').fill('Typed')
    await page.locator('.pdm-note').first().click()
    await expect(page.getByLabel('Library folder in the vault')).toHaveValue('Typed')
    await page.locator('.sheet-area').first().click({ position: { x: 20, y: 400 } })
    await expect(page.getByLabel('Library folder in the vault')).toHaveCount(0)
  })

  test('each part offers its own lengths', async ({ page }) => {
    await open(page, {
      'GET /fasteners/iso4017/M10/options': () => ({ pitches: [], lengths: [20, 25], defaultLength: 40 }),
      'GET /fasteners/iso2338/6/options': () => ({ pitches: [], lengths: [12, 16], defaultLength: 16 }),
    })
    await tab(page, 'Misc Hardware')
    await page.getByRole('button', { name: 'Dowel Pin' }).click()
    const offered = () => box(page, 'Length (mm)').evaluate((e: HTMLInputElement) => [...(e.list?.options ?? [])].map((o) => o.value))
    await expect.poll(offered).toEqual(['12', '16'])
  })

  test('says why a file could not be exported or read', async ({ page }) => {
    const said: string[] = []
    await open(page, { 'POST /drawing/dxf': () => new Refused(400, { error: 'No such arc' }), 'POST /profiles/csv': () => new Refused(400, { error: 'Not a CSV' }) })
    page.on('dialog', (d) => {
      said.push(d.message())
      void d.accept()
    })
    await page.getByRole('button', { name: 'Export DXF' }).click()
    await expect.poll(() => said.join()).toContain('No such arc')
    await tab(page, 'Weldments')
    await page.locator('summary').filter({ hasText: 'Your own sizes' }).click()
    await page.getByLabel('Profile sizes CSV').setInputFiles({ name: 'a.csv', mimeType: 'text/csv', buffer: Buffer.from('AU_SHS,51 x 51 x 3,,51,51,3,6,3') })
    await expect(shown(page, 'Not a CSV')).toBeVisible()
  })

  test('Back goes to the tab before, and Escape closes a dialog', async ({ page }) => {
    await open(page)
    await tab(page, 'Gears')
    await tab(page, 'Weldments')
    await page.goBack()
    await expect(shown(page, 'module 2.SLDPRT')).toBeVisible()
    await tab(page, 'Manage')
    await page.getByRole('button', { name: 'Library Set-up' }).click()
    await expect(page.getByRole('heading', { name: 'Library set-up' })).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(page.getByRole('heading', { name: 'Library set-up' })).toHaveCount(0)
  })
})
