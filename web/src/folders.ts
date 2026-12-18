import { useEffect, useState } from 'react'
import { api, type FolderSetting, type UserSettings } from './api'

const CHANGED = 'fastlib-folders'

/** Tells the folder boxes already on screen that the folders were changed under Manage. */
export const foldersChanged = (settings: UserSettings) => window.dispatchEvent(new CustomEvent(CHANGED, { detail: settings }))

/** A folder box, filled with the folder last used for its kind of file. */
export function useRememberedFolder(key: FolderSetting) {
  const [folder, setFolder] = useState('')
  useEffect(() => {
    api.settings().then(
      (s) => setFolder((f) => f || s[key] || ''),
      () => {},
    )
    const changed = (e: Event) => setFolder((e as CustomEvent<UserSettings>).detail[key] ?? '')
    window.addEventListener(CHANGED, changed)
    return () => window.removeEventListener(CHANGED, changed)
  }, [key])
  return [folder, setFolder] as const
}
