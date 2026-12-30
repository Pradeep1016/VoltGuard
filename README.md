<p align="center">
  <img src="assets/logo.svg" alt="VoltGuard" width="112" height="112" />
</p>

<h1 align="center">VoltGuard</h1>

<p align="center">
  A lightweight Windows 10/11 utility that extends laptop battery life without slowing down what you are actively using.
</p>

---

## Download

You only need **one file**:

**[Download VoltGuard.exe (Windows 10 / 11)](https://github.com/Pradeep1016/VoltGuard/raw/main/VoltGuard.exe)**

*(No installer, no Python, no extra downloads required. File size is ~210 KB.)*

### How to run
1. Click the link above to download **`VoltGuard.exe`**.
2. Double-click **`VoltGuard.exe`** from your Downloads folder.
3. Done — it runs right away and minimizes to the small shield icon near your clock when you close the window.

> **Note:** Because VoltGuard is a free, unsigned app, Windows may show *"Windows protected your PC"* the first time you open it. Click **More info**, then **Run anyway**.

### To start automatically with Windows
Open VoltGuard, go to **Settings**, and turn on **Start with Windows**.

### To remove it
Open VoltGuard, click **Exit & Restore** in Settings (this restores your original Windows settings), then delete `VoltGuard.exe`.

---

## Modes

| Mode | What it does |
| :--- | :--- |
| **Normal** | Restores your original Windows power, display, animation, and transparency settings. |
| **Balanced Eco** | Turns off CPU boost spikes on battery, caps CPU at 78%, enables Windows Best Power Efficiency, drops high-refresh displays to 60 Hz, sets NVMe/Wi-Fi/PCIe power saving, and shifts idle background apps to EcoQoS + ignores high-frequency background timer ticks. |
| **Deep Saver** | Adds Windows Energy Saver, 55% CPU cap, auto-scaled MHz ceiling (~74% of base clock), 75% core parking, deeper C-state thresholds, rocket frequency drop, shorter disk idle, lower brightness, transparency & animations off, and `BelowNormal` priority for idle background apps. |
| **Ultra Saver** | Maximum battery survival: 35% CPU cap, floor MHz ceiling (~55% of base clock), 50% core parking, 20s disk idle, minimal brightness, strict EcoQoS + `Idle` background priority. |

All changes apply **only while on battery** and are universal across Intel, AMD, and ARM Windows 10/11 laptops (no vendor-specific drivers required). Plugged-in (AC) power settings are never modified.

Check the **Health** tab after using each mode briefly to see the real measured average wattage per mode on your laptop.

---

## Won't interrupt active work

- The window you are currently working in is never throttled.
- Calls, audio/video playback, fullscreen apps, and presentations automatically pause dimming or refresh-rate switching.
- System services, antivirus, terminals, IDEs, compilers, Zoom, Teams, Discord, OBS, Spotify, VLC, Docker, and cloud sync tools are excluded automatically.
- Nothing is killed or suspended — EcoQoS only moves idle background apps to efficiency cores.
- You can manually protect any app from the **Apps Guard** tab.

---

## Build from source

Requires only the built-in Windows .NET Framework 4 compiler (`csc.exe`):

```bat
build.bat
```

## Notes on battery health

VoltGuard shows live power draw, battery wear, cycle count (when supported by your laptop), and a button to open the official Windows battery report (`powercfg /batteryreport`). It also gives optional reminders at 20% and 80%. Stopping a laptop from charging past 80% requires your laptop maker's firmware utility (Lenovo Vantage, MyASUS, Dell Power Manager, or HP BIOS).

## License

[MIT](LICENSE)
