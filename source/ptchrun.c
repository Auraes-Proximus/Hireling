/* 32-bit helper: loads the game's patchclient.dll (32-bit only) and calls its
   rundll32-style Patch entry point so the launcher can read its console output.
   Usage: ptchrun.exe <path\to\patchclient.dll> "<arguments for Patch>"
   (Named without "patch" so Windows doesn't auto-prompt for admin.) */
#include <stdio.h>
#include <string.h>
#include <windows.h>

typedef void (CALLBACK *PatchFn)(HWND, HINSTANCE, LPSTR, int);

int main(int argc, char *argv[]) {
    if (argc != 3) {
        fprintf(stderr, "usage: ptchrun <patchclient.dll> \"<args>\"\n");
        return 2;
    }
    setvbuf(stdout, NULL, _IONBF, 0);

    /* Let the DLL find its neighbours (e.g. TTEPatchClient.dll) in the game folder. */
    char dir[MAX_PATH];
    strncpy(dir, argv[1], MAX_PATH - 1);
    dir[MAX_PATH - 1] = 0;
    char *slash = strrchr(dir, '\\');
    if (slash) { *slash = 0; SetDllDirectoryA(dir); }

    HMODULE lib = LoadLibraryA(argv[1]);
    if (!lib) { fprintf(stderr, "could not load %s (error %lu)\n", argv[1], GetLastError()); return 3; }
    PatchFn patch = (PatchFn)GetProcAddress(lib, "Patch");
    if (!patch) { fprintf(stderr, "no Patch function in %s\n", argv[1]); FreeLibrary(lib); return 4; }

    patch(NULL, NULL, argv[2], SW_HIDE);
    fflush(stdout);
    FreeLibrary(lib);
    return 0;
}
