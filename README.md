# HaxVR

Build a dedicated **Fighter Cockpit** in Space Engineers 2 and explore the seated controls behind the HaxVR prototype. This repository includes the playable desktop block, the original cockpit modules, an [interactive toolbar mockup](mockups/toolbar.html) and tests for cockpit input and layout.

**The headset renderer is excluded.** The prototype uses [JakariaMods/SE2VR](https://github.com/JakariaMods/SE2VR/tree/b11d89c8376997e83e0dee18c800214122419e1d). Its upstream files and OpenVR integration remain outside this repository. The cockpit modules need a renderer and game bindings for use in a headset. There is no standalone VR plugin or PluginHub listing in this release.

## Try the cockpit

For the offline tests, install PowerShell 7 and Node.js 20 or newer. Run `./Test.ps1`. Open `mockups/toolbar.html` in a browser to try the interface.

For the desktop block, install Steam Space Engineers 2 on Windows, the matching Mod SDK and the .NET 9 SDK. This preview targets SE2 4.1.1.97. Close the game, then run the following commands from this folder.

```powershell
./Build-Mod.ps1
./Start-Mod.ps1 -CheckOnly
./Start-Mod.ps1
```

Use a spare Creative world. Open **G**, search for **HaxVR Fighter Cockpit**, place it and enter the seat. The variant references the stock fighter cockpit geometry. The SDK content alone runs in desktop mode.

## Work on HaxVR

The [cockpit source](HaxVR/HaxVR.Client/Core/Render) covers control layout, hand interactions, instruments and HUD behavior. [Test-Cockpit.ps1](Test-Cockpit.ps1) exercises a subset with stand-ins for game objects. [Test-Thumb.ps1](Test-Thumb.ps1) requires the installed game.

[Contributing](CONTRIBUTING.md) · [Report a problem](https://github.com/haxwagon/SE2-HaxVR/issues) · [MIT license](LICENSE) · [Keen helper notice](licenses/Keen-prototype.txt)

The MIT grant covers original Hax work. Game and SDK content and external dependencies retain their own terms.
