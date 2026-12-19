# ACROL app

The window for [ACROL](https://github.com/acrol-project), Arkan's Custom Radio Open Loader: add custom radio stations to GTA V Enhanced and GTA V Legacy, and make your own, without typing commands.

> **Story Mode only.** Never start GTA Online with mods installed. The app never starts the game for you.

**[Download the latest version](https://github.com/acrol-project/acrol-app/releases/latest)** and follow the [install guide](https://github.com/acrol-project/acrol-gta5-enhanced/blob/main/docs/install.md). ACROL is in early development.

## What it does

- Shows your stations and whether they are in the game. If you have both editions, you switch between them in the app.
- Adds a station when you drop its `.radiopack` file on the window.
- Lets you change a station you added: take out a song, turn off the adverts, rename it, add songs of your own.
- Updates the game, or takes ACROL out of it, after showing every change and asking.
- Checks what the game needs, and where to get it.
- Makes stations from your own songs, in the station maker.

It never changes the game's original files, and it never connects to the internet by itself. Start it normally, not as administrator: if Windows protects the game folder, it asks you once for each game.

## The station maker

1. Give the station a name. It gets a folder of its own in `Documents\ACROL\projects`.
2. Drop your songs on the window. Titles and artists come from the files, and you can change them.
3. Drop a picture. It becomes the logo and the round wheel icon, which you can adjust.
4. Add host clips, jingles and adverts if you like.
5. Press **Build**, and put the result in your stations.

Your own files are copied, never changed. Songs can be MP3, FLAC, WAV, Ogg, Opus, M4A, AAC, WMA or AIFF. Every change is saved as you make it.

The folder is an ordinary [station folder](https://github.com/acrol-project/acrol-core/blob/main/docs/make-a-station.md), so you can also edit its `station.json` by hand. The app keeps the fields it does not show. Removing a song from the station leaves its file in the folder.

The station maker needs [ffmpeg](https://ffmpeg.org/) 5.1 or newer, which is not included. Playing stations does not, and neither does taking things out of a station you added.

Only share stations made from sound you have the right to share.

## Change a station you added

You can change any station in your list, also one that someone else made.

1. On the **Stations** page, press **Edit** next to the station. It opens in the station maker.
2. Change what you like:
   - **Remove** next to a song, a host clip, a jingle or an advert takes it out.
   - **Remove all** turns off all host clips, all jingles or all adverts at once.
   - The game's own adverts and news are two boxes under **More details**.
   - The name, the picture and the other details work as for a station of your own.
   - **Add songs** adds your own songs.
3. Press **Put in my stations**. Your version takes the place of the station, in the same spot on the radio wheel.
4. Press **Update game** on the Stations page, as after any change.

Good to know:

- **Nothing loses quality.** Sounds you do not touch are kept exactly as they are. Only songs you add are converted. Changing the volume of a song converts that one song again.
- **You need ffmpeg only to add sounds, to change a volume, or to listen.** Taking things out, renaming and a new picture work without it.
- **Your station stays as it is until step 3.** Until then you work on a copy, in `Documents\ACROL\projects`. You can stop and go on later: press **Edit** again.
- **ACROL keeps the original**, in a folder named `originals` inside your stations folder. **Restore original** on the Stations page puts it back. Your version and the copy then go to the Recycle Bin.
- **A newer version from the author.** When you add a newer file of a station you changed, ACROL asks first, because the new file replaces your version. Your changes are not carried over: make them again with **Edit**.
- **Removing** a station you changed also moves the kept original to the Recycle Bin.
- A station that you made yourself opens in the folder you made it in. No copy is needed there.

A changed station is still its author's work. Ask before you share it.

## How it works

The app knows no game. It runs the tool for your game, such as `acrol-gta5`, and shows what that says. The two talk as described in the [backend protocol](https://github.com/acrol-project/acrol-core/blob/main/docs/backend-protocol.md), so a tool for another game works without changes here. Stations are read and built with the libraries of acrol-core, the same ones that the `acrol` command uses.

## Build

You need the .NET 10 SDK, and [acrol-core](https://github.com/acrol-project/acrol-core) and [acrol-gta5-enhanced](https://github.com/acrol-project/acrol-gta5-enhanced) in folders next to this one.

```powershell
dotnet test
dotnet publish src\Acrol.App -c Release -o artifacts\ACROL
dotnet publish ..\acrol-gta5-enhanced\src\Acrol.Gta5.Cli -c Release -o artifacts\ACROL
```

Then start `artifacts\ACROL\acrol-app.exe`. `pack.ps1 -Version 0.0.0` makes the complete download, with the .NET runtime. **Release** under Actions does the same on GitHub and can leave a draft release. Its notes are in `docs/release-notes`.

To see pictures of every screen, set `ACROL_SCREENSHOTS` to a folder before running the tests. The tests of the station maker need ffmpeg, and are skipped without it.

Avalonia's build tools normally send statistics about each build to its makers. This repository turns that off.

## Licence

[MIT](LICENSE). Credit is appreciated. The parts made by others are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

Not affiliated with Rockstar Games or Take-Two Interactive.
