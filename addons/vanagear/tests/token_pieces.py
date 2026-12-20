r"""Off-game test (Seeder VG-19): a piece that adds next to nothing is not swapped in for idle.

Players on Discord (19 Nov, 7 Dec 2026) saw VanaGear "obsess over the Bastokan Ring" (HP+3) over the
Rajas Ring: idle valued the three HP a little and nothing else in the ring slot at all, so every time
they stopped fighting the Rajas Ring came off. Idle sets now leave a slot alone when the best piece
adds less than score.MinGain, so the ring you fought in stays on. Fighting and damage-taken sets are
not affected.

    python addons/vanagear/tests/token_pieces.py
"""
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import golden  # noqa: E402

GEAR = "Bastokan Ring|Rajas Ring|Sniper's Ring|Woodsman Ring"


def rings(text):
    sets, cur = {}, None
    for line in text.splitlines():
        if line and not line.startswith((' ', '#')):
            cur = line
            sets[cur] = []
        elif line.strip().startswith('Ring') and cur:
            sets[cur].append(line.split(None, 1)[1])
    return sets


items = golden.load_items()
bad = []
for job, level, sub, sublevel in [('WAR', 75, 'NIN', 37), ('SAM', 99, 'WAR', 49), ('BLM', 75, 'WHM', 37), ('PLD', 60, 'WAR', 30), ('PLD', 75, 'WAR', 37), ('PLD', 99, 'WAR', 49)]:
    text, _, _, _ = golden.build((f'{job}{level}', job, level, sub, sublevel, GEAR, None), items)
    sets = rings(text)
    if 'Bastokan Ring' in sets.get('Idle', []):
        bad.append(f'{job}{level}: Idle still swaps in the Bastokan Ring')
    if job != 'BLM' and 'Rajas Ring' not in sets.get('Tp_Default', []):
        bad.append(f'{job}{level}: Tp_Default lost the Rajas Ring: {sets.get("Tp_Default")}')
    if job == 'PLD' and level == 60 and set(sets['Tp_Acc']) != {"Sniper's Ring", 'Woodsman Ring'}:
        bad.append('PLD60: dedicated accuracy set lost accuracy rings')
    if job == 'WAR' and 'Bastokan Ring' not in sets.get('Dt', []):
        bad.append(f'{job}{level}: Dt should still take every point (Bastokan Ring HP)')
for line in bad:
    print('FAIL ' + line)
print('PASS' if not bad else 'FAILED')
sys.exit(1 if bad else 0)
