# Auction house pack (vanadreams-auction-01, vanadreams-auction-looks-01)

The game's own auction house menus, changed for buy orders:

- **Wanted** is a tenth row in the category window, and opens the items players have orders in for
- **Bid** can always be chosen, even when nobody is selling
- the Bid question is two short lines, so a long item name still fits above Yes and No
- a buy order in Sales Status is light blue and has its own help text

## What is in them

| Pack | Goes to | Files |
|---|---|---|
| `vanadreams-auction-01.zip` | the game folder | `FFXiMain.dll`, `ROM/119/51.DAT`, `ROM/118/111.DAT`, `ROM/97/38.DAT` |
| `vanadreams-auction-looks-01.zip` | the `vanadreams-looks` overlay | `ROM/119/51.DAT` |

XI-Vision needs no pack. The launcher builds its menu file again from the game's file before Play
(`AppState.MatchOverlaysToMenus`). A pack the player added with a menu file of its own is left alone, and the launcher
tells them once that it hides Wanted.

`ROM/0/1.DAT` is not changed: only the Japanese menus load it.

## Building

    <xi-tools>/.venv/Scripts/python build.py <xi-tools> <game folder> <ROM/119/51.DAT from looks-14.zip> <out folder>

The game folder is only read. The build stops if any file is not the one players have today (`EXPECT` in `build.py`).
When that happens, a newer pack or game update changed it: check the change, build on the new file, then update the hash.

- `ffximain_auction.patch`: the edits to the unpacked program, in xi-tools' patch format
- `auction.py`: the edits to the menu and text files

## Together with longer chat

Longer chat (`client/chat-pack`) changes `FFXiMain.dll` too, and the last pack sent replaces the whole file. So build
the program once, with both, and use it in place of the `FFXiMain.dll` in `vanadreams-auction-01.zip`:

    python ../chat-pack/build.py <hair pack FFXiMain.dll> <out folder> --xi-tools <xi-tools>/src --also ffximain_auction.patch

## Shipping

Both packs replace files that are also in `base`, `vanadreams-hair-01`, `vanadreams-client-patch-01` and `looks-14`, so
they must come after those in the manifest. `ship_chunks.py` adds new packs at the end.

**Merging the zips into `client/chunks/` on `main` sends them to every player. The server must be live with buy orders
first**: on an older server, a Bid with nothing for sale is refused, and Wanted is empty.
