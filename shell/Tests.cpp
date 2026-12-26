#define UNICODE
#define _UNICODE
#include <windows.h>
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

static int check(IShellExtInit* init, const std::vector<fs::path>& files,
                 const std::vector<wstring>& verbs, const std::vector<wstring>& names) {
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
    CHECK(GetMenuItemCount(menu) == 0);
    CHECK(cm->QueryContextMenu(menu, 0, 10, 999, CMF_NORMAL) == static_cast<HRESULT>(verbs.size()));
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
    }
    for (const auto& name : names) CHECK(labels.find(name) != wstring::npos);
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
        wchar_t path[32768]{};
        DWORD size = ARRAYSIZE(path);
        HRESULT hr = AssocQueryStringW(0, ASSOCSTR_EXECUTABLE, L".rar", L"open", path, &size);
        if (FAILED(hr) || _wcsicmp(path, argv[2]) != 0)
            std::fwprintf(stderr, L"Resolved .rar to %s (HRESULT %08x), expected %s\n", path, static_cast<unsigned>(hr), argv[2]);
        CHECK(SUCCEEDED(hr) && _wcsicmp(path, argv[2]) == 0);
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
    CHECK(!check(init.Get(), {tar,rar}, both, {root.filename().wstring()+L".rar",L"Photos\\"}));
    CHECK(!check(init.Get(), {file,rar}, add, {root.filename().wstring()+L".rar"}));
    for (const auto& path : {file,tar,rar,folder,root}) fs::remove(path);
    init.Reset();
    if (module) {
        auto unload = reinterpret_cast<decltype(&DllCanUnloadNow)>(GetProcAddress(module,"DllCanUnloadNow"));
        CHECK(unload && unload() == S_OK);
        FreeLibrary(module);
    }
    OleUninitialize();
    std::puts("PASS Explorer COM activation, direct menu icons, six selection patterns and dynamic names");
    return 0;
}
