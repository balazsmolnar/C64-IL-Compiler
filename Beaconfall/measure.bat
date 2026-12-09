@echo off
rem Same compile+assemble step as run.bat, without launching VICE: for
rem measuring the generated asm and the .prg size.
cd /d "%~dp0"
call "%~dp0..\tools\compile-and-assemble.bat" ".\bin\debug\beaconfall.dll" "..\asm\beaconfall" "..\asm\beaconfall.asm" "..\prg" "beaconfall"
