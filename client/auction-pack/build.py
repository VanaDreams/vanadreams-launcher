"""Build the auction house pack (buy orders) from the files players already have.

    <xi-tools>/.venv/Scripts/python build.py <xi-tools> <game folder> <looks 51.DAT> <out folder>

<game folder> is FINAL FANTASY XI as the launcher installs it; it is only read. <looks 51.DAT> is ROM/119/51.DAT from
the newest looks-NN.zip. Writes two zips, each with the .zip.json that client/chunks wants beside it. See README.md.
"""
import hashlib
import json
import os
import subprocess
import sys
import zipfile
from pathlib import Path

import auction

PACK = "01"
HERE = Path(__file__).resolve().parent
LOOKS = "{ashita}/polplugins/DATs/vanadreams-looks"
# What players have today. A different file means someone shipped a newer one: build on that, then change this.
EXPECT = {
    "FFXiMain.dll": "be6fa99a933fe5a8",
    "ROM/119/51.DAT": "00ed1220afc6",
    "ROM/118/111.DAT": "ba35b544623d",
    "ROM/97/38.DAT": "b0a2965329a0",
}


def read(path, expect=None):
    data = Path(path).read_bytes()
    got = hashlib.sha256(data).hexdigest()
    auction.need(expect is None or got.startswith(expect), "%s is %s, not the %s this was made for" % (path, got[:16], expect))
    return data


def same_but(old, new, tags):
    """Every chunk but the named ones is byte for byte the same."""
    a = [(t, old[at:at + n]) for at, t, _, n in auction.chunks(old)]
    b = [(t, new[at:at + n]) for at, t, _, n in auction.chunks(new)]
    auction.need([t for t, _ in a] == [t for t, _ in b], "the chunks moved")
    changed = {x[0] for x, y in zip(a, b) if x[1] != y[1]}
    auction.need(changed == tags, "changed chunks are %s" % changed)


def program(xi, game, work):
    """Unpack the game program, patch it and pack it again with xi-tools, which checks its own result."""
    packed, plain, patched, out = game / "FFXiMain.dll", work / "plain.dll", work / "patched.dll", work / "FFXiMain.dll"
    env = dict(os.environ, PYTHONPATH=str(xi / "src"), PYTHONDONTWRITEBYTECODE="1", FFXI_DIR=str(game))

    def run(*args):
        r = subprocess.run([sys.executable, "-m", "xi", "dll", "ffximain", *map(str, args)], cwd=xi, env=env,
                           stdin=subprocess.DEVNULL, capture_output=True, text=True)
        auction.need(r.returncode == 0, r.stdout[-1500:] + r.stderr[-1500:])

    run("unpack", "--dll", packed, "--output", plain)
    run("patch", "--unpacked", plain, "--patch", HERE / "ffximain_auction.patch", "--output", patched)
    run("pack", "--template", packed, "--unpacked", patched, "--output", out)
    a, b = plain.read_bytes(), patched.read_bytes()
    auction.need(len(a) == len(b), "the program changed size")
    return out.read_bytes(), sum(x != y for x, y in zip(a, b))


def write(out, name, files, dest=None):
    path = out / name
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for rel, data in sorted(files.items()):
            z.writestr(zipfile.ZipInfo(rel, (2027, 1, 1, 0, 0, 0)), data, zipfile.ZIP_DEFLATED)
    note = {"dest": dest} if dest else {}
    note["sha256"] = hashlib.sha256(path.read_bytes()).hexdigest()
    (out / (name + ".json")).write_text(json.dumps(note, indent=2) + "\n", encoding="utf-8")
    print(name, path.stat().st_size, "bytes:", ", ".join(sorted(files)))


def main():
    auction.need(len(sys.argv) == 5, __doc__)
    xi, game, looks, out = map(Path, sys.argv[1:])
    out.mkdir(parents=True, exist_ok=True)
    work = out / "work"
    work.mkdir(exist_ok=True)
    was = {rel: read(game / rel, sha) for rel, sha in EXPECT.items()}
    now = {"ROM/97/38.DAT": auction.words_file(was["ROM/97/38.DAT"])}
    for rel in ("ROM/119/51.DAT", "ROM/118/111.DAT"):
        now[rel] = auction.menu_file(was[rel])
        same_but(was[rel], now[rel], {b"auc2", b"wind"})
    now["FFXiMain.dll"], changed = program(xi, game, work)
    print("game program:", changed, "bytes changed")
    look = read(looks)
    look_now = auction.menu_file(look)
    same_but(look, look_now, {b"auc2", b"wind"})
    write(out, "vanadreams-auction-%s.zip" % PACK, now)
    write(out, "vanadreams-auction-looks-%s.zip" % PACK, {"ROM/119/51.DAT": look_now}, LOOKS)


if __name__ == "__main__":
    main()
