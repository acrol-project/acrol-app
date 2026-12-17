# Makes the download for players in artifacts\release\: the app, the acrol command, the GTA V tool and the .NET runtime.
# Needs acrol-core and acrol-gta5-enhanced next to this repository, and the .NET SDK.
# To sign the programs in between: -Step Files, sign what is in artifacts\release\ACROL, then -Step Zip.
param(
    [Parameter(Mandatory)] [ValidatePattern('^\d+\.\d+\.\d+$')] [string] $Version,
    [ValidateSet('All', 'Files', 'Zip')] [string] $Step = 'All'
)
$ErrorActionPreference = 'Stop'
$out = Join-Path $PSScriptRoot 'artifacts\release'
$files = Join-Path $out 'ACROL'
$app = Join-Path $files 'app'

# Moves a program out of the folder app, away from its code. A .NET program file has the path of its code written in it,
# followed by about 1000 empty bytes for a longer one: https://github.com/dotnet/runtime/blob/main/docs/design/features/apphost.md
function Move-Program([string] $Name, [string] $Destination, [string] $CodePath) {
    $source = Join-Path $app "$Name.exe"
    $bytes = [IO.File]::ReadAllBytes($source)
    $latin = [Text.Encoding]::GetEncoding(28591)        # one character for each byte
    $old = "$Name.dll".PadRight($CodePath.Length + 1, [char]0)
    $text = $latin.GetString($bytes)
    $at = $text.IndexOf($old, [StringComparison]::Ordinal)
    if ($at -lt 0 -or $text.IndexOf($old, $at + 1, [StringComparison]::Ordinal) -ge 0) { throw "The path in $Name.exe was not found." }
    $latin.GetBytes($CodePath).CopyTo($bytes, $at)
    New-Item -ItemType Directory (Split-Path $Destination) -Force | Out-Null
    [IO.File]::WriteAllBytes($Destination, $bytes)
    Remove-Item $source
}

if ($Step -ne 'Zip') {
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    New-Item -ItemType Directory $app | Out-Null

    # All three share one copy of the runtime. No debug files, and no folder names of the machine that builds.
    foreach ($project in '..\acrol-core\src\Acrol.Cli', '..\acrol-gta5-enhanced\src\Acrol.Gta5.Cli', 'src\Acrol.App') {
        & dotnet publish (Join-Path $PSScriptRoot $project) -c Release -r win-x64 --self-contained -o $app "-p:Version=$Version" "-p:InformationalVersion=$Version" -p:Product=ACROL `
            -p:DebugType=none -p:ContinuousIntegrationBuild=true -p:IncludeSourceRevisionInInformationalVersion=false | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "$project was not built." }
    }

    # The licences ask for their text to travel with the programs. A part that is not in this list stops the build.
    $texts = @{
        'Avalonia'                              = 'Avalonia', @()           # its packages do not carry the text
        'MicroCom.Runtime'                      = 'MicroCom', @()
        'Tmds.DBus.Protocol'                    = 'Tmds.DBus', @()
        'Avalonia.Angle.Windows.Natives'        = 'ANGLE', @('LICENSE')
        'SkiaSharp'                             = 'SkiaSharp', @()          # the same text as the next one
        'SkiaSharp.NativeAssets.Win32'          = 'SkiaSharp', @('LICENSE.txt', 'THIRD-PARTY-NOTICES.txt')
        'HarfBuzzSharp'                         = 'HarfBuzzSharp', @()
        'HarfBuzzSharp.NativeAssets.Win32'      = 'HarfBuzzSharp', @('LICENSE.txt', 'THIRD-PARTY-NOTICES.txt')
        'CommunityToolkit.Mvvm'                 = 'CommunityToolkit.Mvvm', @('License.md', 'ThirdPartyNotices.txt')
        'Newtonsoft.Json'                       = 'Newtonsoft.Json', @('LICENSE.md')
        'NVorbis'                               = 'NVorbis', @('LICENSE')
        'Microsoft.NETCore.App.Runtime.win-x64' = '.NET runtime', @('LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT')
    }
    $packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget\packages' }
    $licences = Join-Path $files 'licenses'
    Copy-Item (Join-Path $PSScriptRoot 'licenses') $licences -Recurse
    $found = foreach ($deps in Get-ChildItem $app -Filter *.deps.json) {
        $json = Get-Content $deps.FullName -Raw | ConvertFrom-Json
        # Only parts that bring files along: some packages are empty on Windows.
        $target = $json.targets.PSObject.Properties | Where-Object Name -like '*/win-x64' | Select-Object -First 1
        $target.Value.PSObject.Properties | Where-Object { $_.Value.runtime -or $_.Value.native } | ForEach-Object Name
    }
    foreach ($part in $found | Sort-Object -Unique) {
        $name, $partVersion = ($part -replace '^runtimepack\.', '') -split '/'
        if ($name -like 'acrol*') { continue }
        $key = if ($texts.ContainsKey($name)) { $name } elseif ($name -like 'Avalonia.*') { 'Avalonia' } else { throw "$part has no licence text in pack.ps1." }
        $title, $sources = $texts[$key]
        foreach ($source in $sources) {
            $suffix = if ($source -like '*notices*') { ' notices' } else { '' }
            Copy-Item (Join-Path $packages "$($name.ToLowerInvariant())\$partVersion\$source") (Join-Path $licences "$title$suffix.txt")
        }
        if (-not (Test-Path (Join-Path $licences "$title.txt"))) { throw "The licence text of $part is missing." }
    }
    Copy-Item (Join-Path $PSScriptRoot 'LICENSE') (Join-Path $licences 'ACROL.txt')
    Copy-Item (Join-Path $PSScriptRoot 'THIRD_PARTY_NOTICES.md') (Join-Path $licences '_Parts made by others.txt')

    # What a player sees: ACROL.exe, README.txt, and three folders. acrol-gta5.exe stays in app, where the others look for it.
    Move-Program 'acrol-app' (Join-Path $files 'ACROL.exe') 'app\acrol-app.dll'
    Move-Program 'acrol' (Join-Path $files 'commands\acrol.exe') '..\app\acrol.dll'
    @"
ACROL $Version, for GTA V Enhanced and GTA V Legacy

STORY MODE ONLY. Never start GTA Online with mods installed.

To start, double-click ACROL.exe. It needs the folder app next to it, so move the
whole folder if you want it elsewhere, or make a shortcut to ACROL.exe.

Install guide:
https://github.com/acrol-project/acrol-gta5-enhanced/blob/main/docs/install.md

  ACROL.exe   the program
  app         its parts; nothing in there to open or change
  commands    for using ACROL from PowerShell instead; not needed otherwise
  licenses    the licences of ACROL and of the parts made by others

ACROL is free and open source, under the MIT licence. Parts made by others have
their own licences. All of them are in the folder licenses.
Two files of the .NET runtime, coreclr.dll and Microsoft.DiaSymReader.Native.amd64.dll,
come under Microsoft's terms, which you accept by using this download:
https://dotnet.microsoft.com/dotnet_library_license.htm
"@ | Set-Content (Join-Path $files 'README.txt') -Encoding ascii
}
if ($Step -eq 'Files') { return }

$zip = Join-Path $out "ACROL-$Version.zip"
Compress-Archive $files $zip -Force
[pscustomobject]@{ Name = Split-Path $zip -Leaf; MB = [math]::Round((Get-Item $zip).Length / 1MB, 1); SHA256 = (Get-FileHash $zip).Hash } | Format-List | Out-Host
