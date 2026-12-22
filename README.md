# ACROL app

The window for [ACROL](https://github.com/acrol-project), Arkan's Custom Radio Open Loader: add custom radio stations to GTA V Enhanced and GTA V Legacy, and make your own, without typing commands.

> **Story Mode only.** Never start GTA Online with mods installed. The app never starts the game for you.

**[Download the latest version](https://github.com/acrol-project/acrol-app/releases/latest)** and follow the [install guide](https://github.com/acrol-project/acrol-gta5-enhanced/blob/main/docs/install.md). ACROL is in early development.

## What it does

- Shows all your stations in one list, those you made and those you added, and whether each is in the game. If you have both editions, you switch between them in the app.
- Adds a station when you drop its `.radiopack` file on the window.
- Makes stations from your own songs.
- Lets you change any station: take out a song, turn off the adverts, rename it, add songs of your own.
- Updates the game, or takes ACROL out of it, after saying what will change and asking.
- Checks what the game needs, and where to get it.

It never changes the game's original files, and it never connects to the internet by itself. Start it normally, not as administrator: if Windows protects the game folder, it asks you once for each game.

## Find your way

The side bar has three places: **Stations**, **Setup** and **Settings**. A dot on Setup means something is left to do there. The game you are working with and the Story Mode rule are at the bottom of it, on every page.

A station opens one level below the list. The top then reads **Stations > its name**: the arrow, the word Stations, Alt+Left and the back button of a mouse all lead back.

In the list, each station says where it stands:

| It says | Meaning |
|---|---|
| **In the game** | Nothing to do |
| **To add**, **To update**, **To remove** | **Update game** will do this |
| **Draft** | You are making it. It was never built |
| **Unusable** | The file cannot be read. The row says why |
| **Edited** | You changed a station that someone else made. The original is kept |

The **...** at the end of a row has the rest: Edit, Restore original, Show in folder, Remove.

## Make a station

1. On the Stations page, press **New station** and give it a name. It gets a folder of its own in `Documents\ACROL\projects`.
2. The station opens with its parts at the left: **Identity**, **Songs**, **Host clips**, **Jingles**, **Adverts**, **Options**. A tick means a part is fine, a warning that it needs a look.
3. The bar at the bottom names the next thing to do, such as "Add a song". Click it to go there.
4. In **Songs**, press **Add songs** or drop them on the window. Titles and artists come from the files; click one to change it. If a file is already in the list, ACROL says so and asks whether to add it again. In a long list, type in the search box (Ctrl+F) to find a title or an artist, and click **Title**, **Artist** or **Length** to sort; neither changes the station, and the game plays the songs in an order of its own anyway. ACROL brings every sound to the same loudness. To make one stand out or stay back, use its volume: minus and plus, or click the number for a slider. Press play and change it: what you hear is how loud it will be in the game.

   The scissors on a row open **where the sound starts and ends**. ACROL already cuts the silence at both ends for you; here you can put the two ends where you want them. Drag the two handles at the sides, or type a time; **Show: Start** or **End** looks closer at one end. For a fade, pull the small corner at the top into the sound, or type its length in seconds next to **Fade in** or **Fade out**, such as 2.5. Click in the sound to listen from there, and **Listen to the end** plays its last seconds. **Reset** goes back to the automatic cut.
5. In **Identity**, choose a picture for the **Logo**. **Edit** opens what places it in its square: size, position, mirrored, turned by a quarter or by any angle. The **Radio wheel icon** is the logo, or a picture of its own, and has an **Edit** of its own. Tick **White on black** for an icon like those of the game's own stations. A field marked **Required** must be filled in, and the **?** next to a field says what it is for.
6. When nothing is left, the bar reads **Ready to build**. Press **Build station**. The station is now in your list.
7. Press **Update game**.

Your own files are copied, never changed. Songs can be MP3, FLAC, WAV, Ogg, Opus, M4A, AAC, WMA or AIFF. **Save**, at the bottom next to **Build station**, or Ctrl+S, saves your changes; building saves them too. The floppy disk next to the station's name is green when everything is saved, and amber with a pen while something is not. If you leave a station with changes that are not saved, ACROL asks what to do with them. To have every change saved as you make it, and no Save button, tick **Save changes automatically** in **Settings**.

The folder is an ordinary [station folder](https://github.com/acrol-project/acrol-core/blob/main/docs/make-a-station.md), so you can also edit its `station.json` by hand. The app keeps the fields it does not show. Removing a song from the station leaves its file in the folder.

Adding sounds, changing a volume, a start, an end or a fade, and listening need [ffmpeg](https://ffmpeg.org/) 5.1 or newer, which is not included. Everything else works without it, also taking things out of a station you added.

Only share stations made from sound you have the right to share.

## Change a station you added

You can change any station in your list, also one that someone else made.

1. On the **Stations** page, click the station. It opens as a station of your own does.
2. Change what you like:
   - The bin at the end of a song, a host clip, a jingle or an advert takes it out. **Undo** shows for a few seconds.
   - **Remove all**, in the **...** of a part, turns off all host clips, all jingles or all adverts at once.
   - The game's own adverts and news are two boxes under **Options**.
   - The name, the picture and the other details are under **Identity**.
   - **Add songs** adds your own songs.
3. Press **Build station**. Your version takes the place of the station, in the same spot on the radio wheel.
4. Press **Update game**, as after any change.

Good to know:

- **Nothing loses quality.** Sounds you do not touch are kept exactly as they are. Only songs you add are converted. Changing the volume of a song, or where it starts, ends and fades, converts that one song again.
- **You need ffmpeg only to add sounds, to change a volume, a start, an end or a fade, or to listen.** Taking things out, renaming and a new picture work without it.
- **Your station stays as it is until step 3.** Until then you work on a copy, in `Documents\ACROL\projects`. You can stop and go on later: open the station again.
- **ACROL keeps the original**, in a folder named `originals` inside your stations folder. **Restore original**, in the **...** of its row, puts it back. Your version and the copy then go to the Recycle Bin.
- **A newer version from the author.** When you add a newer file of a station you changed, ACROL asks first, because the new file replaces your version. Your changes are not carried over: make them again.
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

To see pictures of every screen, in light and dark and at the smallest window, set `ACROL_SCREENSHOTS` to a folder before running the tests. The tests that make a station need ffmpeg, and are skipped without it.

The look is a small design system: named colours and sizes, icons, and parts such as buttons, badges and page headers. [docs/design-system.md](docs/design-system.md) describes it, and `acrol-app.exe --gallery` shows every part in every state. Tests keep hand-typed colours and sizes out of the pages.

Avalonia's build tools normally send statistics about each build to its makers. This repository turns that off.

## Licence

[MIT](LICENSE). Credit is appreciated. The parts made by others are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

Not affiliated with Rockstar Games or Take-Two Interactive.
