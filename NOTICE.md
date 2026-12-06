# Third-party software in PerfLoop

PerfLoop combines ideas and components from the projects below. All are used under their own licenses.

| Component | License | What PerfLoop uses |
|---|---|---|
| WinUtil — © 2022 CT Tech Group LLC | MIT | The registry/service tweak definitions (imported by `tools/import_winutil.py` into `winutil.catalog.json`) |
| CapFrameX — © 2018-2026 DevTechProfile | MIT | Frametime metric definitions (average, P1, P0.1, low averages, stutter); the signed PresentMon build it ships |
| Win11Debloat — © Raphire | MIT | The list of pre-installed apps that are safe to remove (`appx.safe.json`, filtered), and the startup-delay setting |
| PresentMon (CX-PresentMon-2.6.1-x64.exe) — © 2017-2024 Intel Corporation | MIT | Frame capture; shipped unmodified in `Tools\`, license in `Tools\PresentMon-LICENSE.txt` |
| LibreHardwareMonitor / LibreHardwareMonitorLib 0.9.6 | MPL-2.0 | Hardware sensors. Used **unmodified** as a NuGet package. Source: https://github.com/LibreHardwareMonitor/LibreHardwareMonitor |
| System.Management, System.ServiceProcess.ServiceController — Microsoft | MIT | Hardware facts (WMI), service queries |
| Readex Pro — © 2018 The Readex Pro Project Authors (github.com/ThomasJockin/readexpro) | SIL OFL 1.1 | UI font (`Fonts\OFL-ReadexPro.txt`) |
| .NET 8 runtime — Microsoft | MIT | Bundled self-contained runtime |

Research (not code): evidence notes cite Tom's Hardware VBS/HVCI benchmarks and the valleyofdoom/PC-Tuning documentation; no code from those was copied.

PawnIO (namazso) is **not** bundled. If you choose "Enable reading" in Tools, PerfLoop asks winget to install it from its official source; it is a separate program under its own license.

## MIT License (WinUtil, CapFrameX, Microsoft components)

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## MPL-2.0 (LibreHardwareMonitorLib)
Full text: https://www.mozilla.org/MPL/2.0/ — the library is not modified; its source is available at the link above.
