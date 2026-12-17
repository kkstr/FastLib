"""Copies CodeStack's SOLIDWORKS macro library into the program.

    git clone --depth 1 https://github.com/xarial/codestack.git <folder outside this repository>
    python -I tools/import-codestack.py <that folder>

The macros are (c) Xarial Pty Limited under the MIT licence, which is copied with them. Their code is copied
unchanged; read what is new or changed before committing it, because the program runs it.
"""

import json
import re
import shutil
import subprocess
import sys
from pathlib import Path

SITE = 'https://www.codestack.net/'
TARGET = Path(__file__).resolve().parent.parent / 'src' / 'FastenerStudio.Core' / 'Macros' / 'codestack'

# Pages whose files are more than one macro: each entry is (suffix of the name, files that make it up)
SPLIT = {
    'solidworks-api/document/drawing/import-export-layers': [('Export', ['Export.vba']), ('Import', ['Import.vba'])],
    # WriteCsvFileUtf8.vba is another way of writing the file, to paste in by hand
    'solidworks-api/document/tables/export-table-csv': [('', ['Macro.vba'])],
    'solidworks-api/document/assembly/add-display-data-marks': [
        ('', ['Macro.vba']), ('Active Document', ['ActiveDocumentMacro.vba'])],
}

# Why a page's macro can't be run from here, where the code itself doesn't say
NEEDS_FORM = 'It has its own window, which has to be drawn in the SOLIDWORKS macro editor.'
NEEDS_CLASS = 'It needs a class module, which only a macro saved by the SOLIDWORKS editor can hold.'
NEEDS_PATH = 'It adds a feature that calls the macro back, so the macro has to be saved somewhere permanent.'
NOT_VBA = 'It is not a VBA macro (%s).'
BY_HAND = 'It has to be edited to name your own macro files before it can do anything.'
MANUAL = {
    'solidworks-api/application/frame/run-macros-group': BY_HAND,
}
# Found by trying each one in SOLIDWORKS with its first line made to leave at once: these don't compile
NEEDS_DM = 'It uses SOLIDWORKS Document Manager, which needs its own library reference and licence key.'
NO_COMPILE = {
    'solidworks-api/document/assembly/open-component-ldr': NEEDS_DM,
    'solidworks-document-manager-api/document/data-storage/custom-properties/excel-functions': NEEDS_DM,
}

LANGUAGES = {'.cs': 'C#', '.vb': 'VB.NET', '.ps1': 'PowerShell', '.vbs': 'VBScript'}


def front_matter(text):
    match = re.match(r'^﻿?---\s*\n(.*?)\n---\s*\n(.*)$', text, re.S)
    if not match:
        return {}, text
    data = {}
    for line in match.group(1).split('\n'):
        key, colon, value = line.partition(':')
        if colon:
            data[key.strip()] = value.strip().strip('"\'')
    return data, match.group(2)


def plain(markdown):
    """The page's instructions as plain paragraphs: no pictures, code, videos or advertising."""
    text = re.split(r'^#+\s*(CAD\+|Toolbar\+|Batch\+)', markdown, flags=re.M)[0]
    text = re.sub(r'(~~~|```).*?(\1)[^\n]*', '', text, flags=re.S)
    text = re.sub(r'\{%.*?%\}', '', text, flags=re.S)
    text = re.sub(r'!\[[^\]]*\]\([^)]*\)(\{[^}]*\})?', '', text)
    text = re.sub(r'\[([^\]]*)\]\([^)]*\)(\{[^}]*\})?', r'\1', text)
    text = re.sub(r'<[^>\n]+>', '', text)
    text = re.sub(r'^#+\s*', '', text, flags=re.M)
    text = re.sub(r'(\*{1,3}|`+)(?=\S)(.+?)(?<=\S)\1', r'\2', text)
    # An underscore only marks emphasis at the edges of a word: LAYER_NAME is left alone
    text = re.sub(r'(?<!\w)(_{1,2})(?=\S)(.+?)(?<=\S)\1(?!\w)', r'\2', text)
    paragraphs = [p.strip() for p in re.split(r'\n\s*\n', text) if p.strip()]
    kept, length = [], 0
    for paragraph in paragraphs:
        if length + len(paragraph) > 1500:
            break
        kept.append(paragraph)
        length += len(paragraph)
    return '\n\n'.join(kept)


def read(path):
    return path.read_text(encoding='utf-8-sig', errors='replace').replace('\r\n', '\n')


def code_only(text):
    return '\n'.join(line for line in text.split('\n') if not line.lstrip().startswith("'"))


def blocked(path, files, sources):
    if path in MANUAL:
        return MANUAL[path]
    code = code_only('\n'.join(sources))
    if re.search(r'InsertMacroFeature|swMacroFeature', code, re.I):
        return NEEDS_PATH
    if re.search(r'WithEvents|\bImplements\b', code, re.I) or len(files) > 1:
        forms = any(f.endswith('Form.vba') for f in files) or any(re.search(r'\bUnload\s|_Click\(|UserForm_', s) for s in sources)
        if forms:
            return NEEDS_FORM
        if len(files) > 1 and path not in SPLIT or re.search(r'WithEvents|\bImplements\b', code, re.I):
            return NEEDS_CLASS
    if not re.search(r'^\s*(Public\s+|Private\s+)?Sub\s+main\s*\(\s*\)', code, re.M | re.I):
        return 'It has no main procedure to start.'
    return NO_COMPILE.get(path)


def main(repo):
    commit = subprocess.run(['git', '-C', str(repo), 'log', '-1', '--format=%H %cs'], capture_output=True,
                            text=True, check=True).stdout.split()
    if TARGET.exists():
        shutil.rmtree(TARGET)
    TARGET.mkdir(parents=True)
    shutil.copyfile(repo / 'LICENSE.md', TARGET / 'LICENSE.md')

    pages = []
    for index in sorted(repo.rglob('index.md')):
        data, body = front_matter(read(index))
        if data.get('layout') == 'sw-tool':
            pages.append((index.parent, data, body))

    macros, used = [], set()
    for folder, data, body in pages:
        path = folder.relative_to(repo).as_posix()
        identity = folder.name
        if identity in used:
            identity = f'{folder.parent.name}-{folder.name}'
        used.add(identity)

        sources_here = sorted(p.name for p in folder.iterdir() if p.suffix.lower() == '.vba')
        other = sorted({LANGUAGES[p.suffix.lower()] for p in folder.iterdir() if p.suffix.lower() in LANGUAGES})
        entries = SPLIT.get(path, [('', sources_here)])
        for suffix, files in entries:
            name = data.get('caption') or data.get('title') or folder.name
            entry = {
                'id': identity + ('-' + suffix.lower().replace(' ', '-') if suffix else ''),
                'name': name + (f' ({suffix})' if suffix else ''),
                'group': data.get('group') or 'Other',
                'summary': data.get('description', ''),
                'notes': plain(body),
                'url': SITE + path + '/',
                'files': files,
                'blocked': None,
            }
            if not files:
                entry['blocked'] = NOT_VBA % ', '.join(other or ['no code on the page'])
            else:
                sources = [read(folder / f) for f in files]
                # Pages with several files that make one macro are judged whole, but split ones on their own
                entry['blocked'] = blocked(path, files if path not in SPLIT else files[:1], sources)
                destination = TARGET / identity
                destination.mkdir(exist_ok=True)
                for f in files:
                    shutil.copyfile(folder / f, destination / f)
                entry['folder'] = identity
            macros.append(entry)

    macros.sort(key=lambda m: (m['group'], m['name']))
    library = {'source': 'https://github.com/xarial/codestack', 'commit': commit[0], 'date': commit[1], 'macros': macros}
    (TARGET / 'library.json').write_text(json.dumps(library, indent=1, ensure_ascii=False) + '\n', encoding='utf-8',
                                         newline='\n')
    print(f'{len(pages)} pages, {len(macros)} entries, {sum(not m["blocked"] for m in macros)} can run')


if __name__ == '__main__':
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    main(Path(sys.argv[1]).resolve())
