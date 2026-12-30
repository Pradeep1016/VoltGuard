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
| **Normal** | Restores your original Windows power, display, and transparency settings. |
| **Balanced Eco** | Turns off CPU boost spikes on battery, caps CPU at 78%, drops high-refresh displays to 60 Hz, and shifts idle background apps to efficiency cores. |
| **Deep Saver** | Caps CPU at 58%, lowers screen brightness, turns off Windows transparency, and uses stricter idle dimming. |
| **Ultra Emergency** | Caps CPU at 40% with minimal brightness to stretch the last bit of battery. |

All changes apply **only while on battery**. Plugged-in (AC) power settings are never modified.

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
