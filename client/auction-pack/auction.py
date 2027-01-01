"""The changes to the auction house's menu file and its words. Everything here takes bytes and returns bytes."""
import struct

PAGE = b"menu    windowps"
FONT = b"font    font    "
# Groups (button pictures) in the menu file, by number
WEAPONS, MATERIALS = 132, 397
# Letter tiles on the shared font sheet: width, height, left, top, drop from the top of a capital, step to the next
LETTERS = {"W": (9, 11, 63, 52, 0, 9), "a": (8, 9, 49, 67, 2, 7), "n": (9, 9, 56, 80, 2, 8),
           "t": (6, 10, 0, 92, 1, 5), "e": (9, 9, 89, 67, 2, 8), "d": (9, 11, 78, 65, 0, 8)}

BID_TEXT, ORDER_TEXT = 0x1E, 0x7C
BID_WAS = b"Make a bid of \xfa@\x8c\x03\x80\x80 gil\nfor the \xfa@\x8e\x01\x81\x01\x82\x03\x81\x80?"
BID_NOW = (b"Bid \xfa@\x8c\x03\x80\x80 gil\non the \xfa@\x8e\x01\x81\x01\x82\x03\x81\x80?\n"
           b"If nobody sells, your gil is held\nuntil they do, or you cancel.")
ORDER_NOW = b"Buy order: your gil is held until someone sells you this. Press the confirm button to cancel."


def need(ok, what):
    if not ok:
        raise SystemExit("auction pack: " + what)


def chunks(data):
    at = 0
    while at + 16 <= len(data):
        word = struct.unpack_from("<I", data, at + 4)[0]
        size = ((word >> 7) & 0x7FFFF) * 16
        if not size:
            return
        yield at, data[at:at + 4], word & 0x7F, size
        at += size


def resized(chunk):
    """The same chunk with its length rounded up to 16 and written in its header."""
    chunk = bytearray(chunk) + bytes(-len(chunk) % 16)
    word = struct.unpack_from("<I", chunk, 4)[0]
    struct.pack_into("<I", chunk, 4, word & ~(0x7FFFF << 7) | (len(chunk) // 16) << 7)
    return bytes(chunk)


def groups(page):
    """Where each group of the picture page starts and ends, and where the count is."""
    at = 32
    count_at = at + 1 + 16 * page[at]
    at, found = count_at + 2, []
    for _ in range(struct.unpack_from("<H", page, count_at)[0]):
        end = at + 1 + 61 * page[at]
        found.append((at, end))
        at = end
    return count_at, found


def wanted_picture(page, weapons):
    """The word Wanted on the same button as Weapons, in the same shadow and letter colours."""
    start, _ = weapons
    parts = [page[start + 1 + 61 * i:start + 1 + 61 * (i + 1)] for i in range(page[start])]
    button, letters = parts[:2], parts[2:]
    need(all(p[45:61] == b"menu    buttonto" for p in button), "the Weapons button is not built as expected")
    shadow, face = letters[0][24:45], letters[-1][24:45]
    out = list(button)
    for left, top, style in ((7, 3, shadow), (5, 1, face)):
        for letter in "Wanted":
            w, h, u, v, drop, step = LETTERS[letter]
            y = top + drop
            out.append(struct.pack("<8h4H", left, y, left + w, y, left, y + h, left + w, y + h, w, h, u, v) + style + FONT)
            left += step
    return bytes([len(out)]) + b"".join(out)


def add_wanted_picture(page):
    count_at, found = groups(page)
    need(FONT in page[33:count_at], "the picture page does not use the shared font")
    new, end = len(found), found[-1][1]
    need(not any(page[end:]), "unexpected data after the last picture")
    page = bytearray(page[:end]) + wanted_picture(page, found[WEAPONS])
    struct.pack_into("<H", page, count_at, new + 1)
    return resized(page), new


def add_wanted_row(menu, picture):
    """A tenth row under Others; the window grows by one row, and up/down go round through it."""
    need(struct.unpack_from("<H", menu, 33)[0] == 10, "the category window does not have 9 rows")
    frame = 48
    rows = frame + struct.unpack_from("<H", menu, frame)[0]
    menu, row = bytearray(menu), lambda n: rows + 64 * (n - 1)
    for n in range(1, 11):
        need(struct.unpack_from("<H", menu, row(n) + 18)[0] == n, "row %d of the category window is not where it should be" % n)
    new = bytearray(menu[row(9):row(10)])
    struct.pack_into("<H", new, 4, struct.unpack_from("<H", new, 4)[0] + 16)
    struct.pack_into("<H", new, 18, 10)
    new[21:27] = bytes([9, 1, 9, 1, 10, 10])
    struct.pack_into("<H", new, 34, picture)
    need(new[36:55] == b"menu    windowps526", "the Others row is not built as expected")
    new[52:55] = b"%03d" % picture
    menu[row(1) + 21] = menu[row(1) + 23] = 10
    menu[row(9) + 22] = menu[row(9) + 24] = 10
    struct.pack_into("<H", menu, row(10) + 18, 11)
    struct.pack_into("<H", menu, 33, 11)
    struct.pack_into("<H", menu, frame + 12, struct.unpack_from("<H", menu, frame + 12)[0] + 16)
    menu[row(10):row(10)] = new
    return resized(menu)


def menu_file(data):
    """A whole menu file with the Wanted row. Every other chunk stays byte for byte the same."""
    parts = [(tag, kind, data[at:at + size]) for at, tag, kind, size in chunks(data)]
    need(b"".join(p[2] for p in parts) == data, "this is not a menu file")
    pages = [i for i, p in enumerate(parts) if p[1] == 0x31 and p[2][16:32] == PAGE]
    menus = [i for i, p in enumerate(parts) if p[0] == b"auc2" and p[1] == 0x30]
    need(len(pages) == 1 and len(menus) == 1, "expected one picture page and one category window")
    out = [p[2] for p in parts]
    out[pages[0]], picture = add_wanted_picture(out[pages[0]])
    out[menus[0]] = add_wanted_row(out[menus[0]], picture)
    return b"".join(out)


def read_words(data):
    need(data[:8] == b"XISTRING" and struct.unpack_from("<I", data, 0x20)[0] == len(data), "this is not a words file")
    count = struct.unpack_from("<I", data, 0x24)[0]
    base, lines = 0x38 + 12 * count, []
    for i in range(count):
        at, size, *rest = struct.unpack_from("<IHHI", data, 0x38 + 12 * i)
        lines.append((data[base + at:base + at + size], rest))
    return lines


def write_words(data, lines):
    table, text = b"", b""
    for line, rest in lines:
        table += struct.pack("<IHHI", len(text), len(line), *rest)
        text += line
    head = bytearray(data[:0x38])
    struct.pack_into("<4I", head, 0x20, 0x38 + len(table) + len(text), len(lines), len(table), len(text))
    return bytes(head) + table + text


def words_file(data):
    """ROM/97/38 with the new bid question and the help line for a buy order."""
    lines = read_words(data)
    need(write_words(data, lines) == data, "the words file does not rebuild to the same bytes")
    need(len(lines) == ORDER_TEXT, "the words file has %d lines, not %d" % (len(lines), ORDER_TEXT))
    need(lines[BID_TEXT][0] == BID_WAS + b"\0", "the bid question is not the one expected")
    lines[BID_TEXT] = (BID_NOW + b"\0", lines[BID_TEXT][1])
    lines.append((ORDER_NOW + b"\0", [0, 0]))
    return write_words(data, lines)
