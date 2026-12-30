#!/bin/sh
# Rebuilds ptchrun.exe from ptchrun.c. Needs the 32-bit MinGW compiler (Ubuntu: apt install gcc-mingw-w64-i686).
# The same compiler version gives a byte-for-byte identical file, so anyone can check the committed exe.
cd "$(dirname "$0")" || exit 1
i686-w64-mingw32-gcc -municode -O2 -s -Wall -Wextra -Wl,--no-insert-timestamp -o ptchrun.exe ptchrun.c && sha256sum ptchrun.exe
