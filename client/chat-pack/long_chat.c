// Longer chat for the Vanadreams client: 450 characters typed, sent as ordinary lines of 120 or less.
//
// build.py compiles this, places it in the unused end of FFXiMain.dll's POL1 section and redirects the
// five places listed there. The server joins the pieces again: src/map/long_chat.h in the server repository
// holds the same marker format and the same character sizes.
//
// The game can load at any address and nothing relocates this code, so a game address is always used with
// slide(), and game functions are only reached by relative calls. No globals, no string literals, no switch.

typedef unsigned char u8;

enum
{
    MAX_MESSAGE = 450, // the typing box's own buffers end here
    MAX_PIECE   = 120, // what every later step in the client has room for
    MIN_PIECE   = 75,  // keeps 450 within MAX_PIECES
    MAX_PIECES  = 6,
    MAX_PREFIX  = 40, // "/linkshell2 " or "/tell Fifteenletters1 "
};

#define OLD_TYPING_LIMIT 0x78

// Game addresses, as FFXiMain.dll is linked
#define GAME_CHAT_MODE   0x10662da4 // pointer to the chat mode; its command, such as "/party ", is at +8
#define GAME_CHAT_NAMES  0x1037ab98 // pointers to chat command names: /say /s /shout /sh /tell /t /party ...
#define GAME_SEND_TIMES  0x104dfd98 // pointer to the send queue; last send time by packet id is at +0x41b4
#define MARKER_ADDRESS   0x10be4a40 // one spare byte after this code

// Placed by build.py
extern void __cdecl game_parse(const char* text, int source);
extern void* __cdecl game_queue(int packet, int key, int flag);

static __declspec(naked) int slide(void)
{
    __asm
    {
        call here
    here:
        pop eax
        sub eax, offset here
        ret
    }
}

static __declspec(naked) u8* marker(void)
{
    __asm
    {
        call slide
        add eax, MARKER_ADDRESS
        ret
    }
}

static int length(const char* text)
{
    int n = 0;
    while (text[n])
    {
        ++n;
    }
    return n;
}

// volatile keeps the compiler from calling memcpy, which is not here
static void copy(volatile char* to, const char* from, int size)
{
    int i;
    for (i = 0; i < size; ++i)
    {
        to[i] = from[i];
    }
}

// Bytes in the character at p. Auto-translate phrases are FD, four bytes, FD.
static int character_size(const char* p)
{
    const u8 lead = (u8)p[0];
    int      size = 1;
    int      i;

    if (lead == 0xFD)
    {
        size = 6;
    }
    else if (lead == 0x7F)
    {
        const u8 next = (u8)p[1];
        size          = next == 0x38 ? 4 : (next >= 0x34 && next <= 0x36 ? 3 : 2);
    }
    else if (lead == 0x1E || lead == 0x1F || (lead >= 0x81 && lead <= 0x9F) || (lead >= 0xE0 && lead <= 0xFC))
    {
        size = 2;
    }

    for (i = 1; i < size; ++i)
    {
        if (!p[i])
        {
            return i;
        }
    }

    return lead == 0xFD && (u8)p[5] != 0xFD ? 1 : size;
}

// Where to end a line: at the last space that leaves it long enough, else after the last whole character
static int line_end(const char* text, int limit, int* at_space)
{
    int pos   = 0;
    int space = 0;

    while (text[pos])
    {
        const int size = character_size(text + pos);
        if (text[pos] == ' ')
        {
            space = pos;
        }
        if (pos + size > limit)
        {
            break;
        }
        pos += size;
    }

    *at_space = space >= MIN_PIECE;
    return *at_space ? space : pos;
}

static int same_word(const char* name, const char* word, int size)
{
    int i;
    for (i = 0; i < size; ++i)
    {
        const char c = word[i] >= 'A' && word[i] <= 'Z' ? (char)(word[i] + 32) : word[i];
        if (name[i] != c)
        {
            return 0;
        }
    }
    return !name[size];
}

// 0 for anything that is not chat; 2 for a tell, which has a name to skip
static int chat_command(const char* word, int size)
{
    const char* const* names = (const char* const*)(GAME_CHAT_NAMES + slide());
    int                i;

    for (i = 0; i < 24; ++i)
    {
        // 20 and 21 are /message and /me
        if (i != 20 && i != 21 && same_word(names[i], word, size))
        {
            return i == 4 || i == 5 ? 2 : 1;
        }
    }
    return 0;
}

// Splits off "/party " or "/tell Name ", or takes the command of the current chat mode.
// Returns where the message starts, or -1 if this is not chat or must stay whole.
static int read_prefix(const char* text, char* prefix, int* prefix_size)
{
    int first = 0;
    int pos;

    while (text[first] == ' ')
    {
        ++first;
    }

    if (text[first] == '/')
    {
        int kind;
        pos = first;
        while (text[pos] && text[pos] != ' ')
        {
            ++pos;
        }

        kind = chat_command(text + first, pos - first);
        if (!kind)
        {
            return -1;
        }

        if (kind == 2)
        {
            while (text[pos] == ' ')
            {
                ++pos;
            }
            while (text[pos] && text[pos] != ' ')
            {
                ++pos;
            }
        }

        if (text[pos] != ' ' || pos + 1 - first > MAX_PREFIX)
        {
            return -1;
        }
        ++pos;

        *prefix_size = pos - first;
        copy(prefix, text + first, *prefix_size);
    }
    else
    {
        const char* mode = *(const char**)(GAME_CHAT_MODE + slide());
        if (!mode || mode[8] != '/')
        {
            return -1;
        }

        *prefix_size = length(mode + 8);
        if (*prefix_size > MAX_PREFIX)
        {
            return -1;
        }
        copy(prefix, mode + 8, *prefix_size);
        pos = 0;
    }

    // "!" and "#" start server commands, which are read from one packet
    first = pos;
    while (text[first] == ' ')
    {
        ++first;
    }
    return text[first] == '!' || text[first] == '#' ? -1 : pos;
}

// Takes the place of the typing box's Enter function (101b7e90)
void __cdecl chat_enter(int status, const char* typed, void* context)
{
    char text[MAX_MESSAGE + 2];
    char line[MAX_PREFIX + MAX_PIECE + 2];
    int  cuts[MAX_PIECES + 1];
    u8   flags[MAX_PIECES + 1];
    int  prefix_size = 0;
    int  size        = 0;
    int  pieces      = 0;
    int  at_space    = 0;
    int  start;
    int  pos;
    int  i;

    (void)context;
    if (status)
    {
        return;
    }

    if (length(typed) <= MAX_PIECE)
    {
        game_parse(typed, 1);
        return;
    }

    // The box may change while the game reads a line, so work on a copy
    while (typed[size])
    {
        const int step = character_size(typed + size);
        if (size + step > MAX_MESSAGE)
        {
            break;
        }
        copy(text + size, typed + size, step);
        size += step;
    }
    while (size && text[size - 1] == ' ')
    {
        --size;
    }
    text[size] = 0;

    start = read_prefix(text, line, &prefix_size);
    if (start >= 0 && size - start > MAX_PIECE)
    {
        pos             = start;
        cuts[pieces]    = pos;
        flags[pieces++] = 0;
        while (size - pos > MAX_PIECE && pieces < MAX_PIECES)
        {
            pos += line_end(text + pos, MAX_PIECE, &at_space);
            cuts[pieces]    = at_space ? pos + 1 : pos;
            flags[pieces++] = at_space ? 0 : 0x40;
            pos             = cuts[pieces - 1];
        }

        for (i = 0; i < pieces; ++i)
        {
            int end = i + 1 < pieces ? cuts[i + 1] - (flags[i + 1] ? 0 : 1) : size;
            if (end - cuts[i] > MAX_PIECE)
            {
                end = cuts[i] + MAX_PIECE;
            }

            copy(line + prefix_size, text + cuts[i], end - cuts[i]);
            line[prefix_size + end - cuts[i]] = 0;

            *marker() = (u8)(0x80 | flags[i] | ((pieces - 1) << 3) | i);
            game_parse(line, 1);
        }
        *marker() = 0;
        return;
    }

    // Not chat, or short enough behind its command: the length the game has always allowed
    if (start < 0)
    {
        pos = 0;
        while (text[pos] && pos + character_size(text + pos) <= MAX_PIECE)
        {
            pos += character_size(text + pos);
        }
        text[pos] = 0;
    }
    game_parse(text, 1);
}

// Both senders ask the queue for a packet. Pieces skip the one second wait between packets of a kind.
__declspec(naked) void chat_queue(void)
{
    __asm
    {
        call marker
        cmp byte ptr [eax], 0
        je ready
        call slide
        mov eax, [eax + GAME_SEND_TIMES]
        test eax, eax
        je ready
        mov ecx, [esp + 4]
        mov dword ptr [eax + ecx * 4 + 0x41b4], 0
    ready:
        jmp game_queue
    }
}

// In the public chat sender (100e34f4): the packet is in edx, the text in esi
__declspec(naked) void chat_mark(void)
{
    __asm
    {
        call marker
        mov al, [eax]
        mov edi, esi
        test al, al
        jne done
        mov al, [esp + 0x70]
    done:
        ret
    }
}

// In the tell sender (100e35c2): the packet is in edx, its first byte in al
__declspec(naked) void tell_mark(void)
{
    __asm
    {
        mov [edx + 4], al
        call marker
        mov cl, [eax]
        test cl, cl
        jne done
        mov cl, [esp + 0x1c]
    done:
        ret
    }
}

// Where the typing box is opened (101b59d8). Only chat leaves the callback empty, so comments keep their limits.
__declspec(naked) void typing_limit(void)
{
    __asm
    {
        mov [esi + 0xf110], ecx
        mov eax, [esp + 0x24]
        cmp eax, OLD_TYPING_LIMIT
        jne done
        cmp dword ptr [esp + 0x30], 0
        jne done
        mov eax, MAX_MESSAGE
    done:
        ret
    }
}
