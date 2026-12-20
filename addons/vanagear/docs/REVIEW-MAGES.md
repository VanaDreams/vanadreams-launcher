# Mage job review

Checked the four level bands (1–30, 31–60, 61–75, 76–99) against the guide notes embedded in each job file. External guide pages were unavailable for independent rechecking. Retained existing numerical weights. The evidence supports the priorities below, not exact optimal stat ratios.

| Ticket | Weight progression | Actual template cases in tests/review_mages.py |
|---|---|---|
| VG-30 BLM | Early INT and recovery, skill and accuracy through artifact levels, burst and damage at high level | Fire IV with Burst |
| VG-31 BLU | Physical and melee accuracy, then spell-specific damage, accuracy and White Wind HP | Physical stun with Chain Affinity, healing, buffs and barriers with Diffusion |
| VG-35 GEO | Shared defaults through 75 given sparse low-level guidance, then geomancy skill and Indi duration | Indi-Fury versus Geo-Fury |
| VG-39 RDM | Enfeebling INT and MND, Fast Cast, enhancing skill and duration, late melee tuning | Composure on self Haste and Saboteur on Slow |
| VG-43 SCH | INT and MND, artifact casting and Sublimation, then healing, enhancing and burst | Rapture Cure III and matching-weather Klimaform Fire IV |
| VG-47 WHM | MP and MND, cure potency and cast time, then Cursna and enhancing | Solace Cure IV, return to Engaged, Misery Cura versus Curaga |

WHM now restricts the Cura prefix to the actual Cura line. BLU limits Diffusion gear to enhancing spells, including skill-based barriers and Occultation. Checked the server spell scripts under scripts/actions/spells/white and scripts/actions/spells/blue plus scripts/globals/bluemagic.lua. Custom handlers need equivalent edits. Existing golden sets are unchanged because these are routing fixes. Confirm actual equipped slots and buff transitions in Ashita on each job.
