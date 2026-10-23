# Builds the toolchain, then the ROM (flappy.sfc). Pass -Test to run the automated play test.
param([switch]$Test)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /optimize /out:tools\fbtool.exe /r:System.Drawing.dll tools\Ops.cs tools\Assembler.cs tools\Gfx.cs tools\Sound.cs tools\Apu.cs tools\Emu.cs tools\Program.cs
if ($LASTEXITCODE -ne 0) { exit 1 }
& .\tools\fbtool.exe build src\game.asm flappy.sfc
if ($LASTEXITCODE -ne 0) { exit 1 }
if ($Test) { & .\tools\fbtool.exe test flappy.sfc flappy.sym test-output }
