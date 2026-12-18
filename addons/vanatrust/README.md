# VanaTrust for Ashita v4

Copy the whole **vanatrust** folder to Ashita's **addons** folder. In FFXI on VanaDreams, use
`/addon load vanatrust`, then `/vanatrust` to open or close the panel.

- **Current lineup:** view the Trusts currently in your party. Pick one as lead or reset to **First called**.
  The server accepts only your own summoned Trust as leader.
- **Pull:** Low, Farm, High, or NM. **Defend:** you or a player in your party in the same zone.
- **Engage:** **Trust leads** turns on the custom Trust-led mode. **Normal** restores standard
  engagement; it does not dismiss or forcibly disengage a Trust. **Ask** prints the current setting in chat.

Every button sends one existing VanaDreams chat command. The addon shows what it sent; the
server message is authoritative. No combat loop, background commands, or server changes.
This first version controls the current lineup; it does not save or summon lineups or replace VanaGear.

The plum-and-gold theme is the shared `vdstyle.lua` used by Gramps Shop. Offline test:
`python addons/vanatrust/tests/controls.py /path/to/vanadreams-server` (Python with Lupa).
