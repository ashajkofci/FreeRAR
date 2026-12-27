#define UNICODE
#define _UNICODE
#include <windows.h>
#include <tlhelp32.h>
#include <shlobj.h>
#include <shlwapi.h>
#include <wrl/client.h>
#include <filesystem>
#include <fstream>
#include <string>
#include <vector>
#include <cstdio>

using Microsoft::WRL::ComPtr;
using std::wstring;
namespace fs = std::filesystem;

#define CHECK(x) do { if (!(x)) { std::fprintf(stderr, "Shell assertion failed at %d: %s\n", __LINE__, #x); return 1; } } while(0)

enum class By { Offset, Ansi, Unicode };

// InvokeCommand returns after process creation. Wait for our own child to
// exit before inspecting results, removing fixtures or starting another job.
static int waitForCommand() {
    HANDLE snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    CHECK(snapshot != INVALID_HANDLE_VALUE);
    PROCESSENTRY32W child{};
    child.dwSize = sizeof(child);
    for (BOOL more = Process32FirstW(snapshot, &child); more; more = Process32NextW(snapshot, &child)) {
        if (child.th32ParentProcessID != GetCurrentProcessId() || _wcsicmp(child.szExeFile, L"FreeRAR.exe")) continue;
        HANDLE process = OpenProcess(SYNCHRONIZE, FALSE, child.th32ProcessID);
        if (!process && GetLastError() == ERROR_INVALID_PARAMETER) continue; // Already exited.
        CHECK(process);
        DWORD result = WaitForSingleObject(process, 60000);
        CloseHandle(process);
        CHECK(result == WAIT_OBJECT_0);
    }
    CloseHandle(snapshot);
    return 0;
}

static int check(IShellExtInit* init, const std::vector<fs::path>& files,
                 const std::vector<wstring>& verbs, const std::vector<wstring>& names,
                 int invoke = -1, UINT flags = CMF_NORMAL, By by = By::Offset) {
    std::vector<PCIDLIST_ABSOLUTE> ids;
    for (const auto& file : files) {
        PIDLIST_ABSOLUTE id = nullptr;
        CHECK(SUCCEEDED(SHParseDisplayName(file.c_str(), nullptr, &id, 0, nullptr)));
        ids.push_back(id);
    }
    ComPtr<IShellItemArray> items;
    CHECK(SUCCEEDED(SHCreateShellItemArrayFromIDLists(static_cast<UINT>(ids.size()), ids.data(), &items)));
    for (auto id : ids) CoTaskMemFree(const_cast<PIDLIST_ABSOLUTE>(id));
    ComPtr<IDataObject> data;
    CHECK(SUCCEEDED(items->BindToHandler(nullptr, BHID_DataObject, IID_PPV_ARGS(&data))));
    CHECK(SUCCEEDED(init->Initialize(nullptr, data.Get(), nullptr)));
    ComPtr<IContextMenu> cm;
    CHECK(SUCCEEDED(init->QueryInterface(IID_PPV_ARGS(&cm))));
    HMENU menu = CreatePopupMenu();
    CHECK(cm->QueryContextMenu(menu, 0, 10, 999, CMF_DEFAULTONLY) == S_OK);
    CHECK(cm->QueryContextMenu(menu, 0, 10, 999, CMF_NOVERBS) == S_OK);
    CHECK(cm->QueryContextMenu(menu, 0, 11, 10, flags) == S_OK);
    CHECK(GetMenuItemCount(menu) == 0);
    CHECK(cm->QueryContextMenu(menu, 0, 10, 10, flags) == 1 && GetMenuItemCount(menu) == 1);
    CHECK(RemoveMenu(menu, 0, MF_BYPOSITION));
    CHECK(cm->QueryContextMenu(menu, 0, 10, 999, flags) == static_cast<HRESULT>(verbs.size()));
    CHECK(GetMenuItemCount(menu) == static_cast<int>(verbs.size()));
    wstring labels;
    for (UINT i = 0; i < verbs.size(); ++i) {
        wchar_t text[512]{};
        MENUITEMINFOW item{};
        item.cbSize = sizeof(item);
        item.fMask = MIIM_BITMAP | MIIM_STRING | MIIM_SUBMENU | MIIM_ID;
        item.dwTypeData = text;
        item.cch = ARRAYSIZE(text);
        CHECK(GetMenuItemInfoW(menu, i, TRUE, &item));
        CHECK(item.hSubMenu == nullptr && item.hbmpItem != nullptr && text[0] && item.wID == 10+i);
        labels += text;
        wchar_t verb[80]{};
        CHECK(SUCCEEDED(cm->GetCommandString(i, GCS_VERBW, nullptr, reinterpret_cast<char*>(verb), ARRAYSIZE(verb))));
        CHECK(L"FreeRAR." + verbs[i] == verb);
        CHECK(cm->GetCommandString(i, GCS_VALIDATEW, nullptr, nullptr, 0) == S_OK);
        CHECK(cm->GetCommandString(i, GCS_HELPTEXTW, nullptr, reinterpret_cast<char*>(text), ARRAYSIZE(text)) == S_OK);
        CHECK(wstring(text).find(L"&&") == wstring::npos);
    }
    for (const auto& name : names) CHECK(labels.find(name) != wstring::npos);
    CHECK(cm->GetCommandString(verbs.size(), GCS_VALIDATEA, nullptr, nullptr, 0) == S_FALSE);
    CMINVOKECOMMANDINFOEX request{};
    request.cbSize = sizeof(request);
    request.nShow = SW_SHOWNORMAL;
    request.fMask = CMIC_MASK_UNICODE;
    request.lpVerbW = L"FreeRAR.unknown";
    auto info = reinterpret_cast<CMINVOKECOMMANDINFO*>(&request);
    CHECK(cm->InvokeCommand(info) == E_INVALIDARG);
    if (invoke >= 0) {
        const auto wide = L"FreeRAR." + verbs.at(invoke);
        char ansi[80]{};
        CHECK(cm->GetCommandString(invoke, GCS_VERBA, nullptr, ansi, ARRAYSIZE(ansi)) == S_OK);
        request.fMask = by == By::Unicode ? CMIC_MASK_UNICODE : 0;
        request.lpVerbW = by == By::Unicode ? wide.c_str() : nullptr;
        request.lpVerb = by == By::Ansi ? ansi : by == By::Offset ? MAKEINTRESOURCEA(invoke) : nullptr;
        CHECK(SUCCEEDED(cm->InvokeCommand(info)));
        CHECK(!waitForCommand());
    }
    DestroyMenu(menu);
    return 0;
}

int wmain(int argc, wchar_t** argv) {
    CHECK(SUCCEEDED(OleInitialize(nullptr)));
    CLSID classId{};
    CHECK(SUCCEEDED(CLSIDFromString(L"{7a7d0b26-06c7-4072-afa1-ba567e53f4be}", &classId)));
    ComPtr<IShellExtInit> init;
    HMODULE module = nullptr;
    if (argc == 3 && wstring(argv[1]) == L"--installed") {
        CHECK(SUCCEEDED(CoCreateInstance(classId, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&init))));
        for (const auto* ext : {L".rar", L".7z"}) {
            wchar_t path[32768]{};
            DWORD size = ARRAYSIZE(path);
            auto id = L"FreeRAR" + wstring(ext);
            CHECK(SUCCEEDED(AssocQueryStringW(ASSOCF_INIT_FIXED_PROGID, ASSOCSTR_EXECUTABLE,
                id.c_str(), L"open", path, &size)));
            CHECK(_wcsicmp(path, argv[2]) == 0);
            size = ARRAYSIZE(path);
            CHECK(SUCCEEDED(AssocQueryStringW(0, ASSOCSTR_EXECUTABLE, ext, L"open", path, &size)));
            std::fwprintf(stderr,L"Effective Windows handler for %ls: %ls\n",ext,path);
            // A fresh Windows profile may explicitly route the type to its
            // consent picker. Distinguish that result from a broken command.
            wchar_t system[MAX_PATH]{};
            CHECK(GetSystemDirectoryW(system, MAX_PATH));
            auto picker = fs::path(system) / "OpenWith.exe";
            CHECK(!_wcsicmp(path, argv[2]) || !_wcsicmp(path, picker.c_str()));
        }
    } else {
        // Exercise the built DLL without registering anything on the build PC.
        module = LoadLibraryExW(fs::absolute(L"bin\\FreeRAR.Shell.dll").c_str(), nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
        CHECK(module);
        auto getClass = reinterpret_cast<decltype(&DllGetClassObject)>(GetProcAddress(module,"DllGetClassObject"));
        ComPtr<IClassFactory> factory;
        CHECK(getClass && SUCCEEDED(getClass(classId, IID_PPV_ARGS(&factory))));
        CHECK(SUCCEEDED(factory->CreateInstance(nullptr, IID_PPV_ARGS(&init))));
    }
    const auto root = fs::temp_directory_path() / (L"FreeRAR-Menu-" + std::to_wstring(GetCurrentProcessId()));
    CHECK(fs::create_directory(root));
    const auto folder = root / L"Docs.v2";
    const auto file = root / L"Read & write.txt";
    const auto tar = root / L"Photos.tar.gz";
    const auto rar = root / L"Docs.part01.RAR";
    CHECK(fs::create_directory(folder));
    for (const auto& path : {file,tar,rar}) std::ofstream(path).put('x');
    const std::vector<wstring> add{L"add", L"rar", L"mail", L"mail-rar"};
    const std::vector<wstring> extract{L"open", L"extract", L"here", L"folder"};
    const std::vector<wstring> both{L"add", L"rar", L"mail", L"mail-rar", L"extract", L"here", L"separate", L"folder"};
    CHECK(!check(init.Get(), {file}, add, {L"Read && write.rar"}));
    CHECK(!check(init.Get(), {folder}, add, {L"Docs.v2.rar"}));
    CHECK(!check(init.Get(), {tar}, extract, {L"Photos\\"}));
    CHECK(!check(init.Get(), {rar}, extract, {L"Docs\\"}));
    const auto collision = root / L"Read & write.txt.zip";
    std::ofstream(collision).put('x');
    CHECK(!check(init.Get(), {collision}, extract, {L"Read && write.txt~1\\"}));
    fs::remove(collision);
    CHECK(!check(init.Get(), {tar,rar}, both, {root.filename().wstring()+L".rar",L"Photos\\"}));
    CHECK(!check(init.Get(), {file,rar}, add, {root.filename().wstring()+L".rar"}));
    const std::vector<wstring> pack{L"add", L"rar", L"mail", L"mail-rar", L"zip", L"7z"};
    const std::vector<wstring> unpack{L"open", L"extract", L"here", L"folder", L"test", L"zip", L"7z"};
    const auto namedFolder = root / L"folder.ZIP";
    CHECK(fs::create_directory(namedFolder));
    CHECK(!check(init.Get(), {namedFolder}, pack, {L"folder.ZIP.rar"}, -1, CMF_EXTENDEDVERBS));
    fs::remove(namedFolder);
    CHECK(!check(init.Get(), {rar}, unpack, {L"Docs\\"}, -1, CMF_EXTENDEDVERBS));
    const auto zstd = root / L"Photos.TAR.ZST";
    std::ofstream(zstd).put('x');
    CHECK(!check(init.Get(), {zstd}, extract, {L"Photos\\"}));
    fs::remove(zstd);
    const auto duplicate = root / (root.filename().wstring() + L".rar");
    std::ofstream(duplicate).put('x');
    CHECK(!check(init.Get(), {file,duplicate}, add, {root.filename().wstring()+L" (1).rar"}));
    fs::remove(duplicate);
    const auto occupied = root / L"Read & write.rar";
    CHECK(fs::create_directory(occupied));
    const auto occupiedNext = root / L"Read & write (1).rar";
    std::ofstream(occupiedNext).put('x');
    CHECK(!check(init.Get(), {file}, add, {L"Read && write (2).rar", L"Read && write.rar"}));
    fs::remove(occupiedNext);
    fs::remove(occupied);
    if (argc == 2 && wstring(argv[1]) == L"--stress") {
        auto before = GetGuiResources(GetCurrentProcess(), GR_GDIOBJECTS);
        for (int i=0; i<200; ++i) {
            CHECK(!check(init.Get(), {file}, pack, {L"Read && write.rar"}, -1, CMF_EXTENDEDVERBS));
            CHECK(!check(init.Get(), {folder}, add, {L"Docs.v2.rar"}));
            CHECK(!check(init.Get(), {tar,rar}, both, {L"Photos\\"}));
            CHECK(!check(init.Get(), {file,rar}, add, {}));
            CHECK(!check(init.Get(), {rar}, unpack, {L"Docs\\"}, -1, CMF_EXTENDEDVERBS));
        }
        CHECK(GetGuiResources(GetCurrentProcess(), GR_GDIOBJECTS) <= before);
        std::puts("PASS 1000 menu cycles, no growth in GDI objects");
    }
    if (!module || (argc == 2 && wstring(argv[1]) == L"--local-app")) {
        const auto output = root / L"Read & write.rar";
        const auto extracted = root / L"Read & write" / file.filename();
        CHECK(!check(init.Get(), {file}, add, {}, 1));
        CHECK(fs::exists(output));
        CHECK(!check(init.Get(), {output}, extract, {}, 3));
        CHECK(std::ifstream(extracted).get() == 'x');
        fs::remove(extracted);
        fs::remove(extracted.parent_path());
        for (int index : {4,5}) {
            const auto packed = root / (L"Read & write." + pack[index]);
            CHECK(!check(init.Get(), {file}, pack, {}, index, CMF_EXTENDEDVERBS, index == 4 ? By::Unicode : By::Ansi));
            CHECK(fs::exists(packed));
            if (index == 4) {
                // Two archives share a base name. Neither may overwrite the other.
                CHECK(!check(init.Get(), {output, packed}, both, {}, 6, CMF_NORMAL, By::Unicode));
                for (const auto& dir : {L"Read & write", L"Read & write (2)"}) {
                    const auto result = root / dir / file.filename();
                    CHECK(std::ifstream(result).get() == 'x');
                    fs::remove(result);
                    fs::remove(result.parent_path());
                }
                fs::remove(packed);
            } else {
                const auto moved = folder / packed.filename();
                fs::rename(packed, moved);
                CHECK(!check(init.Get(), {moved}, extract, {}, 2, CMF_NORMAL, By::Ansi));
                const auto result = folder / file.filename();
                CHECK(std::ifstream(result).get() == 'x');
                fs::remove(result);
                fs::remove(moved);
            }
        }
        fs::remove(output);
        // The combined selection is longer than a CreateProcess command line.
        std::vector<fs::path> batch;
        for (int i=0; i<400; ++i) {
            batch.push_back(folder / (L"Résumé 漢 & " + wstring(64,L'x') + std::to_wstring(i) + L".txt"));
            std::ofstream(batch.back()) << i;
        }
        const auto packed = folder / L"Docs.v2.zip";
        const auto dest = folder / L"Docs.v2";
        CHECK(!check(init.Get(), batch, pack, {}, 4, CMF_EXTENDEDVERBS, By::Ansi));
        CHECK(fs::exists(packed));
        CHECK(!check(init.Get(), {packed}, extract, {}, 3));
        for (size_t i=0; i<batch.size(); ++i) {
            auto result = dest / batch[i].filename();
            std::string text;
            const bool read = !!std::getline(std::ifstream(result), text);
            if (!read || text != std::to_string(i)) {
                std::fprintf(stderr, "Menu file %zu: read=%d, exists=%d, value='%s'\n",
                    i, read, fs::exists(result), text.c_str());
                return 1;
            }
            fs::remove(result);
            fs::remove(batch[i]);
        }
        fs::remove(dest);
        fs::remove(packed);
        std::puts("PASS numeric, Unicode and ANSI command invocation, RAR/ZIP/7Z and 400-file round trip");
    }
    for (const auto& path : {file,tar,rar,folder,root}) fs::remove(path);
    init.Reset();
    if (module) {
        auto unload = reinterpret_cast<decltype(&DllCanUnloadNow)>(GetProcAddress(module,"DllCanUnloadNow"));
        CHECK(unload && unload() == S_OK);
        FreeLibrary(module);
    }
    OleUninitialize();
    std::puts("PASS Explorer COM activation, icons, normal and extended menus, command validation and dynamic names");
    return 0;
}
