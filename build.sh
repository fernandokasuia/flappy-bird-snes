#!/bin/sh
# Linux/macOS build with Mono (mcs + mono). Pass --test to run the automated tests.
set -e
cd "$(dirname "$0")"
mcs -nologo -optimize -out:tools/fbtool.exe -r:System.Drawing.dll tools/Ops.cs tools/Assembler.cs tools/Gfx.cs tools/Sound.cs tools/Apu.cs tools/Emu.cs tools/Program.cs
mono tools/fbtool.exe build src/game.asm flappy.sfc
if [ "$1" = "--test" ]; then mono tools/fbtool.exe test flappy.sfc flappy.sym test-output; fi
