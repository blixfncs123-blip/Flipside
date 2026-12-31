<img src="docs/icon.png" width="112" alt="Flipside icon">

# Flipside

A glass desktop for Windows 10 and 11: a dock, a menu bar, search, a control centre, desktop widgets, live wallpapers and Mac-style window animations. Free and open source.

![Dock and search](docs/hero.png)

## Download

Pick one from the [latest release](../../releases/latest). They're the same Flipside, with the same updates.

| | |
|---|---|
| **Flipside-Setup.exe** | The installer. Puts Flipside in your Start menu, and you can uninstall it from Windows Settings. Smaller download |
| **Flipside.exe** | Just the app. Double-click it and it runs, with nothing to install |

Neither one needs an administrator.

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
| **Also needed** | Nothing. No .NET download and no admin rights |

So far it has only been tested on one gaming PC with an NVIDIA card. On an older PC or a laptop, live wallpapers will use the most power, and Retro print and Cut paper are the heaviest. You can switch their motion off, or leave them off.

[Wallpaper Engine](https://store.steampowered.com/app/431960/Wallpaper_Engine/) is optional. You only need it to pick wallpapers from your own library.

## What it does

- **Dock** with icons that grow under the mouse, live window previews and drag to reorder. Put it at the bottom, on the left or on the right. Drop one app onto another to make a folder, and give any app your own picture as its icon
- **Setups**: change the wallpaper, colours, icons, dock and widgets together in one click, and save your own
- **Styles**: eleven icon styles, eight icon shapes, and separate styles for the dock, top bar, Island, widgets, clock and font
- **The Island**: a small pill at the top that comes out for music, volume, timers and devices that connect, like AirPods. Rest the mouse on it to open it. Lyrics are there too if you turn them on
- **Desktop lyrics**: the song you're playing, written big across your wallpaper and behind your windows, in five styles. Off until you turn them on
- **Lock screen**: a big clock over your wallpaper when you've been away. Windows still asks for your password. Off until you turn it on
- **Desktop widgets**: a glass clock, calendar, PC stats, now playing, focus timer, world clocks, a photo or one you make yourself. They lie on your wallpaper, behind your windows. They stay locked in place until you right-click one and choose **Edit widgets**
- **Hot corners**: push the mouse into a corner of the screen and hold it there to open search, show the desktop, lock the PC and more. Off until you set one in Settings > Desktop & Dock, where "Show me" teaches you how
- **Search**: tap the Windows key (or Alt+Space), type, press Enter. Finds apps, settings, files, clipboard history and does web searches. Type "timer 10" to start a timer. If [Everything](https://www.voidtools.com) is running, it finds your files with that
- **Updates**: Flipside tells you when a new version is out, and one click installs it
- **AI chat** (optional): ask the Claude app, ChatGPT, Gemini, Muse or a model on your own PC from the top bar. You bring your own account or key
- **Control centre**: Bluetooth, Wi-Fi, volume, brightness, media, light and dark mode, and **Keep Awake**, a cup you click to stop your PC sleeping. Press **Edit Controls** to drag the tiles where you want them
- **Window buttons** in red, yellow and green on other apps' windows, and on Windows 11 you can pick square, slightly round or round corners for all of them
- **Window animations**: windows grow out of the dock and pour back into it
- **Live wallpapers**: twenty built in, eight of them move to your music, or loop your own videos. If you have Wallpaper Engine, pick from your library there too
- **Menus for building tools**: Roblox Studio, Unity, Blender and VS Code get their own menu in the top bar
- **80 languages**: pick one in Settings, under General. Native speakers haven't checked them yet, so tell me if something reads wrong

![The Island and desktop widgets](docs/new.png)

![Control centre and window previews](docs/more.png)

![Twelve of the built-in live wallpapers](docs/wallpapers.png)

The first time it opens, a welcome screen lets you pick the layout and shows you how it all works. After an update it shows you what's new instead. Every part can be switched off in Flipside's settings (circle at the top left, then **Settings**).

## Good to know

- The dock and top bar appear on **every monitor**, or just the main one if you prefer. The Island, widgets and window animations are on your main screen.
- Live wallpapers play without sound on every screen, and pause when a window or game covers the screen. They never change the wallpaper set in Windows.
- Some apps draw their own window buttons and keep them.
- Flipside doesn't load anything into other programs, and it hides for full-screen games. It hasn't been tested with every game or anti-cheat, so quit it first if you're worried.
- It hides the Windows taskbar while it runs and puts it back when it closes, even after a crash.
- Settings and a small log are kept in `%LOCALAPPDATA%\Flipside`. Web searches just open in your browser. Once a day it asks GitHub which version is newest. That sends nothing about you, and you can switch it off in Settings, under About.
- If you turn on lyrics, the song's name, artist and length are sent to [lrclib.net](https://lrclib.net) to find them. They're off until you do.
- The setup asks if you allow user tracking. Nothing is sent until you answer, or if you say no. If you say yes, Flipside tells me every ten minutes that one more copy is running: a random code that changes each time it starts, and its version. That's how I know how many people use it. It doesn't say who you are, your internet address isn't saved, and you can change your mind in Settings, under About (**Count me**).
- If you send a complaint from Settings, under About, I get the words you write, your Flipside version and your Windows version. Nothing else is saved. If you use the AI chat, your messages go to the AI you picked, under its own terms. Ollama runs on your own PC. API keys are stored locked with your Windows account.

## Join the Discord

Get help, hear about new versions and show off your desktop: [discord.gg/2x5TB3NrA6](https://discord.gg/2x5TB3NrA6)

## Remove it

**If you used the installer:** open Windows Settings, then Apps, find Flipside and choose **Uninstall**. It asks if you want your Flipside settings deleted too.

**If you have just the app:** turn off "Open at login" in its settings if you switched it on, quit Flipside, then delete `Flipside.exe` and the `%LOCALAPPDATA%\Flipside` folder.

## Build it yourself

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download), and [Inno Setup 6](https://jrsoftware.org/isinfo.php) if you want the installer too. Then run:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The finished program is `dist\Flipside.exe`, and the installer is `dist\Flipside-Setup.exe`.

## Licence

[MIT](LICENSE). It uses open-source parts listed in [THIRD-PARTY.md](THIRD-PARTY.md). Flipside isn't connected to Microsoft or Apple; other apps' names and icons belong to their owners.
