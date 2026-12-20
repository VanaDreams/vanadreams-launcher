# VanaGear changes

## 0.3.1 — Unity equipment bonuses and build timings

- The first build loads the equipment table across several frames. Use /vg perf to check the time spent on a build.
- The Japanese set hint wraps on its own row. A failed save keeps your entry for retry, and a successful save opens the selected set.
- Self-targeted Bard chains work without an enemy selected. Quick abilities and instant songs are checked on the next frame.
- GearSwap import handles explicit and negated pet validity checks.
- Every job gets a basic Engaged set. Your sets explains missing sets and gear eligibility.
- The launcher translates simple GearSwap equip rules and lists skipped handlers in the profile.
- Separated the embedded LuAshitacast engine, profile editing and window code. Existing profile imports remain available.
- Equipment scores include the server's maximum Unity bonuses, including separate avatar bonuses for Summoner. Updated poison spell data and equipment modifier names.
- `/vg perf` reports the first item load and the latest completed set build. Rebuilds reuse slot eligibility checks across sets and discard them when the build ends.
- **Show sets** opens your current set. GearSwap exports accept multiword names and report failed saves.
- **Your commands** includes editable Lua examples for fishing, pets, ammunition and rings. Updated Bard song timing and job templates.

### Job review fixes

- PLD keeps Store TP in normal melee from level 31 and avoids small idle swaps. RUN values parry gear in the main tank set and skips equipment swaps for elemental runes.
- PUP keeps ranged gear during automaton attacks and uses mage gear for spells. BST applies Reward and Charm once. DRG handles missing breath names.
- WHM separates Cura from Curaga for Misery. BLU limits Diffusion gear to enhancing spells.
- DRK preserves saved Absorb spell choices. SAM keeps Proc gear while Third Eye is active.

- Blue Mage now selects the appropriate physical, magical, debuff, buff and cure sets. White Wind keeps its own HP weighting, and physical stuns can use Chain Affinity gear.
- Geomancer selects Indi and Geo sets consistently. Luopan damage-taken gear respects the remaining damage reduction cap.
- Ninja selects the appropriate shadow, debuff, elemental and buff sets. Elemental ninjutsu now scores the server's gear bonus.
- Ranger combines Velocity Shot and Flurry preshot bonuses. Samurai and Monk retain stance bonuses with accuracy and hybrid TP modes.
- Updated level-based weights for Ranger, Samurai, Thief, Warrior and White Mage. Added level-99 gear snapshots for every remaining job.
- Existing customized Lua profiles keep their handlers. The template changes apply to newly generated profiles unless the corresponding handlers are updated.

## 0.3.0 — Trust gear moves to the server and the vanatrust addon

- Trust gear is no longer VanaGear's job. The Trust tabs, the `/vg trusts` command and everything that sent Trust sets over chat are gone. The server now picks Trust gear itself from what you carry and are not wearing (`!trustgear auto on|off`), and the vanatrust addon (0.2.0) lists what each Trust uses with a switch each. Sets already saved on the server stay as they were. VanaGear is back to being the gear swapper for your own character.

## 0.2.13 — A bad set no longer stops the rebuild

- Trust gear: the chat protocol with the server is written down (docs/TRUST-PROTOCOL.md) and numbered. An older server is named in chat once, and a save the server never confirms after 3 tries is reported instead of dropped silently.
- If one set fails to build, the rest still build and chat lists what was skipped. Before, the build stuck on that set every frame and never rebuilt again until a reload.

## 0.2.12 — Simple window, no token idle swaps

- Zoning no longer rebuilds the sets by itself: after the zone wait it rebuilds only if the wardrobes/bags changed since the last build (or nothing is built yet). Job, level and weapon changes and `/vg build` still rebuild.
- New players get a short window on `/vg`: one coloured word and a sentence saying whether your gear
  is being swapped right now, and if not why (just zoned in with a countdown, luashitacast also loaded,
  paused, your own profile in charge, or pieces your sets want that you don't carry), the set you are
  wearing, and four buttons: Rebuild now, Pause/Resume swapping, Fix (unloads luashitacast when that is
  the problem) and Show everything.
- Players who already have VanaGear settings keep the full window. `/vg simple on | off` or the Settings
  tab switches between them. Japanese text included.
- Idle sets no longer swap in a piece that adds next to nothing (a level-1 ring's HP+3 over the Rajas
  Ring you fought in): the slot keeps what you were wearing. Fighting and damage-taken sets still take
  every point.
- Bard: Your commands has a `foursong` example (Nightingale, Troubadour, then four songs, each as soon as
  the one before finishes, no hand-tuned waits). Fill it from the Use button and change the songs.
- `/vg idle plain` (and Plain in the Settings tab) never swaps to the regen or refresh idle by itself,
  for a bard with MP who doesn't want refresh gear on whenever it dips. Movement still goes on while moving.

## 0.2.11 — Item stats caught up with the server

- Regenerated the gear data from the server tables (vanadreams `80419c12`): 2,566 item stats
  that were missing are now scored, across 804 items, so sets pick from the gear's real stats.
- Ability and weaponskill gear hints refreshed from the same server tree (Jump, Shield Bash and others).
- Weaponskills only a weapon grants (Blitz and the other new skill-level-0 ones) get a set only while
  that weapon is in the main hand (or ranged slot). Learned Empyrean, Mythic and similar weaponskills get a
  set from level 75, for the jobs that can use them.

## 0.2.10 — Trust saves survive resummons

- Keep gear and action edits pending until the server confirms them.
- Retry unconfirmed edits on the next summon of the same Trust. Existing gear profiles and saved choices are reused.

## 0.2.9 — English and Japanese display support

- Auto follows Ashita's addon language; Settings and `/vg language auto|en|ja`
  provide a saved manual choice. `/vg language` reports the active selection.
- Japanese translations cover the main interface, Settings, command help,
  instructions and common messages. Missing entries retain English.
- A bundled M PLUS 1p Japanese font and its SIL Open Font License are included;
  no Windows font installation is needed.
- UI text stays UTF-8; translated game-chat messages use CP932. Legacy messages
  with non-ASCII bytes of unknown origin keep their wording and bytes intact.
- English and Japanese controls use the same canonical ImGui IDs. This upgrade
  may reset ImGui-only window/control state once; language changes then share it.
- Saved set names, profile keys, item IDs, gameplay commands and client resource
  language are unchanged. Switching VanaGear's display language does not change
  the language of the FFXI client itself.
- Language catalogs support future additions with English fallback and format
  validation. Chinese, Hindi, Spanish and French translations are not included.

This is a local release candidate. In-game rendering, layout and reload behavior
have not yet been verified. Japanese wording remains a draft for speaker review.
