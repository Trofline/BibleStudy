# Builds the release files into .\release (in the root of the repository) :
#   BibleStudy-Setup-<version>.exe     installer (also used by the in-app updater)
#   BibleStudy-Portable-<version>.zip  portable version (data in the "Data" folder next to the program)
#   SHA256SUMS.txt
#   BibleStudy-Update-<system>-<version>.json  list of the files of that version (the in-app quick update reads it)
#   BibleStudy-Pack-<system>-<version>.bin     the files new in this version; all others stay in the packs of older releases
# Usage: .\tools\release.ps1 -Version 1.0.0          everything
#        .\tools\release.ps1 -Version 1.0.0 -Quick   lists and packs only: fast to build and to upload, no Actions needed. Publish it as a PRE-RELEASE:
#                                                gh release create v1.0.0 release/* --prerelease --latest=false ...
#                                              Copies from 1.6.7 on read pre-releases and update in-app, whatever they skipped. Older copies, and the download
#                                              link, ask for "latest": they stay on the last full release and find a working installer there.
#        .\tools\release.ps1 -Version 1.9.31.1-beta -Beta   a PRIVATE test version, published nowhere: one file BibleStudy-Beta-<version>.bsupdate that
#                                              testers install with Settings > Updates > "Install update file …" (Windows, Linux, macOS; the files it shares
#                                              with published releases come from their packs on GitHub), and BibleStudy-Android-<version>.apk to install by hand.
#                                              Number it between the last release and the next one (1.9.31 -> 1.9.31.1-beta): the next release then updates
#                                              the testers as usual. Its APK takes the Android version code of the project + 1, so the next release needs + 2.
#        .\tools\release.ps1 -Version 1.9.99.700-beta -BetaChannel   the PUBLIC beta (.github/workflows/beta.yml runs it for every change merged into
#                                              main): lists and packs only, the packs point at the one rolling release "beta" (no APK). Users who switched
#                                              on "Beta versions" in the settings update to it; nobody else sees it. Numbered <version of the project>.<commits>-beta.
# Never delete an old release: its pack can hold files that newer lists still point to.
param([string]$Version = "1.0.0", [switch]$Quick, [switch]$Beta, [switch]$BetaChannel)
$ErrorActionPreference = 'Stop'
if ($Beta) {
    $Quick = $true
    if ($Version -notmatch '^\d+\.\d+\.\d+(\.\d+)?-beta[0-9.]*$') { throw 'a test version is numbered like 1.9.31.1-beta' }
}
if ($BetaChannel) {
    if ($Beta) { throw '-Beta (a private test file) and -BetaChannel (the public beta release) do not go together' }
    $Quick = $true
    if ($Version -notmatch '^\d+\.\d+\.\d+\.\d+-beta$') { throw 'a beta of the beta channel is numbered like 1.9.99.700-beta' }
}
$root = Split-Path $PSScriptRoot -Parent   # this script lives in tools\
$rel = Join-Path $root 'release'
$stage = Join-Path $rel 'stage\BibleStudy'
if ($rel -ne (Join-Path $root 'release')) { throw 'unexpected release path' }
if (Test-Path $rel) { Remove-Item -LiteralPath $rel -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null

# the starters build without -Version: the project must carry the number of the newest release, or they show (and update from) an old one
$appProject = "$root\src\BibleStudy.App\BibleStudy.App.csproj"
$appXml = [IO.File]::ReadAllText($appProject)
[IO.File]::WriteAllText($appProject, ([regex]'<Version>[^<]*</Version>').Replace($appXml, "<Version>$Version</Version>", 1), [Text.UTF8Encoding]::new($false))

Write-Host '== Checking that every text is translated'
dotnet test "$root\tests\BibleStudy.Tests\BibleStudy.Tests.csproj" --filter "FullyQualifiedName~LocalizationTests" --nologo -v q
if ($LASTEXITCODE) { throw 'Translations are incomplete: fix the missing texts before releasing' }

Write-Host '== Running the window tests'
if (Test-Path "$root\run-uitests.ps1") { & "$root\run-uitests.ps1" | Select-String -Pattern '^FAIL|^ALL OK' }   # local only

Write-Host '== Opening the data of the last version with this one'
if (Test-Path "$root\run-update-probe.ps1") { & "$root\run-update-probe.ps1" | Select-String -Pattern '^FAIL|^ALL OK|^Comparing' }   # local only

Write-Host "== Publishing program $Version"
dotnet publish "$root\src\BibleStudy.App\BibleStudy.App.csproj" -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:Version=$Version -p:DebugType=none -o $stage
if ($LASTEXITCODE) { throw 'publish app failed' }
dotnet publish "$root\src\BibleStudy.Mcp\BibleStudy.Mcp.csproj" -c Release -r win-x64 --self-contained true -p:Version=$Version -p:DebugType=none -o "$stage\mcp"
if ($LASTEXITCODE) { throw 'publish mcp failed' }
Copy-Item "$root\LICENSE", "$root\THIRD-PARTY-NOTICES.md" $stage

# ---- quick update: the list of files of each system, the files new since the last release in a pack ----
dotnet build "$root\tools\BibleStudy.UpdatePack\BibleStudy.UpdatePack.csproj" -c Release --nologo -v q
if ($LASTEXITCODE) { throw 'build of the pack tool failed' }
function New-UpdatePack([string]$folder, [string]$rid) {
    $prev = Join-Path $rel "previous-$rid"
    New-Item -ItemType Directory -Force $prev | Out-Null
    # the newest published release, a quick one too; without a list there (or without gh) every file goes into this pack
    $newest = ((gh release list --repo trofline/BibleStudy --limit 40 --exclude-drafts --json tagName 2>$null | ConvertFrom-Json) | Where-Object { $_.tagName -like 'v*' } | Select-Object -First 1).tagName   # the phone releases carry no lists
    if ($newest) { gh release download $newest --repo trofline/BibleStudy --pattern "BibleStudy-Update-$rid-*.json" --dir $prev --clobber 2>$null }
    $base = Get-ChildItem $prev -File | Select-Object -First 1
    $packArgs = @($folder, $rid, $Version, $rel); if ($base) { $packArgs += $base.FullName }
    if ($BetaChannel) { $packArgs += '--tag', 'beta' }   # the pack lies in the rolling beta release, not in a release of its own
    dotnet "$root\tools\BibleStudy.UpdatePack\bin\Release\net10.0\BibleStudy.UpdatePack.dll" @packArgs
    if ($LASTEXITCODE) { throw "pack $rid failed" }
    Remove-Item -LiteralPath $prev -Recurse -Force
}
New-UpdatePack $stage 'win-x64'

Add-Type -AssemblyName System.IO.Compression.FileSystem
if (-not $Quick) {
Write-Host "== Installer payload"
$payload = Join-Path $rel 'payload.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $payload, 'Optimal', $false)

Write-Host "== Building installer"
dotnet publish "$root\src\BibleStudy.Setup\BibleStudy.Setup.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:Version=$Version -p:PayloadZip=$payload -p:DebugType=none -o "$rel\setup"
if ($LASTEXITCODE) { throw 'publish setup failed' }
Move-Item "$rel\setup\BibleStudy-Setup.exe" "$rel\BibleStudy-Setup-$Version.exe"

Write-Host "== Portable package"
Set-Content -LiteralPath "$stage\portable.flag" -Value 'This file switches BibleStudy to portable mode: all data stays in the Data folder next to the program.'
Set-Content -LiteralPath "$stage\README-Portable.txt" -Value @"
BibleStudy portable
Start BibleStudy.App.exe. Everything you create (vaults, notes, documents, settings) is stored in the folder "Data" next to the program.
To move to another computer or USB stick, copy the whole folder.
To remove the program: Settings > Updates and program > "Remove portable version" (asks whether to keep your data).
"@
[IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $rel 'stage'), "$rel\BibleStudy-Portable-$Version.zip", 'Optimal', $false)
}

# ---- packages for Linux and macOS, made on Windows: the files need their "executable" flag, which a plain zip/tar from Windows lacks ----
function Get-UnixMode([string]$name) {
    $exec = $name -in 'BibleStudy', 'BibleStudy.Mcp', 'createdump', 'StrongsAdder' -or $name -like '*.command' -or $name -like '*.sh' -or $name -like '*.dylib' -or $name -like '*.so'
    if ($exec) { 493 } else { 420 }   # 0755 or 0644
}
# text files that run on Linux/macOS must have Unix line endings, whatever git did on this Windows checkout
function Copy-UnixText([string]$from, [string]$to) {
    $text = [IO.File]::ReadAllText($from) -replace "`r`n", "`n"
    [IO.File]::WriteAllText($to, $text, (New-Object Text.UTF8Encoding $false))
}
function New-UnixZip([string]$srcDir, [string]$zipPath, [string]$topName) {
    $base = (Get-Item $srcDir).FullName.TrimEnd('\')
    $zip = [IO.Compression.ZipFile]::Open($zipPath, 'Create')
    try {
        foreach ($f in Get-ChildItem $srcDir -Recurse -File -Force) {
            $entry = $zip.CreateEntry("$topName/" + $f.FullName.Substring($base.Length + 1).Replace('\', '/'), 'Optimal')
            $attr = [uint32](([uint32](Get-UnixMode $f.Name) -bor 0x8000) * 65536)   # Unix mode in the upper 16 bits, regular file
            $entry.ExternalAttributes = [BitConverter]::ToInt32([BitConverter]::GetBytes($attr), 0)
            $in = [IO.File]::OpenRead($f.FullName); $out = $entry.Open()
            try { $in.CopyTo($out) } finally { $out.Dispose(); $in.Dispose() }
        }
    } finally { $zip.Dispose() }
}
# the icon of a macOS app (.icns): PNG pictures of several sizes in one file
function New-Icns([string]$png, [string]$out) {
    Add-Type -AssemblyName System.Drawing
    $src = [Drawing.Image]::FromFile($png)
    $parts = New-Object System.Collections.Generic.List[object]
    foreach ($e in @(@('ic07', 128), @('ic08', 256), @('ic09', 512), @('ic10', 1024))) {
        $bmp = New-Object Drawing.Bitmap $e[1], $e[1]
        $g = [Drawing.Graphics]::FromImage($bmp); $g.InterpolationMode = 'HighQualityBicubic'; $g.SmoothingMode = 'HighQuality'; $g.DrawImage($src, 0, 0, $e[1], $e[1]); $g.Dispose()
        $ms = New-Object IO.MemoryStream; $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
        $parts.Add(@($e[0], $ms.ToArray()))
    }
    $src.Dispose()
    function BigEndian([int]$v) { $b = [BitConverter]::GetBytes($v); [Array]::Reverse($b); $b }
    $total = 8; foreach ($x in $parts) { $total += 8 + $x[1].Length }
    $fs = [IO.File]::Create($out)
    try {
        $fs.Write([Text.Encoding]::ASCII.GetBytes('icns'), 0, 4); $fs.Write((BigEndian $total), 0, 4)
        foreach ($x in $parts) {
            $fs.Write([Text.Encoding]::ASCII.GetBytes($x[0]), 0, 4); $fs.Write((BigEndian (8 + $x[1].Length)), 0, 4); $fs.Write($x[1], 0, $x[1].Length)
        }
    } finally { $fs.Dispose() }
}
function New-UnixTgz([string]$srcDir, [string]$tgzPath, [string]$topName) {
    $base = (Get-Item $srcDir).FullName.TrimEnd('\')
    $file = [IO.File]::Create($tgzPath)
    $gz = New-Object IO.Compression.GZipStream($file, [IO.Compression.CompressionLevel]::Optimal)
    $tar = [Formats.Tar.TarWriter]::new($gz, [Formats.Tar.TarEntryFormat]::Pax, $false)
    try {
        foreach ($f in Get-ChildItem $srcDir -Recurse -File -Force) {
            $entry = [Formats.Tar.PaxTarEntry]::new([Formats.Tar.TarEntryType]::RegularFile, ("$topName/" + $f.FullName.Substring($base.Length + 1).Replace('\', '/')))
            $entry.Mode = [IO.UnixFileMode](Get-UnixMode $f.Name)
            $entry.DataStream = [IO.File]::OpenRead($f.FullName)
            $tar.WriteEntry($entry)
            $entry.DataStream.Dispose()
        }
    } finally { $tar.Dispose(); $gz.Dispose(); $file.Dispose() }
}

Write-Host "== Plugins: one package per folder in .\plugins and system (Windows zip, Linux tar.gz, macOS zip) to unpack into the program's plugin folder"
foreach ($dir in $(if ($Quick) { @() } else { Get-ChildItem (Join-Path $root 'plugins') -Directory })) {
    $proj = Get-ChildItem $dir.FullName -Filter *.csproj | Select-Object -First 1
    if (-not $proj) { continue }
    $pjson = Get-Content (Join-Path $dir.FullName 'plugin.json') -Raw | ConvertFrom-Json
    foreach ($rid in 'win-x64', 'linux-x64', 'osx-arm64', 'osx-x64') {
        $pstage = Join-Path $rel "pstage\$($pjson.id)"
        dotnet publish $proj.FullName -c Release -r $rid --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o $pstage
        if ($LASTEXITCODE) { throw "publish plugin $($pjson.id) $rid failed" }
        Copy-Item (Join-Path $dir.FullName 'README.md') $pstage
        $manifest = Get-Content (Join-Path $dir.FullName 'plugin.json') -Raw
        # the source manifest names the Windows program (.exe); on Linux and macOS the file has no extension
        if ($rid -ne 'win-x64') { $manifest = $manifest -replace '\.exe"', '"' }
        [IO.File]::WriteAllText((Join-Path $pstage 'plugin.json'), $manifest, (New-Object Text.UTF8Encoding $false))
        $base = "$rel\BibleStudy-Plugin-$($pjson.id)-$($pjson.version)"
        switch ($rid) {
            'win-x64'   { [IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $rel 'pstage'), "$base-Windows.zip", 'Optimal', $false) }
            'linux-x64' { New-UnixTgz $pstage "$base-Linux-x64.tar.gz" $pjson.id }
            default     { New-UnixZip $pstage "$base-macOS-$($rid.Split('-')[1]).zip" $pjson.id }
        }
        Remove-Item -LiteralPath (Join-Path $rel 'pstage') -Recurse -Force
    }
}

Write-Host "== Linux and macOS packages (made on Windows, not tested by the build)"
foreach ($rid in 'linux-x64', 'osx-arm64', 'osx-x64') {
    $u = Join-Path $rel "unix-$rid\BibleStudy"
    dotnet publish "$root\src\BibleStudy.App\BibleStudy.App.csproj" -c Release -r $rid --self-contained true -p:Version=$Version -p:DebugType=none -o $u
    if ($LASTEXITCODE) { throw "publish app $rid failed" }
    dotnet publish "$root\src\BibleStudy.Mcp\BibleStudy.Mcp.csproj" -c Release -r $rid --self-contained true -p:Version=$Version -p:DebugType=none -o "$u\mcp"
    if ($LASTEXITCODE) { throw "publish mcp $rid failed" }
    # macOS treats a file called "BibleStudy.App" like an application bundle (".app") and kills it: the start file is just "BibleStudy"
    Move-Item (Join-Path $u 'BibleStudy.App') (Join-Path $u 'BibleStudy')
    Copy-Item "$root\LICENSE", "$root\THIRD-PARTY-NOTICES.md" $u
    if ($rid -like 'linux*') {
        Copy-UnixText "$root\packaging\linux\README-Linux.txt" (Join-Path $u 'README-Linux.txt')
        New-UpdatePack $u $rid
        if (-not $Quick) { New-UnixTgz $u "$rel\BibleStudy-Linux-x64-$Version.tar.gz" 'BibleStudy' }
    } else {
        # a real application "BibleStudy.app" (own name and icon in the Dock and the menu bar, no Terminal window): the program files go into
        # Contents\MacOS, next to it the icon and the description; the folder of the zip holds the app, the set-up script and the readme
        $pkg = Join-Path $rel "unix-$rid\pkg"
        $contents = Join-Path $pkg 'BibleStudy.app\Contents'
        New-Item -ItemType Directory -Force (Join-Path $contents 'Resources') | Out-Null
        Move-Item $u (Join-Path $contents 'MacOS')
        New-Icns "$root\src\BibleStudy.App\Assets\app.png" (Join-Path $contents 'Resources\BibleStudy.icns')
        $plist = [IO.File]::ReadAllText("$root\packaging\macos\Info.plist").Replace('{VERSION}', $Version) -replace "`r`n", "`n"
        [IO.File]::WriteAllText((Join-Path $contents 'Info.plist'), $plist, (New-Object Text.UTF8Encoding $false))
        Copy-Item "$root\LICENSE", "$root\THIRD-PARTY-NOTICES.md" $pkg
        Copy-UnixText "$root\packaging\macos\README-macOS.txt" (Join-Path $pkg 'README-macOS.txt')
        Copy-UnixText "$root\packaging\macos\Start-BibleStudy.command" (Join-Path $pkg 'Start-BibleStudy.command')
        New-UpdatePack $contents $rid
        if (-not $Quick) { New-UnixZip $pkg "$rel\BibleStudy-macOS-$($rid.Split('-')[1])-$Version.zip" 'BibleStudy' }
    }
    Remove-Item -LiteralPath (Join-Path $rel "unix-$rid") -Recurse -Force
}
Write-Host "== Android app (APK), signed with the key of the app"
# every release carries it: the Android app updates itself from the newest release that has one (1.9.15 to 1.9.17 went out without it,
# and the phones stayed on 1.9.14). The key stays on this computer; without it there is no APK, and that is said loudly.
$androidProject = "$root\src\BibleStudy.Android\BibleStudy.Android.csproj"
$androidArgs = @()
if ($Beta) {
    # a test version: one code above the project's, its own number; the project file stays as it is
    $code = [int]([regex]::Match([IO.File]::ReadAllText($androidProject), '<ApplicationVersion>(\d+)</ApplicationVersion>').Groups[1].Value) + 1
    $androidArgs = @("-p:Version=$Version", "-p:ApplicationDisplayVersion=$Version", "-p:ApplicationVersion=$code")
} elseif (-not $BetaChannel -and -not ([IO.File]::ReadAllText($androidProject) -match "<Version>$([regex]::Escape($Version))</Version>")) { throw "the Android project does not carry version $Version (<Version> in $androidProject)" }
$keystore = Join-Path $env:USERPROFILE '.biblestudy-android\biblestudy.keystore'
if ($BetaChannel) { Write-Host 'Beta channel: no APK (the phones stay on the full releases)' }
elseif (Test-Path $keystore) {
    $apkOut = Join-Path $rel 'android'
    dotnet publish $androidProject -c Release -p:DebugType=none @androidArgs -o $apkOut
    if ($LASTEXITCODE) { throw 'publish android failed' }
    $apk = Get-ChildItem $apkOut -Filter '*-Signed.apk' | Select-Object -First 1
    if (-not $apk) { throw 'no signed APK was made' }
    Move-Item $apk.FullName "$rel\BibleStudy-Android-$Version.apk"
    Remove-Item -LiteralPath $apkOut -Recurse -Force
} else { Write-Warning "No Android key in $keystore : this release has no APK, phones with Android get no update" }

Remove-Item -LiteralPath (Join-Path $rel 'stage') -Recurse -Force
if ($Beta) {
    Write-Host "== Test version: one local update file instead of the lists and packs (they must not reach a release)"
    dotnet "$root\tools\BibleStudy.UpdatePack\bin\Release\net10.0\BibleStudy.UpdatePack.dll" bundle $rel $Version "$rel\BibleStudy-Beta-$Version.bsupdate"
    if ($LASTEXITCODE) { throw 'bundling the update file failed' }
    Get-ChildItem $rel -File | Where-Object { $_.Name -like 'BibleStudy-Update-*' -or $_.Name -like 'BibleStudy-Pack-*' } | Remove-Item -Force
}
if (-not $Quick) { Remove-Item -LiteralPath (Join-Path $rel 'setup'), $payload -Recurse -Force }
Get-ChildItem $rel -File | Where-Object { $_.Name -ne 'SHA256SUMS.txt' } | ForEach-Object { '{0}  {1}' -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name } | Set-Content "$rel\SHA256SUMS.txt"
Get-ChildItem $rel -File | ForEach-Object { '{0,-40} {1,8:N1} MB' -f $_.Name, ($_.Length / 1MB) }
