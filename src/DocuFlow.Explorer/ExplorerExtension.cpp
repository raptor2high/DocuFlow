#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <appmodel.h>
#include <shlobj.h>
#include <shlwapi.h>
#include <atomic>
#include <memory>
#include <new>
#include <string>

namespace
{
// These two classes are declared in build/msix/AppxManifest.xml.
constexpr CLSID ExplorerClass{0x5bd7e196, 0x3951, 0x40bd, {0xb8, 0xd4, 0x0b, 0x03, 0x22, 0x75, 0x5e, 0x1f}};
constexpr CLSID ApplicationClass{0x2e7a1ec0, 0x0b70, 0x47bd, {0x98, 0x6f, 0x0f, 0x81, 0x88, 0xcd, 0xab, 0x90}};
HMODULE module;
std::atomic<long> outstanding{};

bool MenuEnabled()
{
    UINT32 length = 0;
    if (GetCurrentPackageFamilyName(&length, nullptr) != ERROR_INSUFFICIENT_BUFFER) return false;
    std::wstring family(length, L'\0');
    if (GetCurrentPackageFamilyName(&length, family.data()) != ERROR_SUCCESS) return false;

    PWSTR localAppData = nullptr;
    HRESULT status = SHGetKnownFolderPath(FOLDERID_LocalAppData, KF_FLAG_NO_PACKAGE_REDIRECTION, nullptr, &localAppData);
    std::unique_ptr<wchar_t, decltype(&CoTaskMemFree)> knownFolder(localAppData, CoTaskMemFree);
    if (FAILED(status))
        return false;

    std::wstring marker(knownFolder.get());
    marker += L"\\Packages\\";
    marker += family.c_str();
    marker += L"\\LocalState\\explorer-menu.disabled";
    if (GetFileAttributesW(marker.c_str()) != INVALID_FILE_ATTRIBUTES) return false;
    DWORD error = GetLastError();
    return error == ERROR_FILE_NOT_FOUND || error == ERROR_PATH_NOT_FOUND;
}

std::wstring ReadPaths(IShellItemArray* selection)
{
    std::wstring paths;
    DWORD count = 0;
    if (FAILED(selection->GetCount(&count))) return paths;
    for (DWORD i = 0; i < count; ++i)
    {
        IShellItem* item = nullptr;
        if (FAILED(selection->GetItemAt(i, &item))) continue;
        PWSTR value = nullptr;
        HRESULT status = item->GetDisplayName(SIGDN_FILESYSPATH, &value);
        item->Release();
        std::unique_ptr<wchar_t, decltype(&CoTaskMemFree)> path(value, CoTaskMemFree);
        if (FAILED(status) || !path) continue;
        if (!paths.empty()) paths += L'"'; // A double quote cannot appear in a Windows filename.
        paths += path.get();
    }
    return paths;
}

void OpenSelection(const std::wstring& paths)
{
    IExecuteCommand* command = nullptr;
    if (FAILED(CoCreateInstance(ApplicationClass, nullptr, CLSCTX_LOCAL_SERVER, IID_PPV_ARGS(&command))))
        return;
    if (SUCCEEDED(command->SetParameters(paths.c_str()))) command->Execute();
    command->Release();
}

struct Invocation
{
    HMODULE library;
    std::wstring paths;
};

DWORD WINAPI InvokeOnWorker(void* data)
{
    auto* invocation = static_cast<Invocation*>(data);
    HMODULE library = invocation->library;
    HRESULT initialized = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    if (SUCCEEDED(initialized))
    {
        try { if (MenuEnabled()) OpenSelection(invocation->paths); }
        catch (...) { } // A selection must never unwind into Explorer.
        CoUninitialize();
    }
    delete invocation;
    FreeLibraryAndExitThread(library, 0);
}

template<typename Interface>
class ComObject : public Interface
{
public:
    ComObject() { ++outstanding; }
    ULONG STDMETHODCALLTYPE AddRef() noexcept final { return ++references; }
    ULONG STDMETHODCALLTYPE Release() noexcept final
    {
        ULONG count = --references;
        if (count == 0) delete this;
        return count;
    }
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID id, void** result) noexcept final
    {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (id != IID_IUnknown && id != __uuidof(Interface)) return E_NOINTERFACE;
        *result = static_cast<Interface*>(this);
        AddRef();
        return S_OK;
    }

protected:
    virtual ~ComObject() { --outstanding; }

private:
    std::atomic<ULONG> references{1};
};

class Command final : public ComObject<IExplorerCommand>
{
public:
    HRESULT STDMETHODCALLTYPE GetTitle(IShellItemArray*, LPWSTR* title) noexcept override
    {
        return SHStrDupW(L"Open in DocuFlow", title);
    }

    HRESULT STDMETHODCALLTYPE GetIcon(IShellItemArray*, LPWSTR* icon) noexcept override
    {
        *icon = nullptr;
        try
        {
            std::wstring path(32768, L'\0');
            DWORD length = GetModuleFileNameW(module, path.data(), static_cast<DWORD>(path.size()));
            if (length == 0 || length >= path.size()) return E_FAIL;
            path.resize(length);
            path.resize(path.find_last_of(L'\\') + 1);
            path += L"DocuFlow.exe,0";
            return SHStrDupW(path.c_str(), icon);
        }
        catch (const std::bad_alloc&) { return E_OUTOFMEMORY; }
    }

    HRESULT STDMETHODCALLTYPE GetToolTip(IShellItemArray*, LPWSTR* tip) noexcept override
    {
        return SHStrDupW(L"Open the DocuFlow wheel for the selected items", tip);
    }

    HRESULT STDMETHODCALLTYPE GetCanonicalName(GUID* id) noexcept override
    {
        *id = ExplorerClass;
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE GetState(IShellItemArray*, BOOL, EXPCMDSTATE* state) noexcept override
    {
        *state = ECS_HIDDEN;
        try { if (MenuEnabled()) *state = ECS_ENABLED; }
        catch (const std::bad_alloc&) { return E_OUTOFMEMORY; }
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE Invoke(IShellItemArray* selection, IBindCtx*) noexcept override
    {
        if (!selection) return E_INVALIDARG;
        EXPCMDSTATE state;
        HRESULT status = GetState(selection, FALSE, &state);
        if (FAILED(status) || state != ECS_ENABLED) return FAILED(status) ? status : E_ACCESSDENIED;

        try
        {
            // Copy the paths while Explorer owns the selection. The worker only needs strings.
            auto invocation = std::make_unique<Invocation>();
            invocation->paths = ReadPaths(selection);
            if (invocation->paths.empty()) return S_FALSE;
            if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS, reinterpret_cast<LPCWSTR>(&module), &invocation->library))
                return HRESULT_FROM_WIN32(GetLastError());
            auto* request = invocation.release();
            HANDLE thread = CreateThread(nullptr, 0, InvokeOnWorker, request, 0, nullptr);
            if (!thread)
            {
                status = HRESULT_FROM_WIN32(GetLastError());
                FreeLibrary(request->library);
                delete request;
                return status;
            }
            CloseHandle(thread);
            return S_OK;
        }
        catch (const std::bad_alloc&) { return E_OUTOFMEMORY; }
    }

    HRESULT STDMETHODCALLTYPE GetFlags(EXPCMDFLAGS* flags) noexcept override
    {
        *flags = ECF_DEFAULT;
        return S_OK;
    }

    HRESULT STDMETHODCALLTYPE EnumSubCommands(IEnumExplorerCommand** commands) noexcept override
    {
        *commands = nullptr;
        return E_NOTIMPL;
    }
};

class Factory final : public ComObject<IClassFactory>
{
public:
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID id, void** result) noexcept override
    {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (outer) return CLASS_E_NOAGGREGATION;
        auto* command = new (std::nothrow) Command;
        if (!command) return E_OUTOFMEMORY;
        HRESULT status = command->QueryInterface(id, result);
        command->Release();
        return status;
    }

    HRESULT STDMETHODCALLTYPE LockServer(BOOL lock) noexcept override
    {
        if (lock) ++outstanding;
        else --outstanding;
        return S_OK;
    }
};
}

BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH) module = instance;
    return TRUE;
}

extern "C" HRESULT WINAPI DllGetClassObject(REFCLSID clsid, REFIID id, void** result)
{
    if (!result) return E_POINTER;
    *result = nullptr;
    if (clsid != ExplorerClass) return CLASS_E_CLASSNOTAVAILABLE;
    auto* factory = new (std::nothrow) Factory;
    if (!factory) return E_OUTOFMEMORY;
    HRESULT status = factory->QueryInterface(id, result);
    factory->Release();
    return status;
}

extern "C" HRESULT WINAPI DllCanUnloadNow()
{
    return outstanding == 0 ? S_OK : S_FALSE;
}
