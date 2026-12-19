"""Runs every off-game VanaGear test and prints one line per script, then a total.

    python addons/vanagear/tests/run_all.py            # every test
    python addons/vanagear/tests/run_all.py bands run  # only these
    python addons/vanagear/tests/run_all.py --skip stat_names --skip trust_persistence

Works on Windows, Linux and macOS (see portable.py). Needs lupa, and fontTools for
localization_font. Set VANAGEAR_SERVER_ROOT to a vanadreams checkout for stat_names and
trust_persistence; trust_persistence needs a tree that has the Trust-persistence server half
(branch merge/vanagear-trust-persistence-20261218 until it is merged, Seeder VG-1).
Exits 1 if any test fails.
"""
import builtins
import contextlib
import io
import re
import runpy
import sys
import time
import traceback
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import portable  # noqa: E402,F401  (patches lupa before any test imports it)

SKIP = {'portable.py', 'run_all.py'}
# a test that prints one of these failed, even if it forgot to exit non-zero
FAIL_LINE = re.compile(r'^\s*(FAIL\b|FAILED\b|\d+ (failed|unknown)$|MISSING/UNEXPECTED SET)', re.M)


def main(argv):
    names, skip = [], set()
    it = iter(argv)
    for a in it:
        if a == '--skip':
            n = next(it)
            skip.add(n if n.endswith('.py') else n + '.py')
        else:
            names.append(a)
    scripts = sorted(p for p in HERE.glob('*.py') if p.name not in SKIP | skip)
    for n in sorted(skip):
        print(f'SKIP  {n}')
    if names:
        wanted = {n if n.endswith('.py') else n + '.py' for n in names}
        scripts = [p for p in scripts if p.name in wanted]
    failed = []
    for script in scripts:
        out = io.StringIO()
        start = time.perf_counter()
        ok = True
        sys.argv = [str(script)]   # tests (unittest.main, run.py) read their own argv
        try:
            with contextlib.redirect_stdout(out), contextlib.redirect_stderr(out):
                runpy.run_path(str(script), init_globals={'__builtins__': builtins}, run_name='__main__')
        except SystemExit as e:
            ok = e.code in (None, 0)
        except BaseException:
            ok = False
            out.write(traceback.format_exc())
        if ok and FAIL_LINE.search(out.getvalue()):
            ok = False
        secs = time.perf_counter() - start
        print(f"{'PASS' if ok else 'FAIL'}  {script.name:<28} {secs:5.1f}s")
        if not ok:
            failed.append(script.name)
            tail = out.getvalue().strip().splitlines()[-8:]
            for line in tail:
                print('      ' + line)
    print(f"\n{len(scripts) - len(failed)} of {len(scripts)} passed")
    return 1 if failed else 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
