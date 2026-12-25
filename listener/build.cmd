@echo off
rem --== BUILD THE LISTENER: build.cmd 1.2.3 outdir ==--
setlocal
for /f "tokens=1-3 delims=." %%a in ("%~1") do set V=/dV1=%%a /dV2=%%b /dV3=%%c
if not exist "%~f2" mkdir "%~f2"
set OUT=%~f2
for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -property installationPath`) do set VS=%%i
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
cd /d "%~dp0"
rc /nologo %V% /dVTEXT=\"%~1\" /fo "%OUT%\listener.res" listener.rc || exit /b 1
cl /nologo /W3 /O1 /MT /D_CRT_SECURE_NO_WARNINGS /Fo"%OUT%\\" /Fe"%OUT%\Snipping-Tool.exe" listener.c "%OUT%\listener.res" user32.lib gdi32.lib shell32.lib advapi32.lib psapi.lib /link /SUBSYSTEM:WINDOWS /MANIFEST:NO || exit /b 1
del "%OUT%\listener.res" "%OUT%\listener.obj"
