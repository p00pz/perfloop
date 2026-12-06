<div align="center">

<img src="src/PerfLoop.App/app.ico" width="96" alt="PerfLoop">

# PerfLoop

### The free PC doctor for gamers.
**Find what's really slowing your games. Fix it safely. See the proof.**

[![Download](https://img.shields.io/github/v/release/p00pz/perfloop?label=Download&style=for-the-badge&color=6C5CE7)](https://github.com/p00pz/perfloop/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/p00pz/perfloop/total?style=for-the-badge&color=00B894)](https://github.com/p00pz/perfloop/releases)
[![License](https://img.shields.io/badge/license-MIT-blue?style=for-the-badge)](LICENSE)
![Windows 10 / 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=for-the-badge&logo=windows11&logoColor=white)

**English** · [العربية](README.ar.md)

<img src="docs/home.png" width="780" alt="PerfLoop PC doctor screen">

<sub>Preview with sample data. English and Arabic included — the language follows Windows, or pick it in Tools.</sub>

</div>

---

## Install in 10 seconds

Open **PowerShell** (press <kbd>Win</kbd>, type `powershell`, Enter) and paste:

```powershell
irm https://raw.githubusercontent.com/p00pz/perfloop/main/install.ps1 | iex
```

That's it. It downloads the latest release, **verifies its checksum**, and opens the normal installer.
Prefer clicking? **[Download PerfLoop-Setup.exe](https://github.com/p00pz/perfloop/releases/latest)** from the Releases page.
No-install version: the `PerfLoop-portable.zip` on the same page (or add `-Portable` to the script).

> The script is ~50 readable lines — [read it first](install.ps1) if you like. PerfLoop needs administrator rights (to read sensors and change Windows settings), so Windows will ask once.

## Why you'll like it

Most "PC booster" tools promise magic FPS and do nothing. PerfLoop does the opposite — it only claims what it can **measure**.

| | |
|---|---|
| 🩺 **Diagnose** | Real checks on *your* PC: monitor stuck below its refresh rate, game on the weak integrated GPU, RAM below rated speed, heavy apps eating memory, Windows on an HDD, Wi-Fi lag and packet loss. |
| 🛠️ **Fix safely** | One-click presets (*Light* · *Gaming* · *Maximum*) or switch tweaks one by one. 20 tweaks, each labelled with how much evidence backs it. |
| ↩️ **Undo everything** | Every change is journaled with its original value. Undo one, or all at once. A restore point is made first. |
| 📊 **Prove it** | Measure your real game before and after with PresentMon. If nothing changed, PerfLoop says **"no significant change"** — it never invents a gain. |
| 📈 **Live monitor** | CPU, GPU, RAM, temperatures and the programs using the most CPU — color-coded so you can read it at a glance. |

<div align="center">
<img src="docs/problems.png" width="49%" alt="What's slowing your PC down">
<img src="docs/optimize.png" width="49%" alt="Speed up games presets">
</div>

## Built on trust

- **Free and open source** — read every line, build it yourself.
- **No telemetry, no accounts, no ads, nothing uploaded.** ([Privacy](PRIVACY.md))
- **Reversible by design** — uninstalling even offers to revert your changes first.
- **Honest** — software tweaks rarely add big average FPS; the real wins are usually settings problems (refresh rate, wrong GPU, RAM speed, Wi-Fi) and steadier 1% lows. We tell you which one applies to *you*.
- Standing on great work: [WinUtil](https://github.com/ChrisTitusTech/winutil), [CapFrameX](https://github.com/CXWorld/CapFrameX) / [PresentMon](https://github.com/GameTechDev/PresentMon), [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), [Win11Debloat](https://github.com/Raphire/Win11Debloat). See [NOTICE](NOTICE.md).

## Questions

<details><summary><b>Is it safe?</b></summary>

Every change goes through a journaled engine: the original value is stored, the new value is read back from Windows to confirm it landed, and anything Windows refuses is rolled back automatically. All 20 tweaks were applied, verified and reverted on a real PC as part of testing.
</details>

<details><summary><b>Windows SmartScreen warns me.</b></summary>

The app isn't code-signed yet (certificates cost money for a free project), so SmartScreen shows "unknown publisher" on a downloaded installer. Click **More info → Run anyway**, or use the PowerShell command above — it verifies the SHA-256 checksum for you. Each release lists its checksums in `SHA256SUMS.txt`.
</details>

<details><summary><b>Which Windows / hardware is supported?</b></summary>

64-bit Windows 10 and 11. Developed and tested on a desktop (Ryzen + NVIDIA, Windows 10 22H2). Laptops, Intel CPUs and Windows 11 should work but have had less testing — [reports are very welcome](../../issues).
</details>

<details><summary><b>How do I remove it?</b></summary>

Settings → Apps → PerfLoop → Uninstall. It offers to revert every setting it changed first. Or use **Undo changes** in the app.
</details>

## For developers

```powershell
dotnet build            # .NET 8 SDK, Windows
dotnet test             # 93 tests
powershell -File installer\build.ps1   # builds release\PerfLoop-Setup-*.exe + portable zip (needs Inno Setup 6)
```

WPF / .NET 8 · `PerfLoop.Core` (diagnostics, tweak engine, catalog) · `PerfLoop.App` (UI). Headless undo: `PerfLoop.exe --revert-all`.

## Found a problem or have an idea?

[Open an issue](../../issues) — include your Windows version and what you saw. If PerfLoop helped, a ⭐ helps other gamers find it.
