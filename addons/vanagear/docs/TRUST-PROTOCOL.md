# Trust chat protocol (version 1)

The vanatrust addon (addons/vanatrust) talks to the server's Trust commands through chat, because an Ashita addon has no other
way to reach the server. The server half is `scripts/commands/trustgear.lua`, `trustuse.lua` and
`modules/vanadreams/lua/trust_use.lua` in the server repo. The client half is `addons/vanatrust/vanatrust.lua` (VanaGear's old `vg/trusts.lua`, which sent sets, was removed in 0.3.0). Change one side, change the other.

## Client to server (VanaTrust 0.8.1+: chat packet 0x0B5, kind 0, sent at once and never shown; older versions and VanaGear: `/say`, one line every 1.2 s)

| Line | Meaning |
|---|---|
| `!trustgear <entity> info` | Ask about a Trust you called. |
| `!trustuse <entity> info` | Ask which actions you switched off for it. |
| `!trustgear <entity> <set> <16 item ids>` | Save a set (slot order Main 0 to Back 15). |
| `!trustgear <entity> <set> clear` | Delete a set. |
| `!trustuse <entity> on\|off <action>` | Switch an action on or off. |
| `!trustgear <entity> @<trust id>:<request> <set> <ids>` | A save with a request id, so the server can confirm it. |

## Server to client (hidden from chat by the client)

| Line | Meaning |
|---|---|
| `[VG trust] <entity>\|<name>\|<job>\|<sub>\|<level>\|<trust id>\|save1` | Who the Trust is. `\|<trust id>\|save1` is protocol 1: it says the server confirms saves. |
| `[VG uses] <entity>\|<action>:<kind>,...` | What the Trust uses. |
| `[VG off] <entity>\|<key>,...` | Actions you switched off. |
| `[VG saved] <entity>\|<trust id>\|<request>` | A save with that request id was kept. |

The newer windows of VanaTrust have their own lines, written down in `addons/vanatrust/contracts/`: `orders.json` (main window),
`trustlist.json` (gambits) and `trustwear.json` (gear).

## Rules

- A server whose `[VG trust]` line has no `save1` is older. The client still sends sets, says so in chat
  once, and cannot tell whether they arrived.
- A save is retried up to 3 times, 5 s apart, until its `[VG saved]` receipt arrives. After the third
  try the client says so in chat once; changing the set or pressing Send in the Trust tab tries again.
- Add new fields at the end of a line, and a new token after `save1`. Never reorder existing ones.

`tests/trusts.py` checks the version and the older-server case; `tests/trust_persistence.py` checks saves
against the server half.
