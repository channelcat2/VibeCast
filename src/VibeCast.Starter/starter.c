/* The VibeCast.exe beside the "current" folder. Opens the VibeCast that is installed in there, with the same arguments. */
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <strsafe.h>

#define LONGEST 32768

static WCHAR folder[LONGEST], program[LONGEST], line[LONGEST];

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE before, PWSTR arguments, int show)
{
    STARTUPINFOW about = { sizeof about };
    PROCESS_INFORMATION made = { 0 };
    WCHAR *end;
    DWORD length = GetModuleFileNameW(NULL, folder, LONGEST);
    BOOL started = FALSE;
    (void)instance; (void)before;

    if (length > 0 && length < LONGEST && (end = wcsrchr(folder, L'\\')) != NULL)
    {
        *end = 0;
        if (SUCCEEDED(StringCchCatW(folder, LONGEST, L"\\current"))
            && SUCCEEDED(StringCchPrintfW(program, LONGEST, L"%s\\VibeCast.exe", folder))
            && SUCCEEDED(StringCchPrintfW(line, LONGEST, *arguments ? L"\"%s\" %s" : L"\"%s\"", program, arguments)))
        {
            int tries;
            about.dwFlags = STARTF_USESHOWWINDOW;
            about.wShowWindow = (WORD)show;
            /* An update takes the folder away for a moment. */
            for (tries = 0; tries < 60 && GetFileAttributesW(program) == INVALID_FILE_ATTRIBUTES; tries++) Sleep(250);
            started = CreateProcessW(program, line, NULL, NULL, FALSE, 0, NULL, folder, &about, &made);
        }
    }
    if (!started)
    {
        MessageBoxW(NULL, L"VibeCast can't be opened because some of its files are missing. Install it again to fix this. Your settings are kept.", L"VibeCast", MB_OK | MB_ICONERROR);
        return 1;
    }
    AllowSetForegroundWindow(made.dwProcessId);
    CloseHandle(made.hThread);
    CloseHandle(made.hProcess);
    return 0;
}
