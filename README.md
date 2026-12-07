# iPad Audio Bridge

Hear audio from **both your Windows PC and your iPad (or phone) at the same time** through a single pair of wired earbuds or headphones plugged into your laptop.

Built using Windows 10/11's native **Bluetooth A2DP Sink** (`Windows.Media.Audio.AudioPlaybackConnection`) — no app is needed on your iPad, and it works with **all** iPad audio (YouTube, Spotify, games, videos, calls, etc.).

## Features
- **Zero iPad setup** — Pairs like a regular Bluetooth speaker; no companion app required on iPadOS/iOS/Android.
- **Seamless audio mixing** — Windows automatically mixes your iPad audio with your laptop audio into your wired earbuds.
- **Auto-reconnect** — Remembers your last device and reconnects automatically when it wakes up.
- **System tray mode** — Minimizes to the tray so audio keeps streaming cleanly in the background.
- **Start with Windows** — Optional auto-start minimized in the tray.
- **Independent volume control** — Use your iPad's volume buttons or Windows Volume Mixer to balance laptop vs. iPad audio.
- **Tiny & standalone** — Single ~47 KB `.exe` compiled with Windows' built-in `.NET` compiler (no external dependencies or SDKs required).

## Requirements
- Windows 10 (version 2004 or newer) or Windows 11
- A PC/laptop with Bluetooth
- Any Bluetooth audio source device (iPad, iPhone, Android, etc.)

## Quick Start
1. Plug your wired earbuds/headphones into your Windows laptop.
2. Pair your iPad with your laptop via **Windows Settings → Bluetooth & devices → Add device → Bluetooth**.
3. Run `dist\iPadAudioBridge.exe` (or build from source below).
4. Select your iPad and click **Connect Audio**.

## Build from Source
No Visual Studio or external SDK downloads required — builds using Windows' built-in C# compiler (`csc.exe`):

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

The compiled executable will be created at `dist\iPadAudioBridge.exe`.
