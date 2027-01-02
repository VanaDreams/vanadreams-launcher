# VanaTrust for Ashita v4

Install the vanatrust folder in Ashita\\addons, then use `/addon load vanatrust` in game.

## Trust controls and gambits

**Version:** VanaTrust 0.8.1. The main and Gambits windows need a server with list1, and the Gear window one with gear1. An older server shows what it can do.

**Where:** In game on VanaDreams, through the VanaTrust Ashita addon.

**How:** Type /vanatrust, or /vt for short, to open or close the panel. You can also use /vanatrust show and /vanatrust hide. Summon a Trust first to see its available controls.

## Main window

A gold button is on. The line of words under the buttons says what the order you picked does.

**Fight**

- **Follow:** they follow you, and attack after you land your first hit.
- **Assist:** they follow you, and attack as soon as you start a fight.
- **Defend:** they follow you, and fight anything that attacks the one they protect.
- **Camp:** the same as Defend, but they stay where they are.
- **Hunt:** they look for enemies and start fights on their own.

**Stop fighting**

- **Hold:** they stop and stay where they are.
- **Retreat:** they stop and follow you.

Some orders ask one or two more things:

- **What to hunt** (Hunt): **Easy** is Easy Prey up to a normal Even Match. **Farm** adds Too Weak. **Tough** is a strong Even Match and up. **NM** is only enemies that are impossible to gauge. If none is gold, your last choice is still used.
- **Who to protect** (Defend and Camp): you, or a player in your party who is in the same zone.
- **Who goes first** (Defend, Camp and Hunt): the Trust that leads. The others follow it.

**Your Trusts** lists who is out, what each one is good at, and a **Gear** and a **Gambits** button for each.

**Pick their gear for them:** the server dresses each Trust from gear you carry and are not wearing. Sets you made yourself stay.

**More options**

- **Team up on skillchains:** they time weapon skills and magic bursts together. Healing still comes first.
- **Show what they wait for:** says beside each Trust what it is doing or waiting for.
- **First Trust called goes first:** forgets who you picked to lead.
- **Back to normal:** Follow, protect you, easy enemies, first Trust called leads. Gambits and gear stay.

Good to know:

- Hunting pauses when someone is badly hurt, when the player they protect is gone, or when the Trust you picked to lead is gone.
- They leave sleeping enemies alone.
- A level limit can lower a Trust's level.

Chat commands that do the same:

- !trustorder follow|assist|defend|hunt|camp|hold|retreat|reset
- !trustlead <Trust name or ID|first>
- !trustaggro <low|farm|high|nm|defend> [protected party member ID]
- !trustengage off|on (saved numeric 1 is legacy assist)

## Gambit lists

Press **Gambits** beside a Trust. The window works like the gambits in Final Fantasy XII. Each line is one rule: a **target** on the left and an **action** on the right.

"Ally: HP < 33%" with "Best cure" means: when someone in the party is below 33% HP, cure them. If nobody is, the Trust tries the next line. It does the first rule that works, then starts again from the top. Emergencies go first, attacks last.

- **Change a rule:** click its target or its action, then pick from the choices beside the list. It is saved at once.
- **Add a rule:** click **Add a target** on the last line, then pick an action.
- **Move up, Move down, Remove:** click a rule first. **Undo** takes back your last changes.
- **On / Off** beside a rule skips it without losing it. **Gambits: On** switches the whole list.
- **Another Trust:** use the tabs at the top.
- **Set:** each Trust keeps 8 lists, so a boss can have its own.
- **Start from:** fill the list with a ready-made plan, the Trust's normal behavior, or nothing. If you made your own list, it asks before replacing it, because that can't be undone.
- **More choices:** **Show** lists HP, MP and TP, ailments, buffs, weaknesses, the fight, the party and more. **Custom number...** sets an exact value. **Add condition** makes a rule need up to four things at once.
- An orange number with **!** marks a rule that will hardly ever run because a rule above it covers the same case.

Good to know:

- A list starts as the Trust's normal behavior. Nothing changes until you change it, and **Start from: Normal behavior** undoes it all.
- Some rules are special behavior of that Trust. They can be moved or switched off, not changed or removed.
- High and low attack, defense and so on are compared with the Trust itself.
- Buffs, enfeebles and status cures only go to someone who needs them, so "Any ally: always, Haste" does not recast.
- Weapon skills are rules too. Without one, the Trust saves its TP.
- There are 8 sets per Trust, and ready-made plans to start from.
- Gear follows the list: with automatic gear on, the server builds sets for what your rules use.
- Left out: teleports, Warp, Escape and Tractor, and anything that needs a pet or a special item, unless the Trust already uses it.

## Gear

Press **Gear** beside a Trust to see what it really wears, slot by slot. The server dresses it from gear you carry and are not wearing. The gear stays yours.

- **Show what they wear for:** Fighting is worn for the whole fight. Weapon skills, cures, nukes and the rest go on for a moment, then come off. Only what this Trust uses is listed.
- **Choose a piece:** click a slot, then a piece. It is saved at once, and the server fills the other slots around it.
- **Compare:** point at a piece. Its description and your own copy's augments show beside what is worn now, with the bag each one is in.
- **Automatic:** gives the slot back to the server. **All automatic again** does it for the whole set. **Undo** takes back your last changes.

The word beside each slot says who chose it: **Automatic**, **Your pick**, **Saved by you** (a set saved by hand) or **Fighting** (the Fighting piece stays on). **Waiting** means your pick can't be worn now. Point at it to see why.

Good to know:

- Grey pieces can't be used now. The line under them says why: you are wearing it, another Trust has it, or the Trust's level is too low.
- If two Trusts want the same piece, the one you called first keeps it. The other wears its next best until it is free.
- Picks are kept for each Trust, also after you dismiss it.
- Pieces in your Mog Safe, Satchel and other storage are not listed. A Trust can use your Inventory and Wardrobes.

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

- **0.8.1**: Clicks go straight to the server. No wait between them, and VanaTrust's own commands no longer show in chat. `/vt` opens the window too.
- **0.8.0**: A **Gear** window for each Trust: what it wears for each kind of action, and your own choice for any slot, with descriptions, augments and the bag each piece is in (needs the server update).
- **0.7.0**: A new main window. What is on is gold, each order says what it does, and only the choices that matter for it are shown. Rarely used buttons are under **More options**.
- **0.6.0**: The gambit window is laid out like Final Fantasy XII: one line a rule, target on the left, action on the right, choices beside the list. Trust tabs, Undo, quicker clicks, and a question before your own list is replaced. The panel also works with the Timestamp addon on.
- **0.5.0**: Gambit lists. Build each Trust's behavior from who, when and do, with up to four conditions a rule, 8 sets and ready-made plans (needs the server update).
- **0.4.2**: Trusts that only use weapon skills (Maximilian, Teodor, Prishe II...) or auras say so in the gambit editor instead of showing an empty list.
- **0.4.1**: The panel reads the server's answers again. 0.4.0 only read lines reported with chat mode 29, which the game does not use for them, so it waited on "Asking the server what ... uses" forever and never showed **Edit gambits**. Actions with hyphens in their names (Double-Up) are listed correctly, every gambit is listed (needs the server update), and a lost answer is asked again after 20 s.
