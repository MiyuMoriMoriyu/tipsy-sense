Tipsy Sense 1.3.0 (manual install)
A mod for Drunken Goddess Reflux. For adults (18+).

Every drink you take in a duel makes your Bluetooth toy react. The stronger the drink, the stronger and longer it plays. The Goddess drinking does nothing. It reads the game itself, not your screen, and never touches your saves.

This is the same mod as "Install Tipsy Sense.exe", without the installer. You copy two folders by hand.

WHAT YOU NEED
- Windows 10 or 11 with Bluetooth
- Drunken Goddess Reflux on Steam
- A toy that Buttplug supports (the whole Lovense range and many others)
- Microsoft Edge WebView2 Runtime (already part of Windows 11 and most Windows 10 PCs)

FIND THE GAME FOLDER
In Steam, right-click Drunken Goddess Reflux > Manage > Browse local files. Then open:
PUKEY_GODDESS_SHOT_TRICK > Binaries > Win64
That Win64 folder (the one with PUKEY_GODDESS_SHOT_TRICK-Win64-Shipping.exe in it) is the game folder below.

INSTALL
1. Close the game.
2. UE4SS mod loader: if the game folder already has a "ue4ss" folder, skip this step. Otherwise copy everything inside "Step 1 - UE4SS" (dwmapi.dll and the ue4ss folder) into the game folder.
3. Copy the "TipsySense" folder from "Step 2 - Mod" into the game folder's ue4ss > Mods folder.
   (Older UE4SS setups have the Mods folder straight in the game folder, with no ue4ss folder. Put it there instead.)
4. Make a shortcut: open ue4ss > Mods > TipsySense > bin, right-click TipsySense.exe > Show more options > Send to > Desktop (create shortcut).

The finished layout looks like this:
Win64\dwmapi.dll
Win64\ue4ss\UE4SS.dll
Win64\ue4ss\Mods\TipsySense\enabled.txt
Win64\ue4ss\Mods\TipsySense\Scripts\main.lua
Win64\ue4ss\Mods\TipsySense\bin\TipsySense.exe

To update, close the game and Tipsy Sense, delete the old TipsySense folder in Mods and copy in the new one. Your toys and settings are kept (they live in %APPDATA%\TipsySense).

USE
1. Open Tipsy Sense from the shortcut, then start the game. Tipsy Sense closes by itself when the game closes.
2. Turn your toy on and keep it close. It shows up in the list on the left. If it doesn't, press Start searching.
3. Pick your toy to set its Range for each motor: the lightest and strongest it will ever go. Every drink stays inside that range.
4. Feel (in the sidebar) sets how strong and how long each kind of drink plays. Try plays a row on your toy. Reset to default brings back the original table.
5. Stop in the sidebar, or Ctrl+Alt+P anywhere, stops every toy right away.

Only one app can use a toy at a time. If your toy never shows up, close any other app that might be using it.

UNINSTALL
1. Delete the TipsySense folder in ue4ss > Mods, and your shortcut.
2. To remove your toy and feel settings too, delete the %APPDATA%\TipsySense folder.
3. To remove the mod loader as well (only if no other mods use it), delete dwmapi.dll and the ue4ss folder from the game folder.
Your saves are never touched.

PROBLEMS
Press Logs in the sidebar. It opens the folder with tipsysense.log, which shows what happened.
Nothing happens in game? Check that the TipsySense folder sits right inside Mods (Mods\TipsySense\enabled.txt, not Mods\TipsySense\TipsySense\enabled.txt).
Found a bug? Message ._miyu._ on Discord, and attach tipsysense.log if you can.

CREDITS
Questions or bugs: ._miyu._ on Discord. MIT licence.
Tipsy Sense uses Intiface Engine (Buttplug, BSD licence, Nonpolynomial Labs), the Microsoft Edge WebView2 SDK (BSD licence) and RE-UE4SS (MIT licence). Their licence texts are in the mod's "licenses" folder.
Tipsy Sense is a fan-made mod and isn't connected to the game's developers.
