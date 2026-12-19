"""Bump VanaGear's version everywhere at once (Seeder VG-8, FFXI Addons M459).

    python tools/bump_vanagear.py 0.2.12 "Unity bonuses count in scoring"

Writes the new version into addons/vanagear/vanagear.lua, the vanagear entry of catalog.json and of
launcher/VanadreamsLauncher/assets/catalog.json, and adds a "## <version> — <title>" heading with an
empty bullet to the top of addons/vanagear/CHANGELOG.md for you to fill in. Files keep their bytes
and line endings apart from the changed text. Refuses a version that is not higher than the current
one. Commits nothing; addons/vanagear/tests/versions.py checks the result.
"""
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
ADDON = ROOT / 'addons' / 'vanagear'
CATALOGS = [ROOT / 'catalog.json', ROOT / 'launcher' / 'VanadreamsLauncher' / 'assets' / 'catalog.json']


def parse(v):
    if not re.fullmatch(r'\d+\.\d+\.\d+', v):
        raise SystemExit(f'Not a version: {v} (want X.Y.Z)')
    return tuple(int(p) for p in v.split('.'))


def replace_once(data, old, new, where):
    if data.count(old) < 1:
        raise SystemExit(f'Could not find {old!r} in {where}')
    return data.replace(old, new, 1)


def main(argv):
    if len(argv) != 2:
        raise SystemExit(__doc__)
    new, title = argv
    lua_path = ADDON / 'vanagear.lua'
    lua = lua_path.read_bytes()
    m = re.search(rb"addon\.version\s*=\s*'([^']+)';", lua)
    current = m[1].decode()
    if parse(new) <= parse(current):
        raise SystemExit(f'{new} is not higher than the current {current}')

    lua_path.write_bytes(lua[:m.start(1)] + new.encode() + lua[m.end(1):])

    for path in CATALOGS:
        data = path.read_bytes()
        start = data.index(b'"id": "vanagear"')
        m = re.compile(rb'"version": "([^"]+)"').search(data, start)
        if m is None or m[1].decode() != current:
            raise SystemExit(f'{path.relative_to(ROOT)}: vanagear entry is at {m and m[1].decode()}, not {current}')
        path.write_bytes(data[:m.start(1)] + new.encode() + data[m.end(1):])

    log_path = ADDON / 'CHANGELOG.md'
    log = log_path.read_bytes()
    eol = b'\r\n' if b'\r\n' in log else b'\n'
    heading = f'## {new} — {title}'.encode('utf-8') + eol + eol + b'- ' + eol + eol
    first = log.index(b'## ')
    log_path.write_bytes(log[:first] + heading + log[first:])

    print(f'VanaGear {current} -> {new}: vanagear.lua, both catalogs, CHANGELOG.md heading added.')
    print('Fill in the changelog bullet, then run addons/vanagear/tests/run_all.py.')


if __name__ == '__main__':
    main(sys.argv[1:])
