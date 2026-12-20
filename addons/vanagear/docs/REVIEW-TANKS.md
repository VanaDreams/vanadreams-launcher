# Tank job review

The weights below follow the priorities recorded in the job files. The original guide sites were unavailable for a full independent recheck. Run tests/bands.py, tests/templates_run.py, tests/token_pieces.py and tests/golden.py. Confirm actual slot changes with a real character before closing these reviews.

## VG-37 Ninja

The early bands favor evasion and accurate swings. At 61–75 the template prioritizes haste and recast for shadows. At 76–99 it uses faster casts, shadow bonuses and stronger mitigation. No numerical change was needed. Tested Utsusemi, Kurayami, Kakka and Katon under Burst and Futae. Only the elemental spell must gain the two overlays. Verify shadow replacement timing in game.

## VG-38 Paladin

The early VIT and HP priorities remain. At 31–60 and 61–75 the normal melee mode was discarding Store TP. It now inherits the job's existing weight of 1, as it does at 76–99. With only Rajas, Sniper's, Woodsman and Bastokan available, Rajas enters normal melee at 60 and 75 and remains at 99. The accuracy mode still picks both accuracy rings at 60. No item is forced by name.

HP and VIT together could also trigger a small Bastokan idle swap. Above 30 the PLD idle threshold is 0.5 weighted points, roughly 10 HP. The builder now passes the chosen minimum through scoring. Tested Flash, Reprisal and cycling Main, MEVA and None. In game compare actual ring slots before and after disengaging, with the tank overlay on and off.

## VG-41 Rune Fencer

Early levels retain baseline mitigation, then gain evasion and enmity. Parry weight rises from 0.3 to 0.4 at 61 and endgame adds HP. Main tank overlay now values parry and Inquartata instead of shield block. Verified all eight rune activations avoid swaps, Battuta equips Enmity then its own set once, and Flash combines hate and interruption gear. Confirm ability resolution and equipment during Foil and Battuta in game.
