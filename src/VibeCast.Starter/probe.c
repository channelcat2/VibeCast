/* Stands in for VibeCast in build.ps1: writes down how it was started. Shows nothing. */
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
int WINAPI wWinMain(HINSTANCE a, HINSTANCE b, PWSTR arguments, int show)
{
    WCHAR folder[2048];
    FILE *file;
    (void)a; (void)b; (void)show;
    GetCurrentDirectoryW(2048, folder);
    if (_wfopen_s(&file, L"..\\seen.part", L"w, ccs=UTF-8")) return 1;
    fwprintf(file, L"%s|%s", folder, arguments);
    fclose(file);
    return !MoveFileW(L"..\\seen.part", L"..\\seen.txt");
}
