# Longer chat

Players can type 450 characters in the chat box instead of 120. Everyone else sees one message. No addon is needed.

The change is in `FFXiMain.dll`. It needs the server half (`src/map/long_chat.h` in the server repository), and **the
server must be live first**. An older server shows each part of a long message as its own message.

## What it does

- The chat box accepts 450 characters. Comments and other typing boxes keep their own limits.
- On Enter, a message over 120 is sent as up to six ordinary chat messages, cut at spaces. The server joins them.
- Messages of 120 or less are sent exactly as before.
- Lines starting with `!` or `#`, and game commands that are not chat, are never split. They are cut at 120.
- On the sender's own screen, a long message shows as its separate parts.

## Build

```powershell
python build.py "<hair pack>\FFXiMain.dll" "<output folder>" --xi-tools "<xi-tools>\src"
```

It needs Python with `pefile`, the x86 Visual Studio C compiler, and xi-tools. It starts from the copy in
`client/chunks/30260904_1/vanadreams-hair-01.zip`, so the added hair and face slots stay. It stops if that file, or any
byte it is about to replace, is not what it expects.

The output folder gets `FFXiMain.dll` for the game and `FFXiMain.unpacked.dll` for reading.

## Check

`test_long_chat.cpp` runs the built file's own chat code outside the game and joins the result with the server's code.
Its first lines say how to build it. Run it on every new build.

## Ship

1. Zip `FINAL FANTASY XI/FFXiMain.dll`, laid out like the hair pack's zip.
2. Add it to the client list after the hair pack with `tools/clientpack/add_chunk.py`, so it is installed last.
3. Upload the zip, then the list.

To undo it, remove the zip from the list and ship the hair pack's file again under a new name.

## How the parts are marked

Byte 5 of the public chat packet (0x0B5) and of the tell packet (0x0B6) is always 0 in the original game.

| Bits | Meaning |
|---|---|
| 7 | This is a part of a longer message |
| 6 | The cut was inside a word, so no space is added back |
| 3-5 | Number of parts, less one |
| 0-2 | Which part this is, from 0 |
