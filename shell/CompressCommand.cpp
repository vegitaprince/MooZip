#define NOMINMAX
#include <windows.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include <wrl.h>
#include <string>
#include <vector>
#include <memory>
using namespace Microsoft::WRL;
static HMODULE moduleHandle;

// No archive work runs in Explorer. Pass the shell's complete selection to one
// MooZip process, with Win32 quoting for roots and other trailing backslashes.
static std::wstring Quote(const std::wstring& value)
{
    const auto end = value.find_last_not_of(L'\\');
    const auto trailing = end == std::wstring::npos ? value.size() : value.size() - end - 1;
    return L"\"" + value + std::wstring(trailing, L'\\') + L"\"";
}

enum class SelectionMode { Any, MultipleAny, SingleArchive, MultipleArchives };

static bool IsFileSystemItem(IShellItem* item)
{
    if (!item) return false;
    SFGAOF attr{};
    return SUCCEEDED(item->GetAttributes(SFGAO_FILESYSTEM, &attr)) && (attr & SFGAO_FILESYSTEM);
}

static bool IsSupportedArchive(IShellItem* item)
{
    if (!item) return false;
    SFGAOF attr{};
    // Windows marks .zip files as SFGAO_FOLDER | SFGAO_STREAM via zipfldr.dll.
    if (FAILED(item->GetAttributes(SFGAO_FILESYSTEM | SFGAO_FOLDER | SFGAO_STREAM, &attr))) return false;
    if (!(attr & SFGAO_FILESYSTEM)) return false;
    if ((attr & (SFGAO_FOLDER | SFGAO_STREAM)) == SFGAO_FOLDER) return false;
    PWSTR path = nullptr;
    if (FAILED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)) || !path) return false;
    auto ext = PathFindExtensionW(path);
    bool supported = !_wcsicmp(ext, L".zip") || !_wcsicmp(ext, L".7z") ||
                     !_wcsicmp(ext, L".rar") || !_wcsicmp(ext, L".tar");
    CoTaskMemFree(path);
    return supported;
}

class Command
    : public RuntimeClass<RuntimeClassFlags<ClassicCom>, IExplorerCommand>
{
public:
    Command(const wchar_t* title, const wchar_t* verb, GUID id, SelectionMode mode)
        : title_(title), verb_(verb), id_(id), mode_(mode) {}
    IFACEMETHODIMP GetTitle(IShellItemArray*, PWSTR* title) override { return SHStrDupW(title_, title); }
    IFACEMETHODIMP GetIcon(IShellItemArray*, PWSTR* icon) override { *icon = nullptr; return E_NOTIMPL; }
    IFACEMETHODIMP GetToolTip(IShellItemArray*, PWSTR* tip) override { *tip = nullptr; return E_NOTIMPL; }
    IFACEMETHODIMP GetCanonicalName(GUID* name) override { *name = id_; return S_OK; }
    IFACEMETHODIMP GetState(IShellItemArray* items, BOOL, EXPCMDSTATE* state) override
    {
        *state = Matches(items) ? ECS_ENABLED : ECS_HIDDEN;
        return S_OK;
    }
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override { *flags = ECF_DEFAULT; return S_OK; }
    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** commands) override { *commands = nullptr; return E_NOTIMPL; }
    IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override
    {
        if (!items) return E_INVALIDARG;
        if (!Matches(items)) return E_INVALIDARG;
        DWORD count = 0;
        HRESULT hr = items->GetCount(&count);
        if (FAILED(hr) || count == 0) return FAILED(hr) ? hr : E_INVALIDARG;
        try
        {
            std::vector<wchar_t> location(32768);
            DWORD length = GetModuleFileNameW(moduleHandle, location.data(), static_cast<DWORD>(location.size()));
            if (!length || length >= location.size()) return HRESULT_FROM_WIN32(ERROR_FILENAME_EXCED_RANGE);
            std::wstring exe(location.data(), length);
            exe.resize(exe.find_last_of(L'\\') + 1);
            exe += L"MooZip.exe";
            std::wstring command = Quote(exe) + L" " + verb_;
            for (DWORD i = 0; i < count; ++i)
            {
                ComPtr<IShellItem> item;
                hr = items->GetItemAt(i, &item);
                if (FAILED(hr)) return hr;
                PWSTR raw = nullptr;
                hr = item->GetDisplayName(SIGDN_FILESYSPATH, &raw);
                if (FAILED(hr)) return hr;
                std::unique_ptr<wchar_t, decltype(&CoTaskMemFree)> path(raw, CoTaskMemFree);
                command += L" " + Quote(path.get());
                if (command.size() >= 32767) return HRESULT_FROM_WIN32(ERROR_FILENAME_EXCED_RANGE);
            }
            STARTUPINFOW startup{ sizeof(startup) };
            PROCESS_INFORMATION process{};
            if (!CreateProcessW(exe.c_str(), command.data(), nullptr, nullptr, FALSE, 0,
                                nullptr, nullptr, &startup, &process)) return HRESULT_FROM_WIN32(GetLastError());
            CloseHandle(process.hThread);
            CloseHandle(process.hProcess);
            return S_OK;
        }
        catch (const std::bad_alloc&) { return E_OUTOFMEMORY; }
    }
private:
    bool Matches(IShellItemArray* items) const
    {
        if (!items) return false;
        DWORD count = 0;
        if (FAILED(items->GetCount(&count)) || count == 0) return false;
        switch (mode_)
        {
        case SelectionMode::Any:
            return true;
        case SelectionMode::MultipleAny:
            if (count < 2) return false;
            for (DWORD i = 0; i < count; ++i)
            {
                ComPtr<IShellItem> item;
                if (FAILED(items->GetItemAt(i, &item)) || !IsFileSystemItem(item.Get())) return false;
            }
            return true;
        case SelectionMode::SingleArchive:
        {
            if (count != 1) return false;
            ComPtr<IShellItem> item;
            return SUCCEEDED(items->GetItemAt(0, &item)) && IsSupportedArchive(item.Get());
        }
        case SelectionMode::MultipleArchives:
            if (count < 2) return false;
            for (DWORD i = 0; i < count; ++i)
            {
                ComPtr<IShellItem> item;
                if (FAILED(items->GetItemAt(i, &item)) || !IsSupportedArchive(item.Get())) return false;
            }
            return true;
        }
        return false;
    }
    const wchar_t* title_;
    const wchar_t* verb_;
    GUID id_;
    SelectionMode mode_;
};

#define DEFINE_COMMAND(name, guid, label, verb, mode) \
    class __declspec(uuid(guid)) name final : public Command { \
    public: name() : Command(label, verb, __uuidof(name), mode) {} \
    }; \
    CoCreatableClass(name)

DEFINE_COMMAND(CompressCommand, "60F872E6-1916-4F9B-8951-D20ACCDFA3C8", L"MooZip으로 압축…", L"--create", SelectionMode::Any);
DEFINE_COMMAND(CompressEachCommand, "E1A4C8D2-7B3F-4E91-9A62-5C8D3E1F2A40", L"각각 압축하기", L"--create-each", SelectionMode::MultipleAny);
DEFINE_COMMAND(SmartCommand, "2B3CBA82-331B-4D81-B55E-ED16A6761E27", L"알아서 풀기", L"--extract-smart", SelectionMode::SingleArchive);
DEFINE_COMMAND(SmartEachCommand, "9D4E2B7A-3C18-4F65-8B21-6E0A4C7D9F12", L"각각 알아서 풀기", L"--extract-smart-each", SelectionMode::MultipleArchives);
DEFINE_COMMAND(HereCommand, "73984C1E-398E-4184-9F86-16BBCDF067B5", L"여기에 풀기", L"--extract-here", SelectionMode::SingleArchive);
DEFINE_COMMAND(ToCommand, "B987CEF9-F798-46C8-860F-39440CF47998", L"폴더를 선택하여 풀기…", L"--extract-to", SelectionMode::SingleArchive);

BOOL WINAPI DllMain(HINSTANCE module, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH) moduleHandle = module;
    return TRUE;
}
STDAPI DllGetClassObject(REFCLSID clsid, REFIID iid, void** object)
{
    return Module<InProc>::GetModule().GetClassObject(clsid, iid, object);
}
STDAPI DllCanUnloadNow()
{
    return Module<InProc>::GetModule().GetObjectCount() == 0 ? S_OK : S_FALSE;
}

