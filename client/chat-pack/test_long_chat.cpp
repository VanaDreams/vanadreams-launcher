// Runs the built FFXiMain.dll's own chat code outside the game and joins what it sends with the server's joiner.
//
//   cl /std:c++20 /EHsc /I<server repo>\src\map test_long_chat.cpp     (x86)
//   test_long_chat.exe <FFXiMain.dll from build.py>
//
// The file is mapped like Windows maps it, twice: at its usual address and at another one. The game's unpacker,
// Enter function, command reader, chat handlers and senders are the real ones. Stood in for: the clock, the send
// queue's slots, the chat log, the auto-translate lookup, the game's
// message texts, and being in a party and a linkshell.

#define NOMINMAX
#include <windows.h>

#include <cstdio>
#include <fstream>
#include <iterator>
#include <random>
#include <string>
#include <vector>

#include "long_chat.h"

static uint8_t* base;
static DWORD    now = 100000;
static int      failures;
static char     doing[64];
static int      checks;

struct Packet
{
    uint8_t bytes[0x110]{};
    int     size = 0;
};
static std::vector<Packet*> sent;

static void check(bool ok, const std::string& what)
{
    ++checks;
    if (!ok)
    {
        ++failures;
        printf("  FAILED: %s\n", what.c_str());
    }
}

template <typename T>
static T& at(uint32_t address)
{
    return *reinterpret_cast<T*>(base + (address - 0x10000000));
}

static void redirect(uint32_t from, void* to)
{
    at<uint8_t>(from)      = 0xE9;
    at<int32_t>(from + 1) = static_cast<int32_t>(reinterpret_cast<uint8_t*>(to) - &at<uint8_t>(from) - 5);
}

static DWORD __cdecl fakeClock()
{
    return now;
}

static void* __cdecl fakeSlot(void*, int, int, int)
{
    sent.push_back(new Packet);
    return sent.back()->bytes;
}

static int __cdecl fakeSend(void* packet, int head, int text)
{
    reinterpret_cast<Packet*>(packet)->size = head + text;
    return 1;
}

static int __fastcall fakeLog(void*, void*, const char*, void*, int, int, int)
{
    return 1;
}

static int __fastcall fakePhrase(void*, void*, const char*, int)
{
    return 0;
}

static int __fastcall fakeMethod(void*, void*)
{
    return 0;
}

static int __cdecl fakeMembers()
{
    return 6;
}

static int __cdecl fakeLinkshell()
{
    return 1;
}

static const char* __cdecl fakeMessage(int, int)
{
    return "message";
}

static void __stdcall missingImport()
{
    printf("  FAILED: the game code called Windows through an import the test has not set up\n");
    ExitProcess(2);
}

static void* room(size_t size)
{
    return VirtualAlloc(nullptr, size, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
}

static bool load(const std::vector<char>& file, uint32_t address)
{
    const auto* dos = reinterpret_cast<const IMAGE_DOS_HEADER*>(file.data());
    const auto* nt  = reinterpret_cast<const IMAGE_NT_HEADERS32*>(file.data() + dos->e_lfanew);
    base            = static_cast<uint8_t*>(VirtualAlloc(reinterpret_cast<void*>(address), nt->OptionalHeader.SizeOfImage, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE));
    if (!base)
    {
        return false;
    }

    const auto* section = IMAGE_FIRST_SECTION(nt);
    for (int i = 0; i < nt->FileHeader.NumberOfSections; ++i, ++section)
    {
        memcpy(base + section->VirtualAddress, file.data() + section->PointerToRawData, section->SizeOfRawData);
    }

    const auto  delta = reinterpret_cast<uint32_t>(base) - nt->OptionalHeader.ImageBase;
    const auto& table = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_BASERELOC];
    for (uint32_t pos = 0; delta && pos < table.Size;)
    {
        const auto* block = reinterpret_cast<const IMAGE_BASE_RELOCATION*>(base + table.VirtualAddress + pos);
        const auto* entry = reinterpret_cast<const WORD*>(block + 1);
        for (size_t i = 0; i < (block->SizeOfBlock - sizeof(*block)) / 2; ++i)
        {
            if (entry[i] >> 12 == IMAGE_REL_BASED_HIGHLOW)
            {
                *reinterpret_cast<uint32_t*>(base + block->VirtualAddress + (entry[i] & 0xFFF)) += delta;
            }
        }
        pos += block->SizeOfBlock;
    }

    const auto& imports = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT];
    for (auto* dll = reinterpret_cast<const IMAGE_IMPORT_DESCRIPTOR*>(base + imports.VirtualAddress); dll->Name; ++dll)
    {
        const auto* name   = reinterpret_cast<const char*>(base + dll->Name);
        const auto  module = _stricmp(name, "KERNEL32.dll") == 0 ? GetModuleHandleA(name) : nullptr;
        auto*       slot   = reinterpret_cast<uint32_t*>(base + dll->FirstThunk);
        for (; *slot; ++slot)
        {
            const bool byName = module && !(*slot & 0x80000000);
            const auto found  = byName ? GetProcAddress(module, reinterpret_cast<const char*>(base + *slot + 2)) : nullptr;
            *slot             = found ? reinterpret_cast<uint32_t>(found) : reinterpret_cast<uint32_t>(&missingImport);
        }
    }

    // The game's own unpacker, stopped before it goes on to start the game
    at<uint8_t>(0x10BE4AE6)  = 0xC2;
    at<uint16_t>(0x10BE4AE7) = 0x0C;
    reinterpret_cast<int(__stdcall*)(void*, DWORD, void*)>(&at<uint8_t>(0x10BE4A50))(base, DLL_PROCESS_ATTACH, nullptr);
    return true;
}

static char* mode;

static void prepare()
{
    redirect(0x100DC060, reinterpret_cast<void*>(&fakeClock));
    redirect(0x10152EF0, reinterpret_cast<void*>(&fakeMessage));
    redirect(0x100E8F70, reinterpret_cast<void*>(&fakeMembers));
    redirect(0x100E9730, reinterpret_cast<void*>(&fakeLinkshell));
    redirect(0x100DDA60, reinterpret_cast<void*>(&fakeSlot));
    redirect(0x100DDD20, reinterpret_cast<void*>(&fakeSend));
    redirect(0x10127C00, reinterpret_cast<void*>(&fakeLog));
    redirect(0x101AD1B0, reinterpret_cast<void*>(&fakePhrase));

    mode                               = static_cast<char*>(room(0x1000));
    *reinterpret_cast<void**>(mode + 4) = room(0x10000);
    at<void*>(0x10662DA4)              = mode;
    at<int>(0x1047D3F0)                = 1;
    at<void*>(0x1057876C)              = room(0x1000);
    at<void*>(0x10578158)              = room(0x80000);
    at<void*>(0x1066268C)              = room(0x1000);
    at<void*>(0x104DFD98)              = room(0x80000);
    at<void*>(0x104DFD94)              = room(0x80000);
    at<void*>(0x104E0AF4)              = room(0x1000);
    at<void*>(0x10492E10)              = room(0x1000);
    for (int id = 0; id < 0x120; ++id)
    {
        reinterpret_cast<DWORD*>(at<char*>(0x104DFD94) + 0x43E34)[id] = 1000;
    }
}

static void press_enter(const std::string& typed, const char* chatMode = "/say ")
{
    sent.clear();
    strcpy_s(mode + 8, 0x80, chatMode);
    *reinterpret_cast<int*>(mode + 0x108) = 1;
    reinterpret_cast<void(__cdecl*)(int, const char*, void*)>(&at<uint8_t>(0x101B7E90))(0, typed.c_str(), nullptr);
}

struct Heard
{
    int         id   = 0;
    int         kind = 0;
    std::string name;
    std::string text;
    int         packets = 0;
};

// What the server makes of the packets
static std::vector<Heard> server()
{
    static longchat::Assembler assembler;
    std::vector<Heard>         heard;

    for (const auto* packet : sent)
    {
        const int   id     = *reinterpret_cast<const uint16_t*>(packet->bytes) & 0x1FF;
        const bool  tell   = id == 0xB6;
        const int   start  = tell ? 0x15 : 6;
        const auto* text   = reinterpret_cast<const char*>(packet->bytes + start);
        const auto  length = strnlen(text, sizeof(packet->bytes) - start);
        check(length <= 128, "a packet's text fits the server's 128: " + std::to_string(length));
        check(static_cast<int>(start + length) <= packet->size, "the packet is long enough for its text");

        const std::string name = tell ? std::string(reinterpret_cast<const char*>(packet->bytes + 6), strnlen(reinterpret_cast<const char*>(packet->bytes + 6), 15)) : "";
        const int         kind = tell ? 0 : packet->bytes[4];
        if (const auto piece = longchat::parsePiece(packet->bytes[5]))
        {
            const longchat::Target target{ .isTell = tell, .kind = static_cast<uint8_t>(kind), .recipient = name };
            for (const auto& message : assembler.add(target, *piece, std::string(text, length), longchat::Clock::now()))
            {
                heard.push_back({ id, message.target.kind, message.target.recipient, message.text, static_cast<int>(sent.size()) });
            }
        }
        else
        {
            check(packet->bytes[5] == 0, "an ordinary packet is not marked");
            heard.push_back({ id, kind, name, std::string(text, length), 1 });
        }
    }
    check(!assembler.take(), "no piece is left waiting");
    return heard;
}

static void expect(const std::string& what, const std::string& typed, const char* chatMode, int id, int kind, const std::string& name, const std::string& text, int packets = 0)
{
    now += 5000;
    strncpy_s(doing, what.c_str(), _TRUNCATE);
    press_enter(typed, chatMode);
    const auto heard = server();
    const bool one   = heard.size() == 1;
    check(one, what + ": heard " + std::to_string(heard.size()) + " messages");
    if (one)
    {
        check(heard[0].id == id && heard[0].kind == kind && heard[0].name == name, what + ": went to the wrong place, packet " + std::to_string(heard[0].id) + " kind " + std::to_string(heard[0].kind) + " name '" + heard[0].name + "'");
        check(heard[0].text == text, what + ": text differs\n    want " + text + "\n    got  " + heard[0].text);
        check(!packets || heard[0].packets == packets, what + ": took " + std::to_string(heard[0].packets) + " packets");
    }
}

static std::string words(std::mt19937& random, size_t size)
{
    std::string text;
    while (text.size() < size)
    {
        const auto length = 1 + random() % 14;
        for (size_t i = 0; i < length; ++i)
        {
            text += static_cast<char>('a' + random() % 26);
        }
        text += ' ';
    }
    text.resize(size);
    if (text.back() == ' ')
    {
        text.back() = '.';
    }
    return text;
}

static int openBox(int limit, void* callback)
{
    static void* methods[64];
    static char* box = nullptr;
    if (!box)
    {
        box = static_cast<char*>(room(0x20000));
        for (auto& method : methods)
        {
            method = reinterpret_cast<void*>(&fakeMethod);
        }
    }
    *reinterpret_cast<void**>(box) = methods;
    at<void*>(0x10662D98)          = box;
    using Open = int(__fastcall*)(void*, void*, int, int, int, int, int, int, void*, int);
    reinterpret_cast<Open>(&at<uint8_t>(0x101B5850))(box, nullptr, 3, 0, 5, limit, 0, 0, callback, 10);
    check(*reinterpret_cast<int*>(box + 0x7E30 + 0xA54) == *reinterpret_cast<int*>(box + 0xF118), "both typing limits agree");
    return *reinterpret_cast<int*>(box + 0xF118);
}

static void run()
{
    std::mt19937 random(20270101);

    // The typing box
    check(openBox(0x78, nullptr) == 450, "chat can type 450");
    check(openBox(0x78, &failures) == 0x78, "a comment of 120 stays 120");
    check(openBox(0x28, nullptr) == 0x28, "other limits stay");

    // Ordinary chat is as it was
    expect("short say", "hello there", "/say ", 0xB5, 0, "", "hello there", 1);
    expect("short command", "/p hello there", "/say ", 0xB5, 4, "", "hello there", 1);
    expect("short tell", "/t Ferrin hello there", "/say ", 0xB6, 0, "Ferrin", "hello there", 1);
    const auto line = words(random, 120);
    expect("120 say", line, "/say ", 0xB5, 0, "", line, 1);

    // Every kind of chat, typed with its command and from its chat mode
    struct Kind
    {
        const char* command;
        int         kind;
    };
    const Kind kinds[] = { { "/say ", 0 }, { "/s ", 0 }, { "/shout ", 1 }, { "/sh ", 1 }, { "/party ", 4 }, { "/p ", 4 }, { "/linkshell ", 5 }, { "/l ", 5 }, { "/linkshell2 ", 27 }, { "/l2 ", 27 }, { "/emote ", 8 }, { "/em ", 8 }, { "/yell ", 26 }, { "/unity ", 33 }, { "/u ", 33 } };
    for (const auto& kind : kinds)
    {
        for (const size_t size : { 121u, 240u, 450u - static_cast<unsigned>(strlen(kind.command)) })
        {
            const auto text = words(random, size);
            expect(std::string("typed ") + kind.command + std::to_string(size), kind.command + text, "/say ", 0xB5, kind.kind, "", text);
        }
        if (strlen(kind.command) > 5 || kind.kind == 0)
        {
            const auto text = words(random, 450);
            expect(std::string("mode ") + kind.command, text, kind.command, 0xB5, kind.kind, "", text);
        }
    }

    for (const char* command : { "/t ", "/tell " })
    {
        const auto text = words(random, 400);
        expect("typed tell", command + ("Abcdefghijklmno " + text), "/say ", 0xB6, 0, "Abcdefghijklmno", text);
    }
    const auto tell = words(random, 450);
    expect("tell mode", tell, "/tell Abcdefghijklmno ", 0xB6, 0, "Abcdefghijklmno", tell);

    // Any length, any words
    for (int i = 0; i < 2000; ++i)
    {
        const auto text = words(random, 1 + random() % 450);
        expect("random words", text, "/party ", 0xB5, 4, "", text);
    }

    // No spaces, Japanese, auto-translate
    const std::string solid(450, 'x');
    expect("no spaces", solid, "/say ", 0xB5, 0, "", solid, 4);
    std::string japanese;
    while (japanese.size() < 449)
    {
        japanese += "\x82\xA0";
    }
    japanese = "a" + japanese.substr(0, 448);
    expect("Japanese", japanese, "/say ", 0xB5, 0, "", japanese);
    std::string phrases;
    while (phrases.size() < 440)
    {
        phrases += "\xFD\x02\x02\x1E\x0B\xFD";
    }
    expect("auto-translate", phrases, "/say ", 0xB5, 0, "", phrases);

    // A later line that looks like a command is still chat
    const auto slash = words(random, 115) + " /shout !reset #all " + words(random, 200);
    expect("command inside", slash, "/say ", 0xB5, 0, "", slash);

    strcpy_s(doing, "commands and waits");

    // Server commands are never split
    for (const char* start : { "!report ", "#", "  !report " })
    {
        now += 5000;
        press_enter(start + words(random, 400));
        check(sent.size() == 1 && sent[0]->bytes[5] == 0, std::string("one unmarked packet for ") + start);
    }

    // Other game commands stay one line and send no chat
    now += 5000;
    press_enter("/nosuchcommand " + words(random, 400));
    check(sent.empty(), "an unknown command sends no chat");

    // The game's wait between messages still holds for ordinary ones, and never loses a piece
    now += 5000;
    press_enter("one");
    press_enter("two");
    check(sent.empty(), "a second ordinary message in the same second is refused, as before");
    const auto quick = words(random, 450);
    press_enter(quick);
    const auto heard = server();
    check(heard.size() == 1 && heard[0].text == quick, "a long message straight after another arrives whole");
    press_enter("three");
    check(sent.empty(), "an ordinary message straight after a long one waits, as before");

    check(at<uint8_t>(0x10BE4A40) == 0, "the mark is cleared");
}

static LONG WINAPI crashed(EXCEPTION_POINTERS* info)
{
    const auto where = reinterpret_cast<uint32_t>(info->ExceptionRecord->ExceptionAddress);
    printf("  CRASHED at %08x (game %08x), code %08lx\n", where, where - reinterpret_cast<uint32_t>(base) + 0x10000000, info->ExceptionRecord->ExceptionCode);
    printf("  during: %s; called from", doing);
    const auto* stack = reinterpret_cast<const uint32_t*>(info->ContextRecord->Esp);
    for (int i = 0, shown = 0; i < 400 && shown < 12; ++i)
    {
        const uint32_t from = stack[i] - reinterpret_cast<uint32_t>(base);
        if (from > 0x1000 && from < 0x329000)
        {
            printf(" %08x", from + 0x10000000);
            ++shown;
        }
    }
    printf("\n");
    ExitProcess(3);
}

int main(int argc, char** argv)
{
    setvbuf(stdout, nullptr, _IONBF, 0);
    SetUnhandledExceptionFilter(crashed);
    std::ifstream           input(argc > 1 ? argv[1] : "", std::ios::binary);
    const std::vector<char> file((std::istreambuf_iterator<char>(input)), {});
    if (file.empty())
    {
        printf("no file\n");
        return 1;
    }

    for (const uint32_t address : { 0x10000000u, 0x31230000u })
    {
        printf("loaded at %08x\n", address);
        if (!load(file, address))
        {
            printf("  FAILED: that address is taken\n");
            return 1;
        }
        prepare();
        run();
    }

    printf("%d checks, %d failed\n", checks, failures);
    return failures != 0;
}
