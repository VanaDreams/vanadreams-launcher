r"""Build FFXiMain.dll with longer chat, on top of the hair pack's copy. Installs and publishes nothing.

    python build.py <hair-pack FFXiMain.dll> <output folder> --xi-tools <xi-tools src folder> [--cl <x86 cl.exe>]
                    [--also ../auction-pack/ffximain_auction.patch]

Writes FFXiMain.dll (packed, for the game) and FFXiMain.unpacked.dll (for reading and tests). Every byte it
replaces is checked first, so a game update stops the build instead of producing a broken file.

--also adds another feature's edits to the same file. Players have one FFXiMain.dll, so features that change it must
be built together: the last pack sent replaces the whole file.
"""

import argparse
import glob
import hashlib
import os
from pathlib import Path
import struct
import subprocess
import sys
import tempfile

BASE_SHA256 = "be6fa99a933fe5a89a9e4f1bcb9fd2fc8c0416771c6e345fb57b6f82d4ce6ad2"  # in vanadreams-hair-01.zip

IMAGE = 0x10000000
POL1 = 0x109FF000
CODE = POL1 + 0x1E4000  # past our compressed .text, before the unpacking stub
MARKER = 0x10BE4A40  # also in long_chat.c
GAME = {"_game_parse": 0x10080DC0, "_game_queue": 0x100FC3C0}

# address, original bytes, call or jump, our function
REDIRECTS = [
    (0x101B7E90, "8b44240485c0750f8b4424086a0150", "jmp", "_chat_enter"),
    (0x100E34DD, None, "call", "_chat_queue"),
    (0x100E35B0, None, "call", "_chat_queue"),
    (0x100E34F4, "8a44246c8bfe", "call", "_chat_mark"),
    (0x100E35C2, "8a4c2418884204", "call", "_tell_mark"),
    (0x101B59D8, "8b442420898e10f10000", "call", "_typing_limit"),
]


def require(condition, message):
    if not condition:
        sys.exit("STOPPED: " + message)


def rel32(at, target):
    return struct.pack("<i", target - (at + 5))


def compile_object(cl, out):
    source = Path(__file__).with_name("long_chat.c")
    obj = out / "long_chat.obj"
    command = [cl, "/nologo", "/c", "/O1", "/Oi-", "/GS-", "/Zl", "/W4", "/WX", f"/Fo{obj}", str(source)]
    result = subprocess.run(command, capture_output=True, text=True)
    require(result.returncode == 0, result.stdout + result.stderr)
    return obj.read_bytes()


def link(data):
    """Place the object's code at CODE. Returns the bytes and the address of each function."""
    _, count, _, symbols_at, symbol_count, optional, _ = struct.unpack_from("<HHIIIHH", data, 0)
    strings = symbols_at + 18 * symbol_count
    code, placed, relocations = bytearray(), {}, []

    for index in range(count):
        at = 20 + optional + 40 * index
        name = data[at : at + 8].rstrip(b"\0")
        size, raw, reloc_at = struct.unpack_from("<III", data, at + 16)
        reloc_count = struct.unpack_from("<H", data, at + 32)[0]
        if not size or name.startswith((b".drectve", b".debug", b".chks64", b".voltbl")):
            continue
        require(name.startswith(b".text"), f"the compiler made a data section ({name.decode()}), which cannot be placed")
        code += b"\xcc" * (-len(code) % 16)
        placed[index + 1] = len(code)
        relocations += [(len(code), *struct.unpack_from("<IIH", data, reloc_at + 10 * i)) for i in range(reloc_count)]
        code += data[raw : raw + size]

    names, addresses, index = {}, {}, 0
    while index < symbol_count:
        raw_name, value, section, _, _, extra = struct.unpack_from("<8sIhHBB", data, symbols_at + 18 * index)
        if raw_name[:4] == b"\0\0\0\0":
            at = strings + struct.unpack_from("<I", raw_name, 4)[0]
            name = data[at : data.index(b"\0", at)].decode()
        else:
            name = raw_name.rstrip(b"\0").decode()
        if section in placed:
            addresses[name] = CODE + placed[section] + value
            names[index] = addresses[name]
        elif section == 0:
            names[index] = GAME.get(name)
            require(names[index], f"unknown function {name}")
        index += 1 + extra

    absolute = 0
    for base, offset, symbol, kind in relocations:
        at = base + offset
        addend = struct.unpack_from("<i", code, at)[0]
        if kind == 0x14:  # relative call
            struct.pack_into("<i", code, at, names[symbol] + addend - (CODE + at + 4))
        else:
            require(kind == 6, f"unexpected relocation {kind}")
            absolute += 1
            struct.pack_into("<I", code, at, (names[symbol] + addend) & 0xFFFFFFFF)
    require(absolute == 1, f"{absolute} fixed addresses in the code; only slide() may hold one")
    return bytes(code), addresses


def relocated(pe):
    """Every address the loader rewrites when the game does not load at its usual place."""
    import pefile

    section = next(s for s in pe.sections if s.Name.startswith(b".reloc"))
    data, at, found = section.get_data(), 0, set()
    while at + 8 <= len(data):
        page, size = struct.unpack_from("<II", data, at)
        if not size:
            break
        for entry in struct.unpack_from(f"<{(size - 8) // 2}H", data, at + 8):
            if entry:
                found.update(range(IMAGE + page + (entry & 0xFFF), IMAGE + page + (entry & 0xFFF) + 4))
        at += size
    return found


def main(work):
    parser = argparse.ArgumentParser()
    parser.add_argument("base", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--xi-tools", required=True)
    parser.add_argument("--cl")
    parser.add_argument("--also", type=Path, action="append", default=[], help="an xi-tools address patch to add")
    args = parser.parse_args()

    sys.dont_write_bytecode = True
    sys.path.insert(0, args.xi_tools)
    import pefile
    from xi.dll.pol1_io import pack_dll, unpack_dll
    from xi.dll.sig import parse_addr_patch

    base = args.base.read_bytes()
    require(hashlib.sha256(base).hexdigest() == BASE_SHA256, "this is not the hair pack's FFXiMain.dll")
    args.output.mkdir(parents=True, exist_ok=True)
    unpacked, packed = args.output / "FFXiMain.unpacked.dll", args.output / "FFXiMain.dll"
    require(packed.resolve() != args.base.resolve(), "the output would replace the input")

    found = glob.glob(r"C:\Program Files\Microsoft Visual Studio\*\*\VC\Tools\MSVC\*\bin\Hostx64\x86\cl.exe")
    cl = args.cl or (sorted(found)[-1] if found else None)
    require(cl, "no x86 C compiler; pass --cl")
    os.environ["PATH"] = str(Path(cl).parent) + os.pathsep + str(Path(cl).parent.parent / "x64") + os.pathsep + os.environ["PATH"]
    code, functions = link(compile_object(cl, work))
    require(CODE + len(code) <= MARKER, "the new code does not fit")

    unpack_dll(args.base, work / "unpacked.dll")
    image = bytearray((work / "unpacked.dll").read_bytes())
    pe = pefile.PE(data=bytes(image), fast_load=True)
    fixed = relocated(pe)

    def offset(address):
        return pe.get_offset_from_rva(address - IMAGE)

    ours = set()
    for at, original, kind, name in REDIRECTS:
        if original is None:
            original = (b"\xe8" + rel32(at, GAME["_game_queue"])).hex()
        old = bytes.fromhex(original)
        here = offset(at)
        require(image[here : here + len(old)] == old, f"{at:08x} does not hold the expected bytes")
        new = (b"\xe8" if kind == "call" else b"\xe9") + rel32(at, functions[name])
        new += b"\x90" * (len(old) - len(new))
        require(not fixed & set(range(at, at + len(new))), f"{at:08x} is rewritten by the loader")
        image[here : here + len(new)] = new
        ours.update(range(at, at + len(new)))
    for patch in args.also:
        for at, old, new, note in parse_addr_patch(patch.read_text(encoding="utf-8")):
            here = offset(at)
            require(len(old) == len(new) and image[here : here + len(old)] == old, f"{at:08x} does not hold the expected bytes")
            require(not ours & set(range(at, at + len(new))), f"{at:08x} is changed twice")
            image[here : here + len(new)] = new
            ours.update(range(at, at + len(new)))
    (work / "unpacked.dll").write_bytes(image)

    info = pack_dll(args.base, work / "packed.dll", unpacked=work / "unpacked.dll")
    require(info["compressed_len"] <= CODE - POL1, "the compressed game code reaches the new code")

    for source, path in ((work / "packed.dll", packed), (work / "unpacked.dll", unpacked)):
        data = bytearray(source.read_bytes())
        where = pefile.PE(data=bytes(data), fast_load=True).get_offset_from_rva(CODE - IMAGE)
        data[where : where + len(code)] = code
        marker = where + MARKER - CODE
        data[marker] = 0
        path.write_bytes(data)

    check = work / "check.dll"
    unpack_dll(packed, check)
    first, second = (pefile.PE(data=p.read_bytes(), fast_load=True) for p in (check, unpacked))
    for section in (".text", ".rdata", ".data"):
        a, b = (next(s.get_data() for s in p.sections if s.Name.rstrip(b"\0") == section.encode()) for p in (first, second))
        require(a == b, f"{section} changed while packing")

    print(f"{len(code)} bytes of code at {CODE:08x}; room for {MARKER - CODE}")
    print("functions", {k: hex(v) for k, v in functions.items() if k in {r[3] for r in REDIRECTS}})
    print("compressed", info["compressed_len"], "of", CODE - POL1)
    print("FFXiMain.dll", packed.stat().st_size, hashlib.sha256(packed.read_bytes()).hexdigest())


if __name__ == "__main__":
    # xi-tools keeps its files open until it exits, so some may outlive the folder
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as folder:
        main(Path(folder))
