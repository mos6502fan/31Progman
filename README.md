# ReProgman — Remember Progman?

A clone of the original Windows 3.1 **Program Manager** (`progman.exe`), written for everyone who misses it. It is built on top of the original Windows 3.1 applications and runs them on modern systems through **otvdm** (the 16-bit Windows binary translator).

<img src="docs/assets/screenshot-en.png">

Working apps (otvdmw used)

<img src="docs/assets/app.png">

Have games:

<img src="docs/assets/solitare.png">

## What's inside

- **ReProgman** — the Program Manager clone itself (Avalonia, .NET 10, NativeAOT).
- **otvdm / otvdmw** — the 16-bit Windows binary translator used to run the original Windows 3.1 executables on 64-bit Windows.  
  → [otya128/winevdm on GitHub](https://github.com/otya128/winevdm) 
- **Windows 3.1 applications** — the original `*.EXE` files extracted from Windows 3.1, grouped into categories:
  - `Accessories` — Calculator, Calendar, Cardfile, Character Map, Clipboard Viewer, Clock, Media Player, Notepad, Object Packager, Paintbrush, Recorder, Sound Recorder, Terminal, Write
  - `Games` — Solitaire, Minesweeper
  - `System` — Control Panel, Program Manager, File Manager, Task Manager, WinHelp, Registry Editor, Sysedit, Dr. Watson, Print Manager, WinPopup, PIF Editor, etc.
  - `Drivers` — system modules and drivers (`GDI.EXE`, `USER.EXE`, `KRNL386.EXE`, `DOSX.EXE`, `EMM386.EXE`, `SMARTDRV.EXE`, etc.)
  - `Network` — `NWPOPUP.EXE`
- **Wallpaper** — a small WinForms helper that keeps the Windows 3.1 wallpaper behind the ReProgman window.

The default groups and icons added during Windows 3.1 Setup are documented in Microsoft KB Q84773 .

## Original Windows 3.1 resources

Microsoft no longer distributes Windows 3.1 officially . The original installation images and applications are preserved by the community:

- **Internet Archive — The Windows Collection**: multiple Windows 3.1 versions (Retail, OEM, Beta, Windows for Workgroups)  
  → https://archive.org/details/the-windows-collection 
- **Internet Archive — Windows 3.1 ISO**: a tested Windows 3.1 ISO image  
  → https://archive.org/details/windows-3.1-iso 
- **WinWorld — Windows 3.1 (Retail) (3.5-1.44mb)**: retail floppy disk images  
  → https://winworldpc.com/product/windows-3/31 
- **WinWorld — Windows 3.1 (IBM OEM)**: IBM OEM floppy disk images  
  → https://winworldpc.com/product/windows-3/31 

## Requirements
- Windows 11 (x64, Arm)
- macOS (Apple Silicon)

  WARNING! Wallpaper doesn't works on macOS

## Build & Debug

Building and running needs the .NET SDK 10.0+.

```bash
dotnet run --project src/ReProgman
```

## License

MIT License
