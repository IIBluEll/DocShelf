[CmdletBinding()]
param([string] $MakeAppxPath, [string] $MakePriPath)

$ErrorActionPreference = 'Stop'

if (-not $MakeAppxPath) {
    $sdkBin = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits/10/bin'
    $MakeAppxPath = Get-ChildItem -LiteralPath $sdkBin -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -as [version] } |
        Sort-Object { [version] $_.Name } -Descending |
        ForEach-Object { Join-Path $_.FullName 'x64/MakeAppx.exe' } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
        Select-Object -First 1
}
if (-not $MakeAppxPath) {
    throw 'Install the Windows SDK or specify its MakeAppx.exe with -MakeAppxPath.'
}
$MakeAppxPath = (Get-Item -LiteralPath $MakeAppxPath).FullName
if (-not $MakePriPath) {
    $MakePriPath = Join-Path (Split-Path -Parent $MakeAppxPath) 'MakePri.exe'
}
if (-not (Test-Path -LiteralPath $MakePriPath -PathType Leaf)) {
    throw 'Install MakePri.exe from the Windows SDK for UWP Managed Apps or specify it with -MakePriPath.'
}
$MakePriPath = (Get-Item -LiteralPath $MakePriPath).FullName

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$buildProperties = [xml](Get-Content -LiteralPath (Join-Path $repositoryRoot 'Directory.Build.props') -Raw)
$version = [version]$buildProperties.Project.PropertyGroup.Version
if ($version.Major -lt 1 -or $version.Major -gt 65535 -or $version.Minor -gt 65535 -or $version.Build -lt 0 -or $version.Build -gt 65535 -or $version.Revision -ge 0) {
    throw 'Use a three-part version in Directory.Build.props with a nonzero major and components at most 65535.'
}

$outputPath = (New-Item -ItemType Directory -Path (Join-Path $repositoryRoot 'artifacts/store') -Force).FullName
$buildPath = (New-Item -ItemType Directory -Path (Join-Path $outputPath ('build-' + [Guid]::NewGuid().ToString('N')))).FullName
$publishPath = Join-Path $buildPath 'publish'

try {
    Push-Location -LiteralPath $repositoryRoot
    try {
        dotnet publish src/DocShelf.Desktop/DocShelf.Desktop.csproj -c Release -r win-x64 --self-contained true `
            -o $publishPath -p:AssemblyTitle=DocShelf -p:Product=DocShelf -p:DebugType=None -p:DebugSymbols=false
        if ($LASTEXITCODE -ne 0) {
            throw "DocShelf publish failed with exit code $LASTEXITCODE."
        }
    }
    finally {
        Pop-Location
    }

    # Native NuGet dependencies can still supply PDBs when project symbols are disabled.
    Get-ChildItem -LiteralPath $publishPath -Recurse -File -Filter '*.pdb' | ForEach-Object {
        Remove-Item -LiteralPath $_.FullName
    }

    $manifestPath = Join-Path $PSScriptRoot 'store/AppxManifest.xml'
    $manifest = [xml](Get-Content -LiteralPath $manifestPath -Raw)
    $manifest.Package.Identity.SetAttribute('Version', "$version.0")
    $packageManifestPath = Join-Path $publishPath 'AppxManifest.xml'
    $manifest.Save($packageManifestPath)
    Copy-Item -LiteralPath (Join-Path $repositoryRoot 'LICENSE') -Destination $publishPath

    Add-Type -AssemblyName PresentationCore
    $iconPath = Join-Path $repositoryRoot 'src/DocShelf.Desktop/Assets/DocShelf.ico'
    $icon = [System.Windows.Media.Imaging.IconBitmapDecoder]::new([Uri]$iconPath, 'PreservePixelFormat', 'OnLoad')
    $largestFrame = $icon.Frames | Sort-Object PixelWidth -Descending | Select-Object -First 1
    $framesBySize = @{}
    foreach ($frame in $icon.Frames) {
        $framesBySize[$frame.PixelWidth] = $frame
    }
    $assetsPath = (New-Item -ItemType Directory -Path (Join-Path $publishPath 'Assets') -Force).FullName
    $logos = [ordered]@{ 'StoreLogo.png' = 50; 'Square150x150Logo.png' = 150; 'Square44x44Logo.png' = 44 }
    foreach ($size in 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256) {
        $logos["Square44x44Logo.targetsize-$size.png"] = $size
        $logos["Square44x44Logo.targetsize-${size}_altform-unplated.png"] = $size
        $logos["Square44x44Logo.targetsize-${size}_altform-lightunplated.png"] = $size
    }
    foreach ($logo in $logos.GetEnumerator()) {
        $source = $framesBySize[$logo.Value]
        if ($null -eq $source) {
            $source = $largestFrame
        }
        $transform = [System.Windows.Media.ScaleTransform]::new($logo.Value / $source.PixelWidth, $logo.Value / $source.PixelHeight)
        $bitmap = [System.Windows.Media.Imaging.TransformedBitmap]::new($source, $transform)
        $encoder = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
        $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
        $stream = [IO.File]::Create((Join-Path $assetsPath $logo.Key))
        try { $encoder.Save($stream) }
        finally { $stream.Dispose() }
    }

    $logoListPath = Join-Path $publishPath 'StoreIcons.resfiles'
    $logos.Keys | ForEach-Object { "Assets\$_" } | Set-Content -LiteralPath $logoListPath -Encoding Ascii
    $priConfigPath = Join-Path $PSScriptRoot 'store/priconfig.xml'
    $priPath = Join-Path $publishPath 'resources.pri'
    & $MakePriPath new /pr $publishPath /cf $priConfigPath /mn $packageManifestPath /of $priPath
    if ($LASTEXITCODE -ne 0) {
        throw "MakePri failed with exit code $LASTEXITCODE."
    }
    Remove-Item -LiteralPath $logoListPath

    $packageName = "DocShelf-$version-win-x64.msix"
    $builtPackage = Join-Path $buildPath $packageName
    & $MakeAppxPath pack /d $publishPath /p $builtPackage
    if ($LASTEXITCODE -ne 0) {
        throw "MakeAppx failed with exit code $LASTEXITCODE."
    }

    $packagePath = Join-Path $outputPath $packageName
    Move-Item -LiteralPath $builtPackage -Destination $packagePath -Force
    Write-Output $packagePath
}
finally {
    $resolvedBuildPath = (Resolve-Path -LiteralPath $buildPath).ProviderPath
    if ((Split-Path -Parent $resolvedBuildPath) -eq $outputPath -and (Split-Path -Leaf $resolvedBuildPath) -match '\Abuild-[0-9a-f]{32}\z') {
        Remove-Item -LiteralPath $resolvedBuildPath -Recurse -Force
    }
}
