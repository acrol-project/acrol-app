# Third-party notices

Every dependency is checked for compatibility with the MIT licence before it is added, and listed here.

## Shipped with the app

| Package | Version | Licence | Used for |
|---|---|---|---|
| Avalonia and its parts (Avalonia.*) | 12.2.2 | MIT | The window |
| Avalonia.Angle.Windows.Natives | 2.1.27548 | BSD-3-Clause, Copyright 2018 The ANGLE Project Authors | Drawing with the graphics card |
| SkiaSharp, with Skia | 3.119.4 | MIT, and BSD-3-Clause for Skia. Further notices in its `THIRD-PARTY-NOTICES.txt` | Drawing, and making logos |
| HarfBuzzSharp, with HarfBuzz | 8.3.1.3 | MIT, and the Old MIT licence for HarfBuzz. Further notices in its `THIRD-PARTY-NOTICES.txt` | Laying out text |
| MicroCom.Runtime | 0.11.7 | MIT | Used by Avalonia |
| Tmds.DBus.Protocol | 0.94.1 | MIT | Used by Avalonia |
| CommunityToolkit.Mvvm | 8.4.2 | MIT, Copyright (c) .NET Foundation and Contributors | Connecting the window to the code |
| Fluent UI System Icons (the shapes of about 50 icons, in `Design/Icons.axaml`) | As of December 2026 | MIT, Copyright (c) 2020 Microsoft Corporation | The icons |
| NVorbis | 0.10.5 | MIT, Copyright (c) 2020 Andrew Ward | Decoding station sound (through acrol-gta5-enhanced) |
| Newtonsoft.Json | 13.0.3 | MIT, Copyright (c) 2007 James Newton-King | Reading and writing station packs (also through acrol-core) |
| .NET runtime, with its program launcher | 10.0 | MIT, Copyright (c) .NET Foundation and Contributors, except for the two files below. Further notices in its `THIRD-PARTY-NOTICES.TXT` | Running the programs |
| `coreclr.dll` and `Microsoft.DiaSymReader.Native.amd64.dll` of the .NET runtime | 10.0 | [.NET Library License](https://dotnet.microsoft.com/dotnet_library_license.htm) by Microsoft. They may be shared as part of a program, not by themselves | Running the programs |

The full texts are in the folder `licenses` of every download, next to this list. `pack.ps1` stops when one is missing.

## Build and test only (not shipped)

| Package | Licence |
|---|---|
| Avalonia.BuildServices | MIT |
| Avalonia.Headless | MIT |
| Avalonia.Fonts.Inter, with the Inter font | MIT, and OFL-1.1 for the font |
| xunit | Apache-2.0 |
| xunit.runner.visualstudio | Apache-2.0 |
| Microsoft.NET.Test.Sdk | MIT |

## Required on the user's machine, not included

| Tool | Used for |
|---|---|
| ffmpeg 5.1 or newer (LGPL or GPL, depending on the build) | The station maker. Run as a separate program |
