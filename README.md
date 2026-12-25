<img src="docs/icon.png" width="112" alt="Flipside icon">

# Flipside

A glass desktop for Windows 10 and 11: a dock, a menu bar, search, a control centre, live wallpapers and Mac-style window animations. Free and open source.

![Dock and search](docs/hero.png)

## Download

1. Get **Flipside.exe** from the [latest release](../../releases/latest).
2. Double-click it. There is nothing to install.

Windows may say **"Windows protected your PC"**, because the app isn't signed with a paid certificate. Click **More info**, then **Run anyway**. If you'd rather not trust a download, you can [build it yourself](#build-it-yourself).

To close it, click the circle at the top left and choose **Quit Flipside**. Your normal taskbar comes straight back.

## System requirements

| | |
|---|---|
| **Windows** | Windows 11, or Windows 10 version 2004 or newer, 64-bit |
| **Processor** | 64-bit Intel or AMD. ARM PCs haven't been tested |
| **Graphics** | Any card or built-in graphics with DirectX 11 |
| **Memory** | Uses about 200 to 300 MB. 8 GB or more in the PC is recommended |
| **Storage** | About 200 MB |
| **Also needed** | Nothing. No installer, no .NET download and no admin rights |

So far it has only been tested on one gaming PC with an NVIDIA card. On an older PC or a laptop, live wallpapers will use the most power, so switch their motion off, or leave them off, if it struggles.

[Wallpaper Engine](https://store.steampowered.com/app/431960/Wallpaper_Engine/) is optional. You only need it to pick wallpapers from your own library.

## What it does

- **Dock** with icons that grow under the mouse, live window previews and drag to reorder
- **Search**: tap the Windows key (or Alt+Space), type, press Enter. Finds apps, settings, files, clipboard history and does web searches
- **Control centre**: Bluetooth, Wi-Fi, volume, brightness, media, light and dark mode, and **Keep Awake**, a cup you click to stop your PC sleeping
- **Updates**: Flipside tells you when a new version is out, and one click installs it
- **Window buttons** in red, yellow and green on other apps' windows
- **Window animations**: windows grow out of the dock and pour back into it
- **Live wallpapers**: twelve built in, with a switch to keep them still, or loop your own videos. If you have Wallpaper Engine, pick from your library there too
- **Icon styles**: normal, dark, clear glass or tinted in your colour

![Control centre and window previews](docs/more.png)

![The twelve built-in live wallpapers](docs/wallpapers.png)

The first time it opens, a welcome screen lets you pick the layout and shows you how it all works. Every part can be switched off in Flipside's settings (circle at the top left, then **Settings**).

## Good to know

- The dock and top bar appear on **every monitor**, or just the main one if you prefer. Window animations are on your main screen.
- Live wallpapers play without sound on every screen, and pause when a window or game covers the screen. They never change the wallpaper set in Windows.
- Some apps draw their own window buttons and keep them.
- Flipside doesn't load anything into other programs, and it hides for full-screen games. It hasn't been tested with every game or anti-cheat, so quit it first if you're worried.
- It hides the Windows taskbar while it runs and puts it back when it closes, even after a crash.
- Settings and a small log are kept in `%LOCALAPPDATA%\Flipside`. Web searches just open in your browser. Once a day it asks GitHub which version is newest. That sends nothing about you, and you can switch it off in Settings, under About.
- The setup asks if you allow user tracking. Nothing is sent until you answer, or if you say no. If you say yes, Flipside tells me every ten minutes that one more copy is running: a random code that changes each time it starts, and its version. That's how I know how many people use it. It doesn't say who you are, your internet address isn't saved, and you can change your mind in Settings, under About (**Count me**).
- If you send a complaint from Settings, under About, I get the words you write, your Flipside version and your Windows version. Nothing else is saved.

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
