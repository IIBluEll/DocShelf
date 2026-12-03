[CmdletBinding()]
param(
    [ValidatePattern('\A[0-9]+\.[0-9]+\.[0-9]+\z')]
    [string] $Version,

    [string] $IsccPath,

    [string] $WebView2BootstrapperPath
)

$ErrorActionPreference = 'Stop'

$repositoryRoot = Split-Path -Parent $PSScriptRoot
if (-not $Version) {
    $buildProperties = [xml](Get-Content -LiteralPath (Join-Path $repositoryRoot 'Directory.Build.props') -Raw)
    $Version = $buildProperties.Project.PropertyGroup.Version
}

if (-not $IsccPath) {
    $IsccPath = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
}
if (-not $IsccPath) {
    throw 'Install Inno Setup 7 and pass its ISCC.exe path with -IsccPath, or add it to PATH.'
}
$IsccPath = (Get-Item -LiteralPath $IsccPath).FullName

$outputPath = (New-Item -ItemType Directory -Path (Join-Path $repositoryRoot 'artifacts/installer') -Force).FullName
$buildPath = (New-Item -ItemType Directory -Path (Join-Path $outputPath ('build-' + [Guid]::NewGuid().ToString('N')))).FullName
$publishPath = Join-Path $buildPath 'publish'
$bootstrapperPath = Join-Path $buildPath 'MicrosoftEdgeWebview2Setup.exe'

try {
    if ($WebView2BootstrapperPath) {
        Copy-Item -LiteralPath $WebView2BootstrapperPath -Destination $bootstrapperPath
    }
    else {
        Invoke-WebRequest -UseBasicParsing -Uri 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' -OutFile $bootstrapperPath
    }

    $signature = Get-AuthenticodeSignature -LiteralPath $bootstrapperPath
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch '^CN=Microsoft Corporation(?:,|$)') {
        throw "The WebView2 bootstrapper does not have a valid Microsoft signature ($($signature.Status))."
    }

    Push-Location -LiteralPath $repositoryRoot
    try {
        dotnet publish src/DocShelf.Desktop/DocShelf.Desktop.csproj -c Release -r win-x64 --self-contained true `
            -o $publishPath "-p:Version=$Version" -p:AssemblyTitle=DocShelf -p:Product=DocShelf -p:DebugType=None -p:DebugSymbols=false
        if ($LASTEXITCODE -ne 0) {
            throw "DocShelf publish failed with exit code $LASTEXITCODE."
        }
    }
    finally {
        Pop-Location
    }

    & $IsccPath "/DReleaseVersion=$Version" "/DPublishPath=$publishPath" "/DBootstrapperPath=$bootstrapperPath" `
        "/DOutputPath=$buildPath" (Join-Path $PSScriptRoot 'DocShelf.iss')
    if ($LASTEXITCODE -ne 0) {
        throw "Inno Setup failed with exit code $LASTEXITCODE."
    }

    $installerName = "DocShelf-$Version-win-x64-setup.exe"
    $builtInstaller = Join-Path $buildPath $installerName
    $hash = (Get-FileHash -LiteralPath $builtInstaller -Algorithm SHA256).Hash.ToLowerInvariant()
    $installerPath = Join-Path $outputPath $installerName
    Move-Item -LiteralPath $builtInstaller -Destination $installerPath -Force
    Set-Content -LiteralPath "$installerPath.sha256" -Value "$hash  $installerName" -Encoding Ascii
    Write-Output $installerPath
    Write-Output "$installerPath.sha256"
}
finally {
    $resolvedBuildPath = (Resolve-Path -LiteralPath $buildPath).ProviderPath
    if ((Split-Path -Parent $resolvedBuildPath) -eq $outputPath -and (Split-Path -Leaf $resolvedBuildPath) -match '\Abuild-[0-9a-f]{32}\z') {
        Remove-Item -LiteralPath $resolvedBuildPath -Recurse -Force
    }
}
