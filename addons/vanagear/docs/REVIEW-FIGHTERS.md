# Fighter and ranged job checks

The candidate uses the guide priorities recorded in the headers and band comments of each matching `jobs/<JOB>.lua`. Live guide pages could not be independently rechecked. These values are local scoring weights, not game percentages. No new weights or golden selections were needed for the two handler corrections.

Run `python addons/vanagear/tests/review_fighters.py` from the launcher checkout. The test resolves weights through the planner at levels 30, 60, 75 and 99 and runs each template against simulated combat state. The sequence in each row follows those four levels.

| Ticket | Weight checked across the four bands | Handler checks |
|---|---|---|
| VG-28 COR | Midshot ranged accuracy 2 / 2 / 2 / 1.5 | Roll and Double-Up, damage and accuracy shots, saved Fire Shot and Triple Shot |
| VG-32 DNC | TP accuracy 1.5 / 1.5 / 1.2 / 0.8 | Box Step, Curing Waltz III and Climactic weapon skill |
| VG-34 DRK | TP double attack 1 / 1 / 2 / 2 | Souleater with Last Resort. Saved Absorb-STR slots now win over the shared Absorb layer |
| VG-36 MNK | TP accuracy 1 / 1.5 / 1.2 / 0.8 | Footwork in hybrid mode |
| VG-40 RNG | Midshot Store TP 1 / 1.5 / 2 / 2.5 | Velocity plus Flurry II and Barrage ordering |
| VG-42 SAM | TP Store TP 0 / 2.5 / 3 / 2.2 | Seigan with Third Eye honors accuracy mode and no longer overwrites Proc gear |
| VG-45 THF | TP triple attack 0 / 0 / 3 / 3.5 | Combined Sneak and Trick Attack, then weapon-specific gear |
| VG-46 WAR | TP accuracy 1 / 1.5 / 1 / 0.6 | Berserk, insufficient TP and Upheaval at 1000 TP |

Real character checks remain open. Verify actual slot changes with a fresh profile and a backed-up customized profile. On COR, compare the Earp and Chrono Bullet pair with the addon loaded and unloaded separately from the Quick Draw check. On DRK, save one slot for Absorb-STR and ensure other slots continue to use Absorb. On SAM, compare Proc and accuracy with both buffs active.
