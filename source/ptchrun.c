/* 32-bit helper: loads the game's patchclient.dll (32-bit only) and calls its
   rundll32-style Patch entry point so the launcher can read its console output.
   Usage: ptchrun.exe [--log <file>] <path\to\patchclient.dll> "<arguments for Patch>"
   --log sends everything printed to a file. It's needed when Windows runs this as administrator,
   because the launcher can't read an administrator program's output directly.
   (Named without "patch" so Windows doesn't auto-prompt for admin.)
   Build: see build-ptchrun.sh */
#include <fcntl.h>
#include <io.h>
#include <stdio.h>
#include <stdlib.h>
#include <wchar.h>
#include <windows.h>

typedef void (CALLBACK *PatchFn)(HWND, HINSTANCE, LPSTR, int);

static int is_patchclient(const wchar_t *path) {
    const wchar_t *name = path, *p;
    for (p = path; *p; p++) if (*p == L'\\' || *p == L'/') name = p + 1;
    return _wcsicmp(name, L"patchclient.dll") == 0;
}

/* Points both the C library and Windows' own output handles at the file. This has to happen before
   the DLL loads, because the DLL has its own C library that picks up the Windows handles then. */
static int log_to(const wchar_t *path) {
    SECURITY_ATTRIBUTES sa = { sizeof sa, NULL, TRUE };
    HANDLE h = CreateFileW(path, FILE_APPEND_DATA | SYNCHRONIZE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                           &sa, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, NULL);
    if (h == INVALID_HANDLE_VALUE) return 0;
    int fd = _open_osfhandle((intptr_t)h, _O_APPEND | _O_TEXT);
    /* A program started without a console has no stdout/stderr yet; opening NUL gives them a real slot. */
    if (fd < 0 || !freopen("NUL", "w", stdout) || !freopen("NUL", "w", stderr)) return 0;
    if (_dup2(fd, _fileno(stdout)) != 0 || _dup2(fd, _fileno(stderr)) != 0) return 0;
    SetStdHandle(STD_OUTPUT_HANDLE, h);
    SetStdHandle(STD_ERROR_HANDLE, h);
    return 1;
}

int wmain(int argc, wchar_t *argv[]) {
    if (argc == 5 && wcscmp(argv[1], L"--log") == 0) {
        if (!log_to(argv[2])) return 6;
        argv += 2; argc -= 2;
    }
    if (argc != 3) {
        fprintf(stderr, "usage: ptchrun [--log <file>] <patchclient.dll> \"<args>\"\n");
        return 2;
    }
    setvbuf(stdout, NULL, _IONBF, 0);
    setvbuf(stderr, NULL, _IONBF, 0);
    if (!is_patchclient(argv[1])) { fprintf(stderr, "error: not patchclient.dll: %ls\n", argv[1]); return 5; }

    /* Work in the game folder and let the DLL find its neighbours (e.g. TTEPatchClient.dll) there. */
    wchar_t *dir = _wcsdup(argv[1]);
    if (!dir) return 7;
    wchar_t *slash = wcsrchr(dir, L'\\');
    if (slash) { *slash = 0; SetDllDirectoryW(dir); SetCurrentDirectoryW(dir); }
    free(dir);

    /* Patch takes plain (ANSI) text. */
    int n = WideCharToMultiByte(CP_ACP, 0, argv[2], -1, NULL, 0, NULL, NULL);
    char *args = n > 0 ? malloc(n) : NULL;
    if (!args || !WideCharToMultiByte(CP_ACP, 0, argv[2], -1, args, n, NULL, NULL)) return 7;

    HMODULE lib = LoadLibraryW(argv[1]);
    if (!lib) { fprintf(stderr, "error: could not load %ls (error %lu)\n", argv[1], GetLastError()); return 3; }
    PatchFn patch = (PatchFn)(void *)GetProcAddress(lib, "Patch");
    if (!patch) { fprintf(stderr, "error: no Patch function in %ls\n", argv[1]); FreeLibrary(lib); return 4; }

    patch(NULL, NULL, args, SW_HIDE);
    fflush(stdout);
    FreeLibrary(lib);
    free(args);
    return 0;
}
