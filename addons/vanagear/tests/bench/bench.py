r"""How long VanaGear's work takes, off game, in the same LuaJIT the game uses (Seeder VG-11).

    python addons/vanagear/tests/bench/bench.py            # table of timings
    python addons/vanagear/tests/bench/bench.py --jit-off  # match the addon startup setting
    python addons/vanagear/tests/bench/bench.py --json     # the same, for comparing runs

Not a test (run_all.py only runs the scripts beside it): numbers vary by machine, so compare runs on
one machine. What it times:
- one full build (every set) for a job with N pieces carried, as a rebuild on job change, level up or
  zoning does it;
- one call of the pieces of the /vg window that run every frame while it is open.
"""
import json
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
import golden  # noqa: E402

PROBES = {
    # commands.Lines() (the window asks for it on every frame it is open) walks every carried piece in this:
    "use.Words() (in Lines)": "local u = require('vg.use'); return function() return u.Words() end",
}


def timed(fn, n):
    start = time.perf_counter()
    for _ in range(n):
        fn()
    return (time.perf_counter() - start) / n * 1000


def main(as_json):
    if '--jit-off' in sys.argv:
        golden.PRELUDE = 'jit.off()\n' + golden.PRELUDE
    items = golden.load_items()
    rows = []
    for job, level, sub, sublevel in [('WAR', 99, 'SAM', 49), ('BRD', 99, 'WHM', 49), ('BST', 99, 'DNC', 49)]:
        for pieces in (320, 640, 1280):
            golden.SAMPLE_SIZE = pieces
            fixture = (f'{job}{level}', job, level, sub, sublevel, 'sample', None)
            text, secs, count, _ = golden.build(fixture, items)
            row = {'job': job, 'pieces': count, 'build_ms': round(secs * 1000, 1), 'sets': text.count('\n\n')}
            L = golden.LAST_RUNTIME
            # build_ms also includes the fixture setup. Use the live counters for direct comparisons.
            p = L.eval("require('vg.core').LastBuild")
            row.update(items_ms=round(L.eval("require('vg.data').ItemsLoadMs"), 1),
                       work_ms=round(p.work, 1), peak_tick_ms=round(p.peak, 1), ticks=p.ticks)
            for label, code in PROBES.items():
                fn = L.execute(code)
                fn()   # warm up
                row[label + ' ms'] = round(timed(fn, 50), 3)
            rows.append(row)
    if as_json:
        print(json.dumps(rows, indent=1))
        return
    cols = list(rows[0])
    print('  '.join(f'{c:>18}' for c in cols))
    for r in rows:
        print('  '.join(f'{r[c]:>18}' for c in cols))


if __name__ == '__main__':
    main('--json' in sys.argv[1:])
