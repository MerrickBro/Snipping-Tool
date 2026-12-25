# Snipping-Tool

- `app/`: .NET Framework 4.8 WinForms program, so nothing extra to install. `Program.cs` tray app and flow, `Hotkey.cs` keyboard hook on its own thread, `SnipScreen.cs` the frozen screen and modes, `Thumb.cs` corner thumbnail, `Editor.cs` marks and saving, `SettingsWindow.cs`, `Store.cs` settings, files and clipboard, `Look.cs` colors, font and buttons, `Native.cs` every other Windows call.
- Explorer owns Win+Shift+S, so `RegisterHotKey` fails; the low-level hook swallows S and taps an unassigned key so the Start menu stays shut. Keep the hook callback short.
- The process is per-monitor DPI aware with `AutoScaleMode.None`: sizes are pixels times `Native.Scale`.
- `Startup.cs`: HKCU Run value, or a highest-privileges task for WORK OVER ADMIN PROGRAMS. A normal start then hands over to the task. An admin copy downloads updates into the install folder, never a user-writable one.
- `Updater.cs`: checks the GitHub releases, compares the installer's SHA-256 with the one GitHub lists and runs it with `/UPDATED=1`. The installer makes a highest-privileges task that runs `--update`, so updates need no admin question; that copy fetches the release itself and takes nothing from the caller. The installer restarts the app through explorer.exe so it is not left running as admin. The repository is public, so keep personal files and paths out of it.
- `tests/windows.ps1` installs and drives the app with real key and mouse input on the CI runner. Pull requests push screenshots to the `shots` branch; look at them before merging.
- `VERSION` is major.minor; the patch is the commit count since it changed. A push to `main` publishes a release.
- Section headers `// --== NAME ==--`, one-line `// -= What it does =-` above functions, no other comments. UI text is upper case.
