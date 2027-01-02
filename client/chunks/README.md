# Game-file packs

Packs here ship to every player as part of the client download. Merging one into `main` runs the
**Ship client packs** workflow, which uploads it to the `vanadreams-client` R2 bucket, reads it back, and adds it to
`fairywitch.ca/download/client/<client_ver>/manifest.json` (the old manifest is kept as `manifest.backup-<time>.json`).
The launcher picks it up on the player's next Play or Install/Patch.

- `<client_ver>/<name>.zip` unpacks over the game folder.
- `<client_ver>/<name>.zip.json` (optional) can name `"dest"`, a folder under the install such as
  `{ashita}/polplugins/DATs/<name>`, and `"sha256"` to pin the zip.

Changing a zip replaces its entry; an unchanged zip is skipped. The run needs the `CLOUDFLARE_API_TOKEN` secret.
After a game update moves the client to a new version, move the packs to the new version's folder (rebuild any that
patch the game exe or dll).

Current packs: `30260904_1/vanadreams-hair-01.zip`, pink and platinum hair for the Stylist Moogle (see
`client/hair-pack/README.md`). Keep `xi.stylist.HAIR_COLOURS_OPEN` off on the server until players have it.

`30260904_1/vanadreams-text-ambuscade-01.zip`: the Ambuscade Tome's fight menu and Gorpa-Masorpa's shop in Mhaura
(one event file, and the English and Japanese text). Built by `tools/vanadreams/ambuscade_menu/build.py` in the
server repo, and kept in step with that repo's `modules/vanadreams/lib/ambuscade_menu.lua` and `gorpa_shop.lua`:
build it again when a fight, a reward, a short name or a price there changes. With an older server, retail's windows
play.

`30260904_1/vanadreams-text-magian-01.zip`: the Magian Moogles' and the Delivery Crate's trial windows in Ru'Lude Gardens
(one event file, and the English and Japanese text). Built by `tools/vanadreams/magian_menu/build_magian.py` in the
server repo, and kept in step with that repo's `scripts/globals/magian_data.lua` and `magian_menu.lua`: build it again
when a trial changes there. With an older server, retail's windows play.

`30260904_1/vanadreams-auction-01.zip`: buy orders in the auction house's own menus, and chat messages of up to 450
characters. Both change `FFXiMain.dll`, so it is built once with both, on top of the hair pack's copy (see
`client/auction-pack/README.md` and `client/chat-pack/README.md`). `vanadreams-auction-looks-01.zip` is the same menu file
for the upgraded graphics. The server must have both features before these ship.
