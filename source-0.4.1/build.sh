#!/bin/sh
set -eu
cd "$(dirname "$0")"
# GNU ld writes import libraries for DEF-only stubs but returns an error for the absent DLL exports.
rm -f u.a src/k.a
ld -mi386pep -shared u.def -o u.dll --out-implib u.a 2>user32.log || test -s u.a
cd src
python3 make.py
