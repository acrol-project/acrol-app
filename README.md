# ACROL app

The window for [ACROL](https://github.com/acrol-project), Arkan's Custom Radio Open Loader: add custom radio stations to your game without typing commands.

> **Story Mode only.** Never start GTA Online with mods installed. The app never starts the game for you.

**Status: in development.** There is no download yet. Until then, use the [command-line version](https://github.com/acrol-project/acrol-gta5-enhanced).

## What it does

- Shows your stations and whether they are in the game.
- Adds a station when you drop its `.radiopack` file on the window.
- Updates the game, or takes ACROL out of it, after showing every change and asking.
- Checks what the game needs, and where to get it.

It never changes the game's original files, and it never connects to the internet by itself.

A station editor is planned next. For now, stations are made as described in [Make a station](https://github.com/acrol-project/acrol-core/blob/main/docs/make-a-station.md).

## How it works

The app knows no game. It runs the tool for your game, such as `acrol-gta5`, and shows what that says. The two talk as described in the [backend protocol](https://github.com/acrol-project/acrol-core/blob/main/docs/backend-protocol.md), so a tool for another game works without changes here.

## Build

You need the .NET 10 SDK, and [acrol-core](https://github.com/acrol-project/acrol-core) and [acrol-gta5-enhanced](https://github.com/acrol-project/acrol-gta5-enhanced) in folders next to this one.

```powershell
dotnet test
dotnet publish src\Acrol.App -c Release -o artifacts\ACROL
dotnet publish ..\acrol-gta5-enhanced\src\Acrol.Gta5.Cli -c Release -o artifacts\ACROL
```

Then start `artifacts\ACROL\acrol-app.exe`. To see pictures of every screen, set `ACROL_SCREENSHOTS` to a folder before running the tests.

Avalonia's build tools normally send statistics about each build to its makers. This repository turns that off.

## Licence

[MIT](LICENSE). Credit is appreciated. The parts made by others are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

Not affiliated with Rockstar Games or Take-Two Interactive.
