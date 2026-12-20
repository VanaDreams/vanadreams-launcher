# Pet jobs • offline review

The job files record the original guide comparisons by level. This pass checked the existing 1–30, 31–60, 61–75 and 76–99 overrides against those notes and spot-checked the linked references. No numeric weight changes or golden equipment changes were justified. This was not an independent reconstruction of every historical guide.

- **VG-27 PUP** — Accuracy and DEX lead the early melee bands. Later bands add attack, haste and multi-hit priorities. PetTP remains separate from the four role overlays. The shooter previously dropped its prepared PetRangedWS for PetAtk as the action started. Ranger now keeps its ranged set, spells use PupMage and named overrides win. [Puppetmaster reference](https://ffxi.gamerescape.com/wiki/Puppetmaster)
- **VG-29 BST** — Accuracy and CHR support early melee and Charm. Later bands distinguish Reward MND and potency, melee and pet gear. Reward and Charm now apply their own sets once. Named jug and food choices still use the existing commands. [Beastmaster leveling guide](https://ffximobdb.com/guides/beastmaster)
- **VG-33 DRG** — Early accuracy gives way to TP and haste priorities. All four jumps resolve their own equipment. A missing wyvern move name now preserves the fallback without aborting the handler. [Dragoon guide](https://www.ffxiah.com/node/182)
- **VG-44 SMN** — MP and perpetuation, Ward skill, refresh and specialized physical and magical pact weights remain separate. Verified BPDelay, Astral Conduit suppression, Ward, debuff, physical and magical actions and return to PetIdle. [Summoner guide](https://www.ffxiah.com/forum/topic/46440/the-6th-ministrys-secret-a-summoners-guide-v2/85/)

Run tests/review_pets.py, tests/templates_run.py and tests/ranged_priority.py. Real-character confirmation remains outstanding for all four jobs. Check equipment during action resolution as well as before and after it. Existing custom handlers need the corresponding template edits applied manually.
