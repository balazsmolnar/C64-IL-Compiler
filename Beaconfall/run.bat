@echo off
rem Compiles Beaconfall to 6502 asm, assembles prg\beaconfall.prg and starts it
rem in VICE. cd /d anchors to this script's own directory (see
rem Catacombs\run.bat).
cd /d "%~dp0"
call "%~dp0..\tools\compile-and-assemble.bat" ".\bin\debug\beaconfall.dll" "..\asm\beaconfall" "..\asm\beaconfall.asm" "..\prg" "beaconfall" --run
