# Snipping-Tool

My own snipping tool to replace Windows'.

| Shortcut | Does |
| --- | --- |
| Win + Shift + S | Snip |
| Win + Shift + T | Copy the text or QR code in a snip |
| Win + Shift + C | Pick a color |
| Win + Shift + A | Snip the last area again |

## Install

Run `Snipping-Tool Installer.exe` from the [latest release](https://github.com/MerrickBro/Snipping-Tool/releases/latest). A checkbox in the installer uninstalls the Windows Snipping Tool; uninstalling this one offers it back from the Microsoft Store.

## Snip

| Key | Mode |
| --- | --- |
| 1 | Rectangle |
| 2 | Freeform |
| 3 | Window |
| 4 | Screen |
| 5 | Text |
| 6 | Color |
| 7 | All screens |
| Esc, right click | Cancel |

Snips go to the clipboard and the Windows Screenshots folder. The thumbnail has the rest:

| Button | Does |
| --- | --- |
| EDIT | Opens the editor |
| TEXT | Copies the text in the snip |
| PIN | Keeps the snip on top of other windows: drag to move, wheel to resize, Esc or X to close |
| FOLDER | Shows the file |
| QR | Copies what the QR code says; shows up when there is one |

Text and QR codes are read on the PC.

## Editor

| Key | Does |
| --- | --- |
| P, H, A, B | Pen, marker, arrow, box |
| T, U, C | Text, blur, crop |
| Ctrl+Z, Ctrl+Y | Undo, redo |
| Ctrl+C | Copy |
| Ctrl+S, Ctrl+Shift+S | Save, save as |

## Settings

Right-click the tray icon. While a program running as admin is in front, Windows hides the shortcut from normal programs; WORK OVER ADMIN PROGRAMS fixes that.

## Updates

The app looks for a new [release](https://github.com/MerrickBro/Snipping-Tool/releases) every 3 hours and installs it while nothing is open. With UPDATE AUTOMATICALLY off it only tells you, and UPDATE in the tray menu or settings installs it.

## Build

    dotnet build app/Snipping-Tool.csproj -c Release -o out
    listener\build.cmd 1.2.0 out

The second line needs the Visual Studio C++ tools.

The workflow builds the installer, tests it on Windows and publishes a release from `main`.
