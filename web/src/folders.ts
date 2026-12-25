import { useEffect, useState } from 'react'
import { api, type FolderSetting, type LibraryPage, type UserSettings } from './api'

const CHANGED = 'fastlib-folders'

/** Tells the folder boxes already on screen that the folders were changed under Manage. */
export const foldersChanged = (settings: UserSettings) => window.dispatchEvent(new CustomEvent(CHANGED, { detail: settings }))

/** A folder box, filled with the folder last used for its kind of file, or with PDMLite the tab's folder in the vault. */
export function useRememberedFolder(key: FolderSetting, page: LibraryPage) {
  const [folder, setFolder] = useState('')
  useEffect(() => {
    api.settings().then(
      (s) => setFolder((f) => f || s.tabFolders?.[page] || s[key] || ''),
      () => {},
    )
    const changed = (e: Event) => {
      const s = (e as CustomEvent<UserSettings>).detail
      setFolder(s.tabFolders?.[page] ?? s[key] ?? '')
    }
    window.addEventListener(CHANGED, changed)
    return () => window.removeEventListener(CHANGED, changed)
  }, [key, page])
  return [folder, setFolder] as const
}
