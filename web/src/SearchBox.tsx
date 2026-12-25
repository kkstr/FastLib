import { useEffect, useRef, useState } from 'react'
import { api, type SearchResult } from './api'
import { message } from './message'

/** The search at the top right: one box over every family. Ctrl+K or "/" gets to it. */
export function SearchBox({ onPick }: { onPick: (r: SearchResult) => void }) {
  const [text, setText] = useState('')
  const [found, setFound] = useState<{ for: string; results: SearchResult[]; error?: string } | null>(null)
  const [open, setOpen] = useState(false)
  const [at, setAt] = useState(0)
  const input = useRef<HTMLInputElement>(null)

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const typing = e.target instanceof HTMLElement && ['INPUT', 'SELECT', 'TEXTAREA'].includes(e.target.tagName)
      if ((e.key === 'k' && (e.ctrlKey || e.metaKey)) || (e.key === '/' && !typing)) {
        e.preventDefault()
        input.current?.focus()
        input.current?.select()
      }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const query = text.trim()
  useEffect(() => {
    if (query === '') return
    let stale = false
    const timer = setTimeout(() => {
      api.search(query).then(
        (results) => {
          if (stale) return
          setFound({ for: query, results })
          setAt(0)
        },
        (e: unknown) => {
          if (!stale) setFound({ for: query, results: [], error: message(e) })
        },
      )
    }, 120)
    return () => {
      stale = true
      clearTimeout(timer)
    }
  }, [query])

  const results = query !== '' && found?.for === query ? found.results : []
  const pick = (r: SearchResult) => {
    setText('')
    setOpen(false)
    input.current?.blur()
    onPick(r)
  }

  return (
    <div className="title-search" onBlur={(e) => { if (!e.currentTarget.contains(e.relatedTarget)) setOpen(false) }}>
      <input
        ref={input}
        type="search"
        aria-label="Search parts"
        placeholder="Search parts (Ctrl+K)"
        value={text}
        onChange={(e) => {
          setText(e.target.value)
          setOpen(true)
        }}
        onFocus={() => setOpen(true)}
        onKeyDown={(e) => {
          if (e.key === 'ArrowDown') {
            e.preventDefault()
            setAt((a) => Math.min(a + 1, results.length - 1))
          } else if (e.key === 'ArrowUp') {
            e.preventDefault()
            setAt((a) => Math.max(a - 1, 0))
          } else if (e.key === 'Enter' && results[at]) {
            pick(results[at])
          } else if (e.key === 'Escape') {
            e.stopPropagation()
            setOpen(false)
            input.current?.blur()
          }
        }}
      />
      {open && query !== '' && (
        <div className="title-list search-list" role="listbox">
          {found?.for === query && found.error && <p className="hint" role="alert">The search failed: {found.error}</p>}
          {results.length === 0 && found?.for === query && !found.error && <p className="hint">Nothing found. Try a size such as M8x30, or a word such as socket, nut, circlip.</p>}
          {results.map((r, i) => (
            <button key={`${r.kind}${r.typeId}`} type="button" role="option" aria-selected={i === at} onMouseDown={(e) => e.preventDefault()} onClick={() => pick(r)}>
              <span><strong>{r.title}</strong></span>
              <small>{[r.standard, r.detail !== r.standard ? r.detail : ''].filter(Boolean).join(' · ')}</small>
            </button>
          ))}
        </div>
      )}
    </div>
  )
}
