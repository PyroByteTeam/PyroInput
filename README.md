<div align="center">

<img src="src/PyroInput/Assets/logo.png" width="96" alt="PyroInput logo">

# PyroInput

Turns every Steam Controller into its own Xbox controller

[![.NET 10](https://img.shields.io/badge/.NET-10-1f1f1f?style=flat-square)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/platform-Windows-1f1f1f?style=flat-square)](#)

<img src=".github/assets/screenshot.png" alt="PyroInput main window showing a connected Steam Controller with live input">

</div>

## About

A small Windows app that reads Steam Controllers directly and plugs in a separate, temporary virtual
Xbox controller for each one, so games that only understand XInput just work. Close the app (or turn
emulation off) and the virtual controller is gone again.

**Features:** Original (2015) and 2026 Steam Controllers · USB, Bluetooth and wireless receivers ·
Several controllers at once, each with its own profile · Button, stick, trackpad and trigger remapping ·
Sensitivity tuning with live response curves (deadzones, outer limit, curve, hair triggers) ·
Rumble forwarding · Tray mode with quick controls

> [!NOTE]
> Virtual controllers are created through the [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases/latest) driver. Setup installs it for you (and can remove it again on uninstall); if it goes missing later, PyroInput can reinstall it.
> If Steam is running with Steam Input enabled for the controller, disable it so games don't receive every press twice.

## Building from source

Requires Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
dotnet run --project src/PyroInput
```

Release packages (installer + portable zip) are built with `./build.ps1` (PowerShell 7) into `artifacts/`.

## AI usage

Large parts of the code were written with Claude (Opus 5.5) for speeding up the process, alongside hand-written code.
Every change is reviewed, nothing is pushed blindly, tested and edited by the PyroByte team (mainly LynxarA) before merging.

## License

Made by the PyroByte team.

PyroInput is not an official Valve or Microsoft product and is not approved by or associated with
Valve or Microsoft. Steam and Xbox are trademarks of their respective owners.
