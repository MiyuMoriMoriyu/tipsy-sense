<img width="1117" height="708" alt="Screenshot 2026-12-12 070236" src="https://github.com/user-attachments/assets/7dd0a304-6f90-49d8-877b-afcc45076998" />
hooman note:
yeye wow lovense addon for drunken goddess reflux wow no way, im not using this, i dont even hav a lovense. just thought itd be funni. lowk ashamed of myself

# Tipsy Sense

A mod for **Drunken Goddess Reflux**. For adults (18+).

Every drink you take in a duel makes your Bluetooth toy react. The stronger the drink, the stronger and longer it plays. The Goddess drinking does nothing. It reads the game itself, not your screen, and never touches your saves.

## Download

Get **TipsySense-1.3.0.zip** from the [latest release](../../releases/latest). It holds the installer and a short guide.

Rather not run an installer? Get **TipsySense-1.3.0-manual.zip** from the same page instead. It holds the same files ready to copy into the game folder by hand, with the steps in its `README.txt`.

## What you need

- Windows 10 or 11 with Bluetooth
- Drunken Goddess Reflux on Steam
- A toy that [Buttplug](https://buttplug.io) supports (the whole Lovense range and many others)

## Install

1. Close the game.
2. Unzip the download, run **Install Tipsy Sense.exe** and press **Install**. It finds the game through Steam by itself, adds the UE4SS mod loader if the game doesn't have it yet, and makes a **Tipsy Sense** shortcut on your Desktop and in the Start menu.
3. Windows may show **"Windows protected your PC"** the first time, because the installer isn't paid-for signed. Press **More info**, then **Run anyway**.

Some antivirus apps flag the installer because it is new and unsigned. All of its code is in this repo. If that worries you, use the manual zip instead.

To update, run a newer installer the same way. Your toys and settings are kept.

## Use

1. Open Tipsy Sense from the shortcut, then start the game. Tipsy Sense closes by itself when the game closes.
2. Turn your toy on and keep it close. It shows up in the list on the left. If it doesn't, press **Start searching**.
3. Pick your toy to set its **Range** for each motor: the lightest and strongest it will ever go. Every drink stays inside that range.
4. **Feel** (in the sidebar) sets how strong and how long each kind of drink plays. **Try** plays a row on your toy. **Reset to default** brings back the original table.
5. **Stop** in the sidebar, or **Ctrl+Alt+P** anywhere, stops every toy right away.

Only one app can use a toy at a time. If your toy never shows up, close any other app that might be using it.

## Uninstall

Windows Settings > Apps > Installed apps > Tipsy Sense > Uninstall. It removes the mod and its shortcuts, and the mod loader too if Tipsy Sense added it and no other mods use it. Your saves are never touched.

## Problems

Press **Logs** in the sidebar. It opens the folder with `tipsysense.log`, which shows what happened.

Found a bug? Message `._miyu._` on Discord or [open an issue](../../issues), and attach `tipsysense.log` if you can.

## Building

Windows with the .NET Framework 4.8 compiler (`csc.exe`, part of Windows) and Python 3. Put these in a `downloads` folder next to `src`:

- `engine-5.0.4\intiface-engine.exe` and `intiface-engine-v5.0.4-win-x64.zip` from [Intiface Engine 5.0.4](https://github.com/buttplugio/buttplug/releases/tag/intiface-engine-5.0.4)
- `webview2-1.0.4370.26\microsoft.web.webview2.1.0.4370.26.nupkg` from [NuGet](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4370.26), with its DLLs unpacked to `webview2-1.0.4370.26\x\`
- `UE4SS_v4.0.0.zip` from [RE-UE4SS](https://github.com/UE4SS-RE/RE-UE4SS/releases)

Then run `python tools\build_release.py`. The installer zip and the manual-install zip land in `dist`.

## Credits

Questions or bugs: `._miyu._` on Discord. [MIT licence](LICENSE).

Tipsy Sense uses [Intiface Engine](https://github.com/buttplugio/buttplug) (Buttplug, BSD licence, Nonpolynomial Labs), the [Microsoft Edge WebView2 SDK](https://www.nuget.org/packages/Microsoft.Web.WebView2) (BSD licence) and [RE-UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) (MIT licence). Their licence texts are installed in the mod's `licenses` folder.

Tipsy Sense is a fan-made mod and isn't connected to the game's developers.
