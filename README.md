# Legacy Unbound Patcher

> **Retired on January 1, 2027.** You don't need this program any more: the [NMS Patcher](https://nms.eq-emulator.com) does its job now. The steps are on the
> [Legacy Unbound page](https://github.com/LegacyUnbound/legacy-unbound), with how to clear the old files if you used this one.

A small Windows program for players of **Legacy Unbound** who use [Hailstone](https://github.com/projecthailstone/hailstone-client).
It brings everything the server uses that a plain RoF2 client lacks, and keeps it up to date: spells, ability names, models, zones, sounds and maps.

**[Download LegacyUnboundPatcher.exe](https://github.com/LegacyUnbound/legacy-unbound-patcher/releases/latest/download/LegacyUnboundPatcher.exe)**

## Use

1. Put `LegacyUnboundPatcher.exe` into your Hailstone folder, the one with `hailstone.exe` in it, and start it.
   If it is somewhere else, press **Choose folder** and pick that folder.
2. It downloads what you lack. The first time that can be more than a gigabyte, and checking your game files takes a while. **Stop** stops it, and
   the next time it goes on from there. Hailstone has to be closed for the download.
3. Press **Play**. Hailstone opens.

You also need the [add-ons for the server](https://github.com/LegacyUnbound/legacy-unbound). That page also says how to add the server.

You need your own EverQuest RoF2 client folder, picked in Hailstone. The patcher does not bring the game itself.

## Good to know

- It works on Windows 10 and 11, and installs nothing.
- Windows may say that it does not know the publisher, because the program is not signed. To start it anyway, press **More info**, then
  **Run anyway**.
- Everything goes into the Legacy Unbound folder of your Hailstone (`servers\...\assets`). Your EverQuest folder is only read, never changed, and
  other servers see none of it.
- It does not use or send your account name or password.
- Its files come from the server's own site, https://13.glyph.bestemu.com/patch/, and from the official patch server, https://patch.bestemu.com/.
  It fetches no programs.
- When a download breaks off or arrives damaged, your old files stay.
- To take it away, delete it, and the folder `Legacy Unbound Patcher` in `%LOCALAPPDATA%` if there is one.

## Build it yourself

`build.ps1` makes the program with the compiler that comes with Windows, and runs its tests. The source is in `src`.

EverQuest is a registered trademark of Daybreak Game Company LLC, which has nothing to do with this program or the server.