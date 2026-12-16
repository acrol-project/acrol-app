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
| Newtonsoft.Json | 13.0.3 | MIT, Copyright (c) 2007 James Newton-King | Reading and writing station packs (also through acrol-core) |

The full texts have to go into every download.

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
| .NET 10 runtime (MIT) | Running the app |
| ffmpeg 5.1 or newer (LGPL or GPL, depending on the build) | The station maker. Run as a separate program |
