# VanaTrust for Ashita v4

Install the vanatrust folder in Ashita\\addons, then use `/addon load vanatrust` in game.

## Trust controls and gambits

**Version:** VanaTrust 0.5.0. Gambit lists need a server with list1; an older server shows the 0.4 editor instead.

**Where:** In game on VanaDreams, through the VanaTrust Ashita addon.

**How:** Type /vanatrust to open or close the panel. You can also use /vanatrust show and /vanatrust hide. Summon a Trust first to see its available controls.

## Your lineup

The panel shows your own active summons when the server supports protocol v1, along with the Trust's effective level, your unrestricted job level, role, gear source and current orders. A Classic restriction or independent Trust cap can change the effective Trust level. Choose **Lead** beside one of your summons, or **First called** for the default leader.

## Orders

- **Follow** – standard engagement while your party travels.
- **Assist** – Trusts react when you engage.
- **Defend** – respond to threats against the selected player without initiating free pulls.
- **Hunt** – the chosen Trust leads eligible fights and others follow.
- **Camp** – defend from the party's camp behavior.
- **Hold** – hold position/order.
- **Retreat** – disengage and withdraw.
- **Reset** – restore standard engagement and clear the saved leader and pull/defend selections.

Choose the pull difficulty while hunting. Low accepts Easy Prey through ordinary Even Match. Farm also accepts Too Weak. High accepts high Even Match and tougher enemies. NM uses the impossible-to-gauge classification. Defend can target you or a same-zone party member. New autonomous pulls pause during serious injury, when the selected protected player is unavailable, or when the explicitly selected leader disappears. Choose a new leader or First called to resume once conditions permit. Sleeping enemies are avoided during autonomous target acquisition.

Corresponding chat commands include:

- !trustorder follow|assist|defend|hunt|camp|hold|retreat|reset
- !trustlead <Trust name or ID|first>
- !trustaggro <low|farm|high|nm|defend> [protected party member ID]
- !trustengage off|on (saved numeric 1 is legacy assist)

## Gambit lists

Press a Trust's name under **Gambits**. Its window shows what it does as a list, read from the top: it does the first thing that works, then starts again from the top. Emergencies go first, attacks last.

Each rule has three parts:

- **Who** to watch: any ally, the ally with the lowest HP, 3 or more allies, you, the Trust itself, the ally with hate, the tank, melee, ranged or caster allies, a KO'd player, or the enemy.
- **When** to act: HP, MP and TP, ailments and buffs, hate, what the enemy is doing, its weaknesses, resistances, family, level and stats, magic bursts and skillchains, how many enemies are on you, jobs, a timer and more. **And...** adds up to four conditions to one rule.
- **Do**: any spell or ability the Trust's main and support jobs have at its level, weapon skills for its weapon, and its own special moves. **Best** picks the strongest one it can cast now.

Good to know:

- A list starts as the Trust's normal behavior. Nothing changes until you change it, and **Back to normal** undoes it all.
- Rules with a dash describe special behavior of that Trust. They can be moved or switched off, not edited.
- Buffs, enfeebles and status cures only go to someone who needs them, so "Any ally: always, Haste" does not recast.
- Weapon skills are rules too. Without one, the Trust saves its TP.
- There are 8 sets per Trust, and ready-made plans to start from.
- Gear follows the list: with automatic gear on, the server builds sets for what your rules use.
- Left out: teleports, Warp, Escape and Tractor, and anything that needs a pet or a special item, unless the Trust already uses it.

## Gambits and actions (older servers)

Use the category and individual action checkboxes to enable or disable existing Trust spells, abilities and weapon skills. Choices apply to that Trust identity and persist when you dismiss and summon it again. A disabled category can prevent an individual action in that category even if its individual switch is on. **Reset abilities** restores all switches.

Equivalent chat commands:

- !trustuse <Trust> – list disabled actions
- !trustuse <Trust> off <action or category>
- !trustuse <Trust> on <action or category>
- !trustuse <Trust> reset

Supported categories include cure, nuke, enfeebling, enhancing, dark, divine, song, ninjutsu, bluemagic, geomancy, summoning, magic, ability and weaponskill.

### Gambit editor

Choose **Edit gambits** beside your Trust. Select a rule to change its condition (always, HP/MP percentage, TP, or missing HP), condition value, target and priority. A lower priority number acts sooner. Party-targeted templates may be narrowed to the owner or the Trust itself; enemy and self-targeted templates retain their original target.

Every spell, ability and weapon skill rule the Trust casts or uses is listed, with its conditions in words (for example "party: no protect"). Rules with several conditions, status checks, special targets or scripted picks show **Its conditions and target are fixed**: you can switch them on or off and change their priority, but not their conditions. Plain attacks are not listed.

Use **Save rule** to persist the changes. An editable base rule can have one extra copy, which gives it a different condition or priority while retaining the same underlying action. The checkbox enables or disables that rule; the action and category switches above still apply. **Restore default** removes a base-rule override, **Remove copy** deletes an extra rule and **Reset gambits** restores the Trust's templates. Changes persist by Trust identity through dismissal and resummoning. Multi-condition, scripted and special mechanics are not offered for editing. The editor does not create arbitrary actions or Lua scripts.

The panel waits for server confirmation before showing the updated rules. If an older server lacks the gambit editor feature, the existing action switches remain available.

## Gear and coordination

Use !trustgear auto on or !trustgear auto off to select automatic gear behavior. Manual sets retain their existing priority. Gear remains subject to inventory availability and eligible equipment rules.

Use !trustcoord on or !trustcoord off for the optional skillchain and burst coordination. The coordination feature yields to urgent survival actions.

## Diagnostics and reporting

Enable diagnostics with !truststatus on. Use !truststatus or !truststatus <Trust name or ID> to inspect your own summons. Disable them with !truststatus off. If a Trust behaves unexpectedly, use !report to include the available owner-scoped decision history with your report.

## Compatibility

Protocol v1 provides the server-confirmed roster and tagged save replies. The gambit1 capability is required to show the gambit editor. The addon waits for confirmation of action changes on compatible servers and refreshes the displayed state if confirmation times out. Older servers can expose the legacy ability controls using their existing owner checks, while newer category, order, coordination and diagnostics features require the matching server update. Summoning restrictions, pet orders and battlefield-specific eligibility remain governed by their respective game mechanics.

## Valaineral and balance

Valaineral retains Uriel Blade, which requires earned TP and excludes sleeping, neutral and unrelated claimed secondary targets. Sanguine Blade becomes available when he meets the underlying Sword skill requirement. Lower-level Trusts cannot use the high-level weapon skill early. These restrictions apply to his automatic combat decisions.

## Changes

- **0.5.0**: Gambit lists. Build each Trust's behavior from who, when and do, with up to four conditions a rule, 8 sets and ready-made plans (needs the server update).
- **0.4.2**: Trusts that only use weapon skills (Maximilian, Teodor, Prishe II...) or auras say so in the gambit editor instead of showing an empty list.
- **0.4.1**: The panel reads the server's answers again. 0.4.0 only read lines reported with chat mode 29, which the game does not use for them, so it waited on "Asking the server what ... uses" forever and never showed **Edit gambits**. Actions with hyphens in their names (Double-Up) are listed correctly, every gambit is listed (needs the server update), and a lost answer is asked again after 20 s.
