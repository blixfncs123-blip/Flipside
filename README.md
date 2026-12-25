<img src="docs/icon.png" width="112" alt="Flipside icon">

# Flipside

A glass desktop for Windows 11: a dock, a menu bar, search, a control centre, live wallpapers and Mac-style window animations. Free and open source.

![Dock and search](docs/hero.png)

## Download

1. Get **Flipside.exe** from the [latest release](../../releases/latest).
2. Double-click it. There is nothing to install.

Windows may say **"Windows protected your PC"**, because the app isn't signed with a paid certificate. Click **More info**, then **Run anyway**. If you'd rather not trust a download, you can [build it yourself](#build-it-yourself).

### Try the 1.01 beta

Want the new wallpapers early? Get [Flipside 1.01 beta](../../releases/tag/v1.01-beta). It's unfinished, so expect a bug or two. Version 1.0 stays the steady one.

- **Twelve live wallpapers**, eleven of them new, and a switch to keep them still
- **Smoother dock**, and app icons that fill their tiles
- **Every monitor**: the dock and top bar can appear on all your screens
- **Updates itself**: it tells you when a new version is out, and one click installs it
- **Less memory**, and your apps open with every icon already loaded

![The twelve live wallpapers in 1.01 beta](docs/wallpapers.png)

To close it, click the circle at the top left and choose **Quit Flipside**. Your normal taskbar comes straight back.

## System requirements

| | |
|---|---|
| **Windows** | Windows 11, 64-bit. Windows 10 isn't supported |
| **Processor** | 64-bit Intel or AMD. ARM PCs haven't been tested |
| **Graphics** | Any card or built-in graphics with DirectX 11 |
| **Memory** | Uses about 200 to 500 MB. 8 GB or more in the PC is recommended |
| **Storage** | About 100 MB, or 200 MB for the beta |
| **Also needed** | Nothing. No installer, no .NET download and no admin rights |

So far it has only been tested on one gaming PC with an NVIDIA card. On an older PC or a laptop, live wallpapers will use the most power, so leave them off if it struggles. In the 1.01 beta you can also switch their motion off.

[Wallpaper Engine](https://store.steampowered.com/app/431960/Wallpaper_Engine/) is optional. You only need it to pick wallpapers from your own library.

## What it does

- **Dock** with icons that grow under the mouse, live window previews and drag to reorder
- **Search**: tap the Windows key (or Alt+Space), type, press Enter. Finds apps, settings, files, clipboard history and does web searches
- **Control centre**: Bluetooth, Wi-Fi, volume, brightness, media, light and dark mode
- **Window buttons** in red, yellow and green on other apps' windows
- **Window animations**: windows grow out of the dock and pour back into it
- **Live wallpapers**: six built in (twelve in the beta), or loop your own videos. If you have Wallpaper Engine, pick from your library there too
- **Icon styles**: normal, dark, clear glass or tinted in your colour

![Control centre and window previews](docs/more.png)

Every part can be switched off in Flipside's settings (circle at the top left, then **Settings**).

## Good to know

- The dock, bar and window animations live on your **main screen**. In the 1.01 beta, the dock and bar can be on every screen.
- Live wallpapers play without sound on every screen, and pause when a window or game covers the screen. They never change the wallpaper set in Windows.
- Some apps draw their own window buttons and keep them.
- Flipside doesn't load anything into other programs, and it hides for full-screen games. It hasn't been tested with every game or anti-cheat, so quit it first if you're worried.
- It hides the Windows taskbar while it runs and puts it back when it closes, even after a crash.
- Settings and a small log are kept in `%LOCALAPPDATA%\Flipside`. Web searches just open in your browser. If you send a complaint from Settings, under About, I get the words you write, your Flipside version and your Windows version. Nothing else is saved. The beta also asks GitHub once a day which version is newest. It sends nothing about you, and you can switch it off in Settings, under About.

## Remove it

Turn off "Open at login" in its settings if you switched it on, quit Flipside, then delete `Flipside.exe` and the `%LOCALAPPDATA%\Flipside` folder.

## Build it yourself

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download), then run:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The finished program is `dist\Flipside.exe`.

## Licence

[MIT](LICENSE). It uses open-source parts listed in [THIRD-PARTY.md](THIRD-PARTY.md). Flipside isn't connected to Microsoft or Apple; other apps' names and icons belong to their owners.
