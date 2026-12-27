// Native Explorer adapter. Only inspect the selection and start FreeRAR.
// All archive I/O and Windows Forms code run outside the shell process.
#define UNICODE
#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shlobj.h>
#include <shellapi.h>
#include <strsafe.h>
#include <atomic>
#include <string>
#include <vector>
#include <algorithm>

extern "C" IMAGE_DOS_HEADER __ImageBase;
namespace {
const CLSID ClassId = {0x7a7d0b26,0x06c7,0x4072,{0xaf,0xa1,0xba,0x56,0x7e,0x53,0xf4,0xbe}};
constexpr wchar_t Labels[] = L"CLSID\\{7a7d0b26-06c7-4072-afa1-ba567e53f4be}\\Labels";
std::atomic<long> objects{0};
using std::wstring;

wstring label(const wchar_t* name, const wchar_t* fallback) {
    wchar_t value[512]{};
    DWORD size = sizeof(value);
    if (RegGetValueW(HKEY_CLASSES_ROOT, Labels, name, RRF_RT_REG_SZ, nullptr, value, &size) == ERROR_SUCCESS && *value)
        return value;
    return fallback;
}

wstring leaf(const wstring& path) {
    return path.substr(path.find_last_of(L"\\/") + 1);
}

bool ends(const wstring& text, const wchar_t* suffix) {
    size_t n = wcslen(suffix);
    return text.size() >= n && _wcsicmp(text.c_str() + text.size() - n, suffix) == 0;
}

bool archive(const wstring& path, const wstring& extensions) {
    auto dot = path.find_last_of(L'.');
    if (dot == wstring::npos) return false;
    auto ext = path.substr(dot);
    for (auto& c : ext) if (c >= 'A' && c <= 'Z') c += 'a' - 'A';
    return extensions.find(L";" + ext + L";") != wstring::npos;
}

wstring stem(const wstring& path, bool folder, bool extracting) {
    auto name = leaf(path);
    if (folder) return name;
    auto dot = name.find_last_of(L'.');
    if (dot != wstring::npos && (dot != 0 || extracting)) name.resize(dot);
    if (extracting && ends(name, L".tar") && (ends(path,L".gz") || ends(path,L".bz2") ||
        ends(path,L".xz") || ends(path,L".lz") || ends(path,L".zst") || ends(path,L".z")))
        name.resize(name.size() - 4);
    dot = name.find_last_of(L'.');
    if (extracting && ends(path, L".rar") && dot != wstring::npos && dot+5 < name.size() &&
        _wcsnicmp(name.c_str()+dot, L".part", 5) == 0 &&
        name.find_first_not_of(L"0123456789", dot+5) == wstring::npos)
        name.resize(dot);
    if (extracting) {
        while (!name.empty() && (name.back() == L'.' || name.back() == L' ')) name.pop_back();
        if (name.empty()) name = L"Archive";
        const auto parent = path.substr(0, path.find_last_of(L"\\/") + 1);
        const auto base = name;
        for (unsigned i = 1; ; ++i) {
            DWORD attrs = GetFileAttributesW((parent + name).c_str());
            if (attrs == INVALID_FILE_ATTRIBUTES || (attrs & FILE_ATTRIBUTE_DIRECTORY)) break;
            name = base + L"~" + std::to_wstring(i);
        }
    }
    return name.empty() ? L"Archive" : name;
}

wstring substitute(wstring text, const wstring& name) {
    auto pos = text.find(L"{0}");
    if (pos != wstring::npos) text.replace(pos, 3, name);
    return text;
}

HBITMAP menuIcon() {
    int size = GetSystemMetrics(SM_CXSMICON);
    auto icon = static_cast<HICON>(LoadImageW(reinterpret_cast<HMODULE>(&__ImageBase),
        MAKEINTRESOURCEW(101), IMAGE_ICON, size, size, LR_DEFAULTCOLOR));
    if (!icon) return nullptr;
    BITMAPINFO info{};
    info.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    info.bmiHeader.biWidth = size;
    info.bmiHeader.biHeight = -size;
    info.bmiHeader.biPlanes = 1;
    info.bmiHeader.biBitCount = 32;
    HDC dc = CreateCompatibleDC(nullptr);
    void* bits = nullptr;
    HBITMAP image = CreateDIBSection(dc, &info, DIB_RGB_COLORS, &bits, nullptr, 0);
    if (image) {
        auto previous = SelectObject(dc, image);
        ZeroMemory(bits, static_cast<size_t>(size) * size * 4);
        DrawIconEx(dc, 0, 0, icon, size, size, 0, nullptr, DI_NORMAL);
        SelectObject(dc, previous);
    }
    DeleteDC(dc);
    DestroyIcon(icon);
    return image;
}

struct Command { wstring verb, text; };

// Large selections exceed the Windows command-line limit. Pass them only to
// the new process, in bounded Unicode values. Newlines cannot occur in paths.
HRESULT selectionEnvironment(const std::vector<wstring>& paths, wstring& line, wstring& block) {
    constexpr wchar_t prefix[] = L"FreeRAR.Selection.";
    std::vector<wstring> entries;
    for (const auto& path : paths) {
        if (path.size() > 32766) return HRESULT_FROM_WIN32(ERROR_FILENAME_EXCED_RANGE);
        if (entries.empty() || entries.back().size() + 1 + path.size() >= 32767)
            entries.emplace_back(prefix + std::to_wstring(entries.size()) + L"=");
        else entries.back() += L'\n';
        entries.back() += path;
    }
    line += L" --selection " + std::to_wstring(entries.size());
    struct Environment {
        LPWCH data = GetEnvironmentStringsW();
        ~Environment() { if (data) FreeEnvironmentStringsW(data); }
    } env;
    if (!env.data) return HRESULT_FROM_WIN32(GetLastError());
    for (auto p = env.data; *p; p += wcslen(p) + 1)
        if (_wcsnicmp(p, prefix, ARRAYSIZE(prefix)-1)) entries.emplace_back(p);
    std::sort(entries.begin(), entries.end(), [](const auto& a, const auto& b) {
        return CompareStringOrdinal(a.c_str(), static_cast<int>(a.find(L'=',1)),
            b.c_str(), static_cast<int>(b.find(L'=',1)), TRUE) == CSTR_LESS_THAN;
    });
    for (const auto& entry : entries) {
        block += entry;
        block += L'\0';
    }
    return S_OK; // wstring supplies the final extra NUL.
}

class Menu final : public IShellExtInit, public IContextMenu {
    std::atomic<ULONG> refs{1};
    std::vector<wstring> paths;
    std::vector<Command> commands;
    HBITMAP icon = nullptr;
public:
    Menu() { ++objects; }
    ~Menu() { if (icon) DeleteObject(icon); --objects; }

    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** out) override {
        if (!out) return E_POINTER;
        *out = nullptr;
        if (riid == IID_IUnknown || riid == IID_IShellExtInit) *out = static_cast<IShellExtInit*>(this);
        else if (riid == IID_IContextMenu) *out = static_cast<IContextMenu*>(this);
        else return E_NOINTERFACE;
        AddRef();
        return S_OK;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return ++refs; }
    ULONG STDMETHODCALLTYPE Release() override { ULONG n = --refs; if (!n) delete this; return n; }

    HRESULT STDMETHODCALLTYPE Initialize(PCIDLIST_ABSOLUTE, IDataObject* data, HKEY) override try {
        paths.clear();
        commands.clear();
        if (!data) return E_INVALIDARG;
        FORMATETC format{CF_HDROP, nullptr, DVASPECT_CONTENT, -1, TYMED_HGLOBAL};
        struct Medium : STGMEDIUM { ~Medium() { ReleaseStgMedium(this); } } medium{};
        HRESULT hr = data->GetData(&format, &medium);
        if (FAILED(hr)) return hr;
        auto drop = static_cast<HDROP>(medium.hGlobal);
        UINT count = DragQueryFileW(drop, 0xffffffff, nullptr, 0);
        std::vector<wstring> selection;
        for (UINT i = 0; i < count; ++i) {
            UINT length = DragQueryFileW(drop, i, nullptr, 0);
            if (!length || length > 32767) return E_INVALIDARG;
            wstring path(length+1, 0);
            if (DragQueryFileW(drop, i, path.data(), length+1) != length) return E_INVALIDARG;
            path.resize(length);
            if (path.find_first_of(L"\"\r\n") != wstring::npos || path.back() == L'\\') return E_INVALIDARG;
            selection.push_back(std::move(path));
        }
        paths.swap(selection);
        return paths.empty() ? E_INVALIDARG : S_OK;
    } catch (...) { return E_FAIL; }

    HRESULT STDMETHODCALLTYPE QueryContextMenu(HMENU menu, UINT pos, UINT first, UINT last, UINT flags) override try {
        commands.clear();
        if ((flags & (CMF_DEFAULTONLY | CMF_NOVERBS)) || paths.empty() || first > last) return S_OK;
        auto extensions = label(L"Extensions", L";.rar;.zip;.tar;.tgz;.7z;.gz;.jar;.zipx;.bz2;.xz;.lz;.zst;.z;.tbz2;.txz;.tzst;.arj;.arc;.ace;");
        bool multi = paths.size() > 1;
        bool onlyArchives = std::all_of(paths.begin(), paths.end(), [&](const auto& path) {
            return archive(path, extensions) && !(GetFileAttributesW(path.c_str()) & FILE_ATTRIBUTE_DIRECTORY);
        });
        if (!icon) icon = menuIcon();
        auto add = [&](const wchar_t* verb, const wchar_t* fallback, const wstring& name = L"") {
            if (commands.size() > last-first) return;
            auto text = substitute(label(verb, fallback), name);
            auto caption = text;
            for (size_t i = 0; (i = caption.find(L'&', i)) != wstring::npos; i += 2) caption.insert(i, 1, L'&');
            MENUITEMINFOW item{};
            item.cbSize = sizeof(item);
            item.fMask = MIIM_ID | MIIM_STRING | MIIM_BITMAP;
            item.wID = first + static_cast<UINT>(commands.size());
            item.dwTypeData = caption.data();
            item.hbmpItem = icon;
            if (InsertMenuItemW(menu, pos, TRUE, &item)) {
                commands.push_back({verb, text});
                ++pos;
            }
        };
        const auto& path = paths.front();
        if (!onlyArchives || multi) {
            auto base = multi ? leaf(path.substr(0, path.find_last_of(L'\\'))) :
                stem(path, (GetFileAttributesW(path.c_str()) & FILE_ATTRIBUTE_DIRECTORY) != 0, false);
            if (base.empty() || base.back() == L':') base = L"Archive";
            auto name = base + L".rar";
            // Mirror QuickAdd: an existing archive may be updated, but a
            // directory or an input archive must get a different output name.
            const auto parent = path.substr(0, path.find_last_of(L'\\') + 1);
            const auto output = parent + name;
            DWORD attrs = GetFileAttributesW(output.c_str());
            if (attrs != INVALID_FILE_ATTRIBUTES && ((attrs & FILE_ATTRIBUTE_DIRECTORY) ||
                std::any_of(paths.begin(), paths.end(), [&](const auto& p) { return !_wcsicmp(p.c_str(), output.c_str()); }))) {
                for (unsigned i = 1; ; ++i) {
                    name = base + L" (" + std::to_wstring(i) + L").rar";
                    if (GetFileAttributesW((parent + name).c_str()) == INVALID_FILE_ATTRIBUTES) break;
                }
            }
            add(L"add", L"Add to archive...");
            add(L"rar", L"Add to \"{0}\"", name);
            add(L"mail", L"Compress and email...");
            add(L"mail-rar", L"Compress to \"{0}\" and email", base + L".rar");
        }
        if (onlyArchives) {
            if (!multi) add(L"open", L"Open with FreeRAR");
            add(L"extract", L"Extract files...");
            add(L"here", L"Extract here");
            if (multi) add(L"separate", L"Extract each archive to separate folder");
            add(L"folder", L"Extract to \"{0}\\\"", stem(path, false, true));
        }
        if (flags & CMF_EXTENDEDVERBS) {
            if (onlyArchives) add(L"test", L"Test archive");
            add(L"zip", L"Compress to ZIP");
            add(L"7z", L"Compress to 7Z");
        }
        return MAKE_HRESULT(SEVERITY_SUCCESS, FACILITY_NULL, static_cast<USHORT>(commands.size()));
    } catch (...) { return E_FAIL; }

    HRESULT STDMETHODCALLTYPE GetCommandString(UINT_PTR id, UINT type, UINT*, LPSTR out, UINT length) override try {
        if (type == GCS_VALIDATEA || type == GCS_VALIDATEW) return id < commands.size() ? S_OK : S_FALSE;
        if (id >= commands.size() || !out || !length) return E_INVALIDARG;
        if (type != GCS_VERBW && type != GCS_VERBA && type != GCS_HELPTEXTW && type != GCS_HELPTEXTA)
            return E_INVALIDARG;
        const auto& cmd = commands[id];
        auto text = (type == GCS_VERBW || type == GCS_VERBA) ? L"FreeRAR." + cmd.verb : cmd.text;
        if (type & GCS_UNICODE) return StringCchCopyW(reinterpret_cast<LPWSTR>(out), length, text.c_str());
        return WideCharToMultiByte(CP_ACP, 0, text.c_str(), -1, out, length, nullptr, nullptr) ? S_OK : E_FAIL;
    } catch (...) { return E_FAIL; }

    HRESULT STDMETHODCALLTYPE InvokeCommand(CMINVOKECOMMANDINFO* request) override try {
        if (!request || request->cbSize < sizeof(*request)) return E_INVALIDARG;
        size_t index = LOWORD(reinterpret_cast<UINT_PTR>(request->lpVerb));
        auto extended = reinterpret_cast<const CMINVOKECOMMANDINFOEX*>(request);
        bool wide = request->cbSize >= sizeof(*extended) && (request->fMask & CMIC_MASK_UNICODE) &&
            !IS_INTRESOURCE(extended->lpVerbW);
        if (wide || !IS_INTRESOURCE(request->lpVerb)) {
            for (index = 0; index < commands.size(); ++index) {
                if (wide) {
                    if (!_wcsicmp((L"FreeRAR." + commands[index].verb).c_str(), extended->lpVerbW)) break;
                } else {
                    char verb[64]{};
                    if (SUCCEEDED(GetCommandString(index, GCS_VERBA, nullptr, verb, sizeof(verb))) &&
                        !_stricmp(verb, request->lpVerb)) break;
                }
            }
        }
        if (index >= commands.size() || paths.empty()) return E_INVALIDARG;
        wchar_t module[32768];
        DWORD n = GetModuleFileNameW(reinterpret_cast<HMODULE>(&__ImageBase), module, ARRAYSIZE(module));
        if (!n || n >= ARRAYSIZE(module)) return E_FAIL;
        wstring dir(module);
        dir.resize(dir.find_last_of(L'\\'));
        wstring exe = dir + L"\\FreeRAR.exe";
        wstring line = L"\"" + exe + L"\" --" + commands[index].verb;
        const auto header = line.size();
        wstring environment;
        for (const auto& path : paths) {
            if (line.size() + path.size() + 3 >= 32767) {
                line.resize(header);
                HRESULT hr = selectionEnvironment(paths, line, environment);
                if (FAILED(hr)) return hr;
                break;
            }
            line += L" \"" + path + L"\"";
        }
        STARTUPINFOW startup{};
        startup.cb = sizeof(startup);
        PROCESS_INFORMATION pi{};
        if (!CreateProcessW(exe.c_str(), line.data(), nullptr, nullptr, FALSE, CREATE_UNICODE_ENVIRONMENT,
            environment.empty() ? nullptr : environment.data(), dir.c_str(), &startup, &pi))
            return HRESULT_FROM_WIN32(GetLastError());
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        return S_OK;
    } catch (...) { return E_FAIL; }
};

class Factory final : public IClassFactory {
    std::atomic<ULONG> refs{1};
public:
    Factory() { ++objects; }
    ~Factory() { --objects; }
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void** out) override {
        if (!out) return E_POINTER;
        *out = nullptr;
        if (iid != IID_IUnknown && iid != IID_IClassFactory) return E_NOINTERFACE;
        *out = static_cast<IClassFactory*>(this);
        AddRef();
        return S_OK;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return ++refs; }
    ULONG STDMETHODCALLTYPE Release() override { ULONG n=--refs; if (!n) delete this; return n; }
    HRESULT STDMETHODCALLTYPE LockServer(BOOL lock) override { if (lock) ++objects; else --objects; return S_OK; }
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID iid, void** out) override {
        if (outer) return CLASS_E_NOAGGREGATION;
        auto instance = new(std::nothrow) Menu();
        if (!instance) return E_OUTOFMEMORY;
        auto hr = instance->QueryInterface(iid,out);
        instance->Release();
        return hr;
    }
};
}

STDAPI DllCanUnloadNow() { return objects == 0 ? S_OK : S_FALSE; }

STDAPI DllGetClassObject(REFCLSID id, REFIID iid, void** out) {
    if (id != ClassId) return CLASS_E_CLASSNOTAVAILABLE;
    auto factory = new(std::nothrow) Factory();
    if (!factory) return E_OUTOFMEMORY;
    auto hr = factory->QueryInterface(iid,out);
    factory->Release();
    return hr;
}
