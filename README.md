<h1 align="center">Valheim BakaLoader</h1>

<p align="center">
  <em>A Windows app that runs your Valheim dedicated server. Start it, keep the mods current, restart on a schedule, see who is online, and look at a map of your actual world.</em><br>
  <sub>Free, self-hosted on your own PC, no command line. Works with Valheim 1.0.</sub>
</p>

<p align="center">
  <a href="https://github.com/RyanDMcAfee/ValheimBakaLoader/releases/latest"><img src="https://img.shields.io/github/v/release/RyanDMcAfee/ValheimBakaLoader?color=FF7A1A&style=flat-square&label=version" alt="version"></a>
  <a href="https://github.com/RyanDMcAfee/ValheimBakaLoader/releases"><img src="https://img.shields.io/github/downloads/RyanDMcAfee/ValheimBakaLoader/latest/total?color=2E8B57&style=flat-square&label=downloads%20(latest)" alt="downloads of the latest release"></a>
  <a href="#requirements"><img src="https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-5B7A8C?style=flat-square" alt="platform"></a>
  <a href="https://dotnet.microsoft.com/download/dotnet/6.0"><img src="https://img.shields.io/badge/.NET-6.0-512BD4?style=flat-square" alt=".NET 6"></a>
  <a href="https://github.com/RyanDMcAfee/ValheimBakaLoader/blob/main/LICENSE"><img src="https://img.shields.io/badge/license-source--available-E8A93C?style=flat-square" alt="license"></a>
</p>

<p align="center">
  <a href="https://github.com/RyanDMcAfee/ValheimBakaLoader/releases/latest"><b>Download the latest release</b></a>, unzip it anywhere, run <code>ValheimBakaLoader.exe</code>. A short setup wizard runs the first time.
</p>

<p align="center">
  <a href="https://github.com/RyanDMcAfee/ValheimBakaLoader/releases/latest"><b>最新リリースをダウンロード</b></a>し、好きな場所に展開して <code>ValheimBakaLoader.exe</code> を起動してください。初回起動時に短いセットアップウィザードが開きます。
</p>

<p align="center">
  <a href="https://github.com/RyanDMcAfee/ValheimBakaLoader/releases/latest"><b>下载最新版本</b></a>，解压到任意位置，运行 <code>ValheimBakaLoader.exe</code>。首次启动时会运行一个简短的设置向导。
</p>

<p align="center">
  <a href="https://github.com/RyanDMcAfee/ValheimBakaLoader/releases/latest"><b>Скачайте последний выпуск</b></a>, распакуйте его в любую папку и запустите <code>ValheimBakaLoader.exe</code>. При первом запуске откроется короткий мастер настройки.
</p>

<p align="center">
  <a href="img/bl-hearth.png"><img src="img/bl-hearth.png" width="820" alt="The BakaLoader dashboard"></a>
</p>

> Fan-made. Not affiliated with Iron Gate or Coffee Stain. Use at your own risk, and keep backups of worlds you care about.

**Full documentation is in the [wiki](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki).** This page is the short version.

---

## Quick start

1. [Download the latest release](https://github.com/RyanDMcAfee/ValheimBakaLoader/releases/latest), unzip it, run `ValheimBakaLoader.exe`. The wizard finds your Valheim Dedicated Server install and your worlds.
2. On the Settings screen give the server a name and a password; the default port suits most people.
3. Pick an existing world, or type a name for a new one and choose a seed.
4. Choose how people join. Public lists it in the in-game browser, crossplay gives a code that works from any platform.
5. Press Start. When the status says Running, press **Copy join info** and send it to your friends.

Friends outside your network need UDP 2456 and 2457 forwarded on your router and allowed through Windows Firewall, unless you use crossplay.

That first Start press is where BakaLoader asks whether it should look after BepInEx, the loader every mod runs under. Nothing is written to your loader unless you answer yes or press the button yourself.

In-game broadcasts, the restart countdown and the player actions go over RCON, through small plugins BakaLoader puts beside the server at every start. Everything else works without them.

Longer version: [Install and first run](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Install-and-first-run).

---

## What it does

Nine screens, most with a Norse name as a caption you can switch off. A header on every one shows the server, its state, uptime and players online.

| Screen | What it is for |
|---|---|
| [**Dashboard**](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Dashboard-%28Hearth%29) (Hearth) | Status, who is online, next save, addresses, CPU and RAM, a tail of the log, and the Upkeep card. |
| [**Players**](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Players-%28Vikings%29) (Vikings) | The roster, sortable, with a right-click menu: promote, allow, kick, ban, heal, teleport, spawn. |
| [**Mods**](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Mods) | Scans your mods against Thunderstore, updates one or all, installs from a pasted link or a package zip on your PC, and looks after [BepInEx](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/BepInEx) once you say yes. |
| [**Settings**](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Settings-%28World%29) (World) | Name, password, port, world and seed, crossplay, backups, restart rules, RCON, folders, [world modifiers](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/World-modifiers). |
| [**Map**](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Map-%28Atlas%29) (Atlas) | Drawn from its seed with no map mods, plus fog of war, portals, builds and a forecast. |
| [**Configs**](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Configs-%28Runes%29) (Runes) | Your mods' config files, edited in the app, with a search and a find box. |
| [**Log**](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Log-%28Saga%29) (Saga) | The live server log with levels, search, pause on scroll, and a console line. |
| [**Discord**](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Discord-%28Herald%29) (Herald) | One status post in a channel that edits itself as the server changes. |
| [**Statistics**](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Statistics-%28Skald%29) (Skald) | Uptime, sessions, deaths and mod history, counted on your machine only. |

- **Running the server.** Start, stop and restart by hand, on a schedule with a warning in game, when the last player leaves, or after a crash, and the server process cannot linger after BakaLoader closes. [Running the server](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Running-the-server)
- **More than one server.** Each profile can have its own install, mods and save folder, and switching is one click. [Multiple servers](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Multiple-servers)
- **Backups.** Every backup layer for every world in one place, and a restore copies the live world aside first. [Worlds, backups and restore](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Worlds-backups-and-restore)
- **Updating BakaLoader.** It asks GitHub for a newer release at launch and every six hours, says what installing would do first, and never installs while a server is running. [Updating BakaLoader](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Updating-BakaLoader)
- **The condition bar.** A waiting server update, a held start or a failed backup sits above the page with its action until you deal with it. [The condition bar](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/The-condition-bar)

---

## What is new in 1.3.4

- **Reduce motion.** A switch in Settings, App tab holds the Dashboard fire still and stops every endless glow, the blinking cursor and the log line slide, for running BakaLoader over a remote desktop connection. The Windows animation setting now does the same while the app is open. [Settings reference](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Settings-reference)
- **Toasts keep their place.** A toast on screen no longer rides up and down when a second dialog opens during an install from the Gale review or Add from link.
- **Menus and dialogs follow the server.** An open menu, the tick bar and the install and remove dialogs enable the moment the server has stopped, with no closing and reopening. [Mods](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Mods)
- **Mods page.** The Following a Gale profile line is part of the head that stays at the top, Review in Mods closes the mod updates bar, and a test build newer than the profile's pin is shown as Kept, never rolled back. [Gale profiles](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Gale-profiles)
- **A test copy can replace its earlier test character**, after backing the old one up first. If the backup fails, nothing is replaced. [Multiple servers](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Multiple-servers)
- **A server with its own copy of the game folder picks up a game update at its next start**, where it used to keep the old server files and fail to start. [Multiple servers](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Multiple-servers)

This release carries language packs for Japanese, Russian, Simplified Chinese and Traditional Chinese, and the client companion zip as a second asset. Update from inside the app, or download the latest zip from the [GitHub release page](https://github.com/RyanDMcAfee/ValheimBakaLoader/releases/latest). Every release is in the [Release notes](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Release-notes).

## What was new in 1.3.3

- **Install now for BepInEx.** Once a newer BepInEx is known, the BepInEx row offers Install now beside Check BepInEx now, and the waiting bar offers Stop, install and start again. With a server up it asks first; then players on each server get the one-minute warning, the servers stop and save, BepInEx goes in, and the same servers start again. [Install now](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/BepInEx#install-now)
- **A found BepInEx update goes in at the last stop or the next start**, not only at a scheduled restart, once every server on that BepInEx is down and BakaLoader is keeping it up to date. [When a known update goes in on its own](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/BepInEx#when-a-known-update-goes-in-on-its-own)
- **Mods table sorting.** Status sorts by a fixed order the same in every language, an empty Updated or Installed on date counts as the lowest, and nothing in the head moves when you click a header. [The table](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Mods#the-table)
- **Restart with players online restarts even when RCON cannot be reached.** It used to say it was restarting without the in-game warning and then leave the server running.

This release carries language packs for Japanese, Russian, Simplified Chinese and Traditional Chinese, and the client companion zip as a second asset. Update from inside the app, or download the latest zip from the [GitHub release page](https://github.com/RyanDMcAfee/ValheimBakaLoader/releases/latest). Every release before this one is on the wiki [Release notes](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Release-notes).

## What was new in 1.3.2

- **A BepInEx update waits for the next stop.** Install it now while a server is up queues the update for the moment every server on that BepInEx is stopped, and the bar offers Stop, install and start again. Check BepInEx now asks Thunderstore by hand. [BepInEx](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/BepInEx#install-it-now-with-a-server-up-the-queue)
- **Add from link takes a .zip on this PC**, pasted or picked with Browse, for test builds a Gale profile cannot carry. A mod installed that way is marked Local and never updated behind your back. [Installing from a zip](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Mods#installing-from-a-zip-on-this-pc)
- **Tick many mods and switch them off or on in one go**, with Shift-click for a range; fifty mods take one request and one rescan. [Switching many mods](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Mods#switching-many-mods-at-once)
- **A BepInEx refusal names each server once**, and a failed install stays on screen instead of leaving with its toast.

This release carries language packs for Japanese, Russian, Simplified Chinese and Traditional Chinese, and the client companion zip as a second asset. Update from inside the app, or download the latest zip from the [GitHub release page](https://github.com/RyanDMcAfee/ValheimBakaLoader/releases/latest). Every release before this one is on the wiki [Release notes](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Release-notes).

## What was new in 1.3.1

- **Stop when empty.** Two switches beside Restart when empty in Settings > Advanced: stop the server after it has sat empty for the delay, with the world saved first, and shut Windows down after the stop if you ask. [Automatic restarts](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Automatic-restarts)
- **A Gale profile mod that is only on Hexium** shows as on Hexium in the review, with its own Install from Hexium button that asks first, one mod at a time. [Gale profiles](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Gale-profiles)
- **Toasts come back down after a dialog closes**, and a long failure note on a mod row reads short with the whole sentence on hover.
- **The page comes back after a restore on a PC with two displays.** Restoring a maximized window from the taskbar could leave it blank until it was moved.

This release carries language packs for Japanese, Russian, Simplified Chinese and Traditional Chinese, and the client companion zip as a second asset. Update from inside the app, or download the latest zip from the [GitHub release page](https://github.com/RyanDMcAfee/ValheimBakaLoader/releases/latest). Every release before this one is on the wiki [Release notes](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Release-notes).

## What was new in 1.3.0

- **The sidebar opens into its sections.** Click the hall you are on and its sections roll down as round bronze buttons; press one and it opens alone, landed in view. Rest on another hall and its buttons slide out beside it. [Release notes](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Release-notes)
- **Every section heading stays on screen**, stuck at the top and the bottom as you scroll, and an opened section lands fully in view.
- **Statistics stands under the map** on the Map hall. [Map (Atlas)](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Map-(Atlas))
- **The Log reads newest first** with the command line on top, full dates, and a pause when you scroll back. [Log (Saga)](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Log-(Saga))
- **The Gale review is two sections**, Mods and Configs, nothing ticked on a first review, one button that installs what is ticked. [Gale profiles](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Gale-profiles)
- **Test copies are named after the realm**, always get their own folders, and list Steam Cloud characters too. [Making a test copy](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Multiple-servers#making-a-test-copy)
- **Changes come back from a test copy** with Follow my test copy on the source realm's Mods hall; the world stays where it is.
- **The page comes back with the window** after a minimize, and the heartbeat now says which language and settings are in use. [Privacy and network](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Privacy-and-network)

This release carries language packs for Japanese, Russian, Simplified Chinese and Traditional Chinese, and the client companion zip as a second asset. Update from inside the app, or download the latest zip from the [GitHub release page](https://github.com/RyanDMcAfee/ValheimBakaLoader/releases/latest). Every release before this one is on the wiki [Release notes](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Release-notes).

## What was new in 1.2.18

- **The Settings screen names the right world after a realm switch.** The Editing line could show the previous realm's world for a moment, and a Save pressed in that moment could have kept it; both now use the realm on screen.

## What was new in 1.2.17

- **A simpler sidebar.** Dashboard, Players, Map, Mods and Settings; Statistics and the Log are sections on the Dashboard, Configs sits under the mod list and Discord at the foot of Settings, each folding and remembering how you left it. [Release notes](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Release-notes)
- **Nothing jumps any more.** What appears when you click rolls or fades in, and everything below moves with it.
- **The Discord screen is one simple card per realm**, with a preview beside Publish and a (?) on every heading. [Discord (Herald)](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Discord-(Herald))
- **Configs find their mod** by the plugin ID inside its DLL. [Configs (Runes)](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Configs-(Runes))
- **The window snaps** to the edges and corners like any Windows window, with Windows 11 snap layouts.
- **Following a Gale profile is a button** beside Add from Thunderstore. [Gale profiles](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Gale-profiles)

This release carries language packs for Japanese, Russian, Simplified Chinese and Traditional Chinese, and the client companion zip as a second asset. Update from inside the app, or download the latest zip from the [GitHub release page](https://github.com/RyanDMcAfee/ValheimBakaLoader/releases/latest). Every release before this one is on the wiki [Release notes](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Release-notes).

---

## What was new in 1.2.8

- **The launcher never changes, so a virus scanner has nothing new to judge.** Every release ships the same `ValheimBakaLoader.exe`, and an update does not rewrite the file at all. Its file properties read 1.2.6 on every release, which is the launcher's own version; BakaLoader's version is the one the window, the sidebar, the status bar and the log show. [Updating BakaLoader](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Updating-BakaLoader#the-launcher-never-changes-from-128)
- **If Defender quarantined your copy,** the steps to get it back are written out, and nothing of yours was damaged. BakaLoader is not code signed yet, which is the proper answer to this and a separate piece of work. [Troubleshooting](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Troubleshooting#windows-defender-quarantined-bakaloader-after-an-update)
- **A failed mod scan keeps your mod table on screen,** with the Status column reading `Not checked` rather than clearing the table. Unchanged since 1.2.6, and worth knowing. [Mods](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Mods)

---

## Valheim 1.0

Worlds are folders in 1.0 and converting an old one cannot be undone, so BakaLoader lists and backs up both formats and warns you before the first save that rewrites one. The admin, ban and allow lists changed format too, and BakaLoader writes both forms, so a file of bare Steam ids does not read as everyone being banned. See [World file formats](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/World-file-formats) and [Server updates and the launch guard](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Server-updates-and-the-launch-guard).

---

## Requirements

- Windows 10 or 11, 64-bit.
- [.NET 6 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/6.0). Windows prompts you on first run if it is missing.
- If your antivirus removed `ValheimBakaLoader.exe`, start `BakaLoader.cmd` in the same folder instead. It runs the same app through the [.NET 6 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/6.0), and [Troubleshooting](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Troubleshooting#the-launcher-keeps-disappearing) has the rest.
- Valheim Dedicated Server, free in your Steam library under Tools. The wizard can point at any install, including one managed by SteamCMD.

No Linux build and no Docker image. It is a Windows app built around the Windows server binary.

---

## Security and privacy

BakaLoader starts a server process, edits files in your Valheim folders, and talks to a few services. [Privacy and network](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Privacy-and-network) is the long version of everything below.

- **Who it contacts.** `thunderstore.io` for the mod index, a single package when you ask, and downloads you asked for, BepInEx included. Inside every restart window it asks that site which BepInEx pack is current, whatever you answered, naming the package and nothing about you. `api.github.com` and GitHub downloads for BakaLoader updates and language packs. `api.ipify.org` for the public address in your join info. Valve's address for steamcmd and the Steam client for a server update. Your own Discord webhook if you set one up, and a DNS lookup if you use the domain wizard. With Hexium and the heartbeat below, that is the list.
- **Hexium is off unless you turn it on.** While **Also check Hexium** is off in Upkeep, BakaLoader does not open a connection to that site at all. With it on, your machine reads its index about four times an hour, and the site says it keeps request logs for up to ninety days. [Hexium](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Hexium)
- **Language packs are requests you made.** An English window asks for nothing. Opening the globe or the Settings screen's App tab reads the release page, and pressing a language downloads that pack. The one request BakaLoader makes on its own is fetching a pack after it updates itself while you are reading another language, which **Check for BakaLoader updates** stops.
- **Telemetry.** An anonymous heartbeat goes out about every five minutes while the app is open: a one-way hashed device id, the app version, whether a server is running, the interface language, a few switches (the two update switches, Start with Windows, Discord posts on or off) with the number of servers and test copies, and how many times each command was pressed since the last beat, counted per server under a one-way key with no arguments and no names. No addresses, names, passwords, world data or player data. Turn it off with **Share anonymous usage stats** on the Settings hall's App tab. See [Privacy and network](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Privacy-and-network).
- **What it writes.** Its own settings, statistics and logs under `%USERPROFILE%\AppData\LocalLow\BakaLoader\ValheimBakaLoader\`, with language packs in a `languages` folder beside them that an update cannot take. Your server's BepInEx folders when you install, update or remove mods and when it puts its own plugins in at each server start, and the admin, ban and allow lists when you use the player actions. BepInEx itself only once you have said yes or pressed the button yourself, with your plugins, patchers and mod configs untouched and everything replaced kept in `BepInEx\.bakaloader-bepinex-backups`. Backups and restores inside your Valheim save folder, always as copies, never in place.
- **Passwords.** Your server password and RCON password are stored in plain text in `userprefs.json`.
- **The build is not code-signed**, so SmartScreen may warn you on first run. The source is in this repository and every release is built from it. Every push to main builds and tests it, and a second job, `ui-selftests`, runs the page selftests and the copy gate on Linux.

---

## When something goes wrong

Start with [Troubleshooting](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/Troubleshooting): a server that will not start, players seeing "Incompatible version", everyone refused as banned since 1.0, a mod that will not show up. The [FAQ](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/FAQ) has the short answers.

Logs are in `%USERPROFILE%\AppData\LocalLow\BakaLoader\ValheimBakaLoader\logs\`, per day for the app and per session for the server.

If none of that covers it, open an issue with the log lines around the problem, or post in [Discussions](https://github.com/RyanDMcAfee/ValheimBakaLoader/discussions).

## Mod authors

If you want your mod's items in the spawn picker or its config handled better, open an issue with the Thunderstore link. [For mod authors](https://github.com/RyanDMcAfee/ValheimBakaLoader/wiki/For-mod-authors) says what BakaLoader needs from a mod and where the bundled plugins' command names and Harmony targets are listed. It is a solo project and does not take code contributions.

## License

Free to download and use under the BakaLoader Source-Available License: run it for any server, personal or community, and read the source. Redistribution and derivative works are not permitted. See [LICENSE](LICENSE).

Valheim is a trademark of Iron Gate AB. This is an independent, unofficial tool.
