<p align="center">
  <img src="docs/assets/logo.svg" width="72" height="72" alt="QUB Essentials logo">
</p>

<h1 align="center">QUB Essentials</h1>

<p align="center">
  <strong>Drivers current. Uninstalls complete.</strong><br>
  A free, open-source Windows utility for driver updates and clean, deep uninstalls.
</p>

<p align="center">
  <a href="https://github.com/qub-official/qub-essentials/releases/latest/download/QUBEssentials.exe"><b>Download for Windows</b></a>
  &nbsp;·&nbsp;
  <a href="https://qub-official.github.io/qub-essentials/">Website</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/qub-official/qub-essentials/releases">Releases</a>
</p>

<p align="center">
  <img src="docs/assets/screen-overview.png" width="900" alt="QUB Essentials overview">
</p>

---

## Features

### Drivers · 드라이버
- Scans every device with WMI and lists **Available**, **Missing** and **Installed** drivers.
- Finds newer drivers through the official **Windows Update Agent API**, so every driver is Microsoft-signed.
- You choose which drivers to install. Optional updates are unticked by default.
- Creates a **system restore point** before installing.
- Devices without a Windows Update driver get a one-click **Search online** link for their hardware ID.

<img src="docs/assets/screen-drivers.png" width="900" alt="Driver updates">

### Uninstaller · 프로그램 제거
- Lists every installed program (machine and per-user, 32-bit and 64-bit) with search and sorting by name, size or install date.
- **Uninstall**: runs the program's own uninstaller, then (optionally) scans for leftover junk.
- **Deep uninstall**: also scans services, scheduled tasks and shortcuts, and can **force remove** programs whose uninstaller is broken.
- Every leftover is labelled **Safe** or **Review**, and nothing is deleted until you confirm.

<img src="docs/assets/screen-leftovers.png" width="900" alt="Leftovers review">

## Safety

| Safeguard | What it does |
|---|---|
| Restore points | Created before any driver installation |
| Recycle Bin | Leftover files and folders are recycled by default, not erased |
| Registry backups | Each key is exported to `%LOCALAPPDATA%\QUB Essentials\Backups\*.reg` first |
| Strict matching | Only whole-name matches. Vendor and system folders (Microsoft, Common Files, ...) are never proposed |
| Shared folders | Any folder that still contains another installed program is excluded |
| Links | Junctions and symlinks are removed as links. Their targets are never touched |
| No telemetry | No network traffic other than Windows Update itself |

## Requirements
- Windows 10 or 11, 64-bit
- .NET Framework 4.8 (built into Windows 10 1903+ and Windows 11)
- Administrator rights (needed to install drivers and remove software)

> **SmartScreen:** the release is not code-signed, so Windows may show "Windows protected your PC".
> Click **More info → Run anyway**, or build it yourself (below).

## Build from source

No SDK or Visual Studio needed. The build uses the C# compiler that ships with Windows.

```bat
git clone https://github.com/qub-official/qub-essentials
cd qub-essentials
build.bat
```

The output is `dist\QUBEssentials.exe` (a single file, about 200 KB).

| Command | Purpose |
|---|---|
| `build.bat` | Build the app |
| `build.bat snapshots` | Build and re-render the website screenshots into `docs\assets` |
| `powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1` | Regenerate `src\app.ico` and favicons |

## Project layout

```
src/
  Program.cs              entry point + screenshot renderer
  MainWindow.cs           UI logic
  Core/DriverService.cs   WMI device scan, Windows Update search/download/install, restore points
  Core/AppService.cs      installed programs, uninstaller launch
  Core/LeftoverService.cs leftover detection and safe removal
  Ui/Theme.xaml           colours, typography, controls
  Ui/MainWindow.xaml      layout
docs/                     landing page (GitHub Pages)
tools/make-icon.ps1       icon generator
```

## License

[MIT](LICENSE) © 2026 qub-official
