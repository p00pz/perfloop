# Privacy

PerfLoop has **no telemetry, no accounts and no analytics**. It does not upload anything.

Network use, all user-triggered:
- **Network check** (Monitor page): sends 20 ICMP pings to your router and to 1.1.1.1 (Cloudflare). Nothing else.
- **Enable reading** (Tools page): runs `winget install namazso.PawnIO` after you confirm.

Local data: `%ProgramData%\PerfLoop\journal.json` (the undo journal of every setting changed) and `perfloop.log`.
Both stay on your PC. The uninstaller first offers to revert your changes and removes this folder once that revert has succeeded. If you decline it, or the revert fails, the folder is kept so the journal can still undo your changes later; delete `%ProgramData%\PerfLoop` yourself if you do not want it.
