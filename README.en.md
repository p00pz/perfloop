<div align="center">

<img src="src/PerfLoop.App/app.ico" width="96" alt="PerfLoop">

# PerfLoop

### Improve your game performance on Windows — free.
**Check your PC, find the real opportunities, apply them safely, and confirm the result with numbers.**

[![Download](https://img.shields.io/github/v/release/p00pz/perfloop?label=Download&style=for-the-badge&color=6C5CE7)](https://github.com/p00pz/perfloop/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/p00pz/perfloop/total?style=for-the-badge&color=00B894)](https://github.com/p00pz/perfloop/releases)
[![License](https://img.shields.io/badge/license-MIT-blue?style=for-the-badge)](LICENSE)
![Windows 10 / 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=for-the-badge&logo=windows11&logoColor=white)

[العربية](README.md) · **English**

<img src="docs/en-home.png" width="780" alt="PerfLoop performance check screen">

<sub>Preview with sample data. Arabic and English included — the language follows Windows, or pick it in Tools.</sub>

</div>

---

## Install in 10 seconds

Open **PowerShell** (press <kbd>Win</kbd>, type `powershell`, Enter) and paste:

```powershell
irm https://raw.githubusercontent.com/p00pz/perfloop/main/install.ps1 | iex
```

That's it. It downloads the latest release, **verifies its checksum**, and opens the normal installer.
Prefer clicking? **[Download PerfLoop-Setup.exe](https://github.com/p00pz/perfloop/releases/latest)** from the Releases page.
No-install version: `PerfLoop-portable.zip` on the same page.

> The script is ~50 readable lines — [read it first](install.ps1) if you like. PerfLoop needs administrator rights (to read sensors and change Windows settings), so Windows will ask once.

## Why you'll like it

PerfLoop is built on one principle: **it only promises what it can measure.** It checks your PC, shows where the real opportunities are, and proves the difference with numbers.

| | |
|---|---|
| 🔍 **Check** | Real checks on *your* PC: monitor refresh rate, which GPU your game runs on, RAM speed, memory use, system-drive type and connection stability. |
| 🛠️ **Improve safely** | One-click presets (*Light* · *Gaming* · *Maximum*) or switch tweaks one by one. 20 tweaks, each labelled with how much evidence backs it. |
| ↩️ **Undo everything** | Every change is journaled with its original value. Undo one, or all at once. A restore point is made first. |
| 📊 **Prove it** | Measure your real game before and after with PresentMon. If nothing changed, PerfLoop says **"no significant change"** — it never invents a gain. |
| 📈 **Live monitor** | CPU, GPU, RAM, temperatures and the programs using the most CPU — color-coded so you can read it at a glance. |

<div align="center">
<img src="docs/en-problems.png" width="49%" alt="Opportunities to improve your PC">
<img src="docs/en-optimize.png" width="49%" alt="Speed up games presets">
</div>

## Improvements you can trust

- **Free and open source** — read every line, build it yourself.
- **No telemetry, no accounts, no ads, nothing uploaded.** ([Privacy](PRIVACY.md))
- **Reversible by design** — uninstalling even offers to revert your changes first.
- **Clear** — software tweaks rarely add big average FPS; the real gains usually come from the right settings (refresh rate, GPU choice, RAM speed, connection) and steadier 1% lows. We show which one applies to *you*.

## Questions

<details><summary><b>Is it safe?</b></summary>

Every change goes through a journaled engine: the original value is stored, the new value is read back from Windows to confirm it landed, and anything Windows refuses is rolled back automatically. All 20 tweaks were applied, verified and reverted on a real PC as part of testing.

Two things in **Tools** cannot be undone, and PerfLoop asks before doing them: deleting old temporary files, and removing Windows' pre-installed promo apps (you can reinstall those from the Microsoft Store).
</details>

<details><summary><b>A note about the SmartScreen message</b></summary>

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
dotnet test             # 104 tests
powershell -File installer\build.ps1   # builds release\PerfLoop-Setup-*.exe + portable zip (needs Inno Setup 6)
```

WPF / .NET 8 · `PerfLoop.Core` (diagnostics, tweak engine, catalog) · `PerfLoop.App` (UI). Headless undo: `PerfLoop.exe --revert-all`. Licenses: [NOTICE](NOTICE.md).

## Have feedback or an idea?

[Open an issue](../../issues) — include your Windows version and what you saw. If PerfLoop helped, a ⭐ helps other gamers find it.
