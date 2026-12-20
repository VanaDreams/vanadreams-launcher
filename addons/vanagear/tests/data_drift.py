"""VG-9. Require checked-in gear tables to match a clean generation from the paired server."""
import os
from pathlib import Path
import subprocess
import sys

root = Path(__file__).resolve().parents[3]
server = Path(os.environ.get('VANAGEAR_SERVER_ROOT', root.parent / 'vanadreams'))
result = subprocess.run(
    [sys.executable, str(root / 'tools/gearstats/refresh.py'), str(server), '--check'],
    stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
)
print(result.stdout)
if result.returncode:
    raise SystemExit(result.returncode)
