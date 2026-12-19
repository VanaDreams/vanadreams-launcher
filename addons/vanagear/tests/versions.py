"""VanaGear's version agrees everywhere it is written (Seeder VG-8, FFXI Addons M459).

    python addons/vanagear/tests/versions.py

Checks that addon.version in vanagear.lua, the vanagear entry in catalog.json and in the launcher's
bundled launcher/VanadreamsLauncher/assets/catalog.json, and the newest heading in CHANGELOG.md all
name the same version. tools/bump_vanagear.py changes all four together.
"""
import json
import re
import sys
from pathlib import Path

ADDON = Path(__file__).resolve().parent.parent
ROOT = ADDON.parent.parent


def versions():
    found = {}
    lua = (ADDON / 'vanagear.lua').read_text(encoding='utf-8')
    m = re.search(r"addon\.version\s*=\s*'([^']+)'", lua)
    found['vanagear.lua'] = m[1] if m else None
    for rel in ('catalog.json', 'launcher/VanadreamsLauncher/assets/catalog.json'):
        data = json.loads((ROOT / rel).read_text(encoding='utf-8-sig'))
        entry = next((i for i in data.get('items', []) if i.get('id') == 'vanagear'), None)
        found[rel] = entry.get('version') if entry else None
    log = (ADDON / 'CHANGELOG.md').read_text(encoding='utf-8')
    m = re.search(r'^## (\d+\.\d+\.\d+)', log, re.M)
    found['CHANGELOG.md'] = m[1] if m else None
    return found


def main():
    found = versions()
    for where, v in found.items():
        print(f'{where:<50} {v}')
    if len(set(found.values())) != 1 or None in found.values():
        print('FAIL: the versions disagree. Use tools/bump_vanagear.py to change them together.')
        return 1
    print('PASS')
    return 0


if __name__ == '__main__':
    sys.exit(main())
