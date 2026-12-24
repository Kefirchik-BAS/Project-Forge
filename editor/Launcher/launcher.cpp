#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <filesystem>
#include <string>

namespace fs = std::filesystem;

// Show early failures even if the .NET runtime cannot initialize.
static int report(const std::wstring& message, DWORD code)
{
    const auto details = message + L"\nКод: " + std::to_wstring(code)
        + L"\nРаспакуйте весь архив в отдельную папку и запустите Project Forge.exe."
          L"\nЖурнал редактора: %LOCALAPPDATA%\\ProjectForge\\Logs\\editor.log";
    MessageBoxW(nullptr, details.c_str(), L"Project Forge", MB_OK | MB_ICONERROR);
    return 1;
}

// Locate the private runtime relative to this executable, independent of the working directory.
int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR arguments, int)
{
    wchar_t path[32768]{};
    const auto size = GetModuleFileNameW(nullptr, path, 32768);
    if (!size || size >= 32768) return report(L"Не удалось определить путь запуска.", GetLastError());
    const auto folder = fs::path(path).parent_path() / L"Editor";
    const auto exe = folder / L"ProjectForge.Editor.exe";
    auto command = L"\"" + exe.wstring() + L"\" " + arguments;
    // A standalone game bundle uses a fixed manifest path and does not forward launch switches.
    if (fs::path(path).filename() == L"Game.exe") {
        const auto project = fs::path(path).parent_path() / L"Data" / L"Project.forgeproj";
        command = L"\"" + exe.wstring() + L"\" --play \"" + project.wstring() + L"\"";
    }
    STARTUPINFOW startup{};
    startup.cb = sizeof(startup);
    PROCESS_INFORMATION process{};
    if (!CreateProcessW(exe.c_str(), command.data(), nullptr, nullptr, FALSE, 0,
                        nullptr, folder.c_str(), &startup, &process))
        return report(L"Не удалось запустить Editor\\ProjectForge.Editor.exe.", GetLastError());
    CloseHandle(process.hThread);
    DWORD code = 0;
    if (WaitForSingleObject(process.hProcess, 15000) == WAIT_OBJECT_0)
        GetExitCodeProcess(process.hProcess, &code);
    CloseHandle(process.hProcess);
    return code ? report(L"Редактор завершился с ошибкой.", code) : 0;
}
