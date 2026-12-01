# TickDesk

A lightweight to-do widget that lives on your Windows desktop.

TickDesk is a small window for quick notes and tasks. It stays pinned to your desktop (behind your other windows, but always visible when you look at the desktop), or on top of everything if you prefer. No installer, no account, no cloud: a single ~150 KB `.exe` and a plain Markdown file for your notes.

> The user interface is in Turkish.

## Features

- **Pinned to the desktop** – sits on the desktop layer and stays visible after *Show desktop* (Win+D); or switch to *always on top*.
- **Quick capture** – type and press Enter; paste a multi-line list to add every line as a task. Global hotkey **Ctrl+Alt+N** brings it up from anywhere.
- **Tabs** – e.g. *Work* and *Personal*; add, rename, reorder and delete your own tabs.
- **Important tasks** – star a task to keep it at the top.
- **Drag & drop** reordering.
- **Search** across all tabs (Ctrl+F), ignoring case and Turkish diacritics.
- **Completed tasks** disappear right away (with undo) and can be shown grouped by day, with the time each task was added and completed.
- **Copy what you finished** today, yesterday or this week to the clipboard – handy for daily or weekly reports.
- **Windows 11 look** – follows the system light/dark theme and accent color; rounded corners, thin scrollbar, Fluent icons.
- Remembers its position and size, never leaves the screen, snaps to edges.

## Requirements

Windows 10 or 11. TickDesk runs on the .NET Framework 4.8 that ships with Windows, so there is nothing to install.

## Getting started

1. Download `TickDesk.exe` from the [latest release](../../releases/latest), or build it yourself with `build.bat` (below).
2. Put it in a folder you can write to and double-click it.
3. Optional: *⋯ → Pencere → Windows açılınca başlat* to start it with Windows.

Windows may show a SmartScreen warning for unsigned apps the first time: *More info → Run anyway*.

## Building

Run `build.bat`. It uses the C# compiler that comes with the .NET Framework (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`), so no Visual Studio or SDK is needed. The output is `TickDesk.exe` next to the script.

The code is plain C# 5 / WinForms in `src/`:

| File | What it does |
|---|---|
| `Program.cs` | Entry point, single instance, error log |
| `TrayApp.cs` | Tray icon, main menu, global hotkey, desktop-mode watcher |
| `MainForm.cs` | The window: layout, desktop/top modes, editing, search, tabs, copy |
| `Controls.cs` | Custom-drawn header, task list, footer and input box |
| `Store.cs` | Notes file, settings, data operations |
| `Theme.cs` | Colors, fonts, light/dark theme, menu renderer |
| `Native.cs` | Win32 / DWM calls |

## Data

Everything is stored next to the exe (or in `%APPDATA%\TickDesk` if that folder is read-only):

- `notlar.md` – your tasks as a Markdown checklist (`## Tab`, `- [ ] task`, `- [x] done`). Timestamps and the star are kept in an HTML comment at the end of each line, so the file stays readable and can be edited by hand.
- `ayarlar.ini` – window position, size, mode and theme.

These files are listed in `.gitignore` so personal notes never end up in the repository.

## Keyboard shortcuts

| Keys | Action |
|---|---|
| Ctrl+Alt+N | Show TickDesk and start typing (from anywhere) |
| Enter | Add task |
| Space | Complete / reopen selected task |
| F2 or double-click | Edit task |
| Del | Delete task |
| Ctrl+Z | Undo delete / complete |
| Ctrl+I | Star / unstar |
| Alt+↑ / Alt+↓ | Move task |
| Ctrl+F | Search |
| Ctrl+T | New tab |
| Ctrl+Tab, Ctrl+1…9 | Switch tabs |

## License

[MIT](LICENSE)
