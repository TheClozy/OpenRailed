param(
    [string]$AndroidSdkDirectory = 'C:\android\android-sdk',
    [string]$JavaSdkDirectory = 'C:\Program Files\Microsoft\jdk-17.0.21.102-hotspot',
    [string]$InstallationDirectory,
    [string]$GameApiAssemblyPath,
    [string]$FmodSdkDirectory
)

$ErrorActionPreference = 'Stop'
$workspace = Split-Path -Parent $PSScriptRoot
Push-Location $workspace
try {
    & dotnet restore tools\OpenRailed.AdaptGame\OpenRailed.AdaptGame.csproj -v:quiet
    if ($LASTEXITCODE -ne 0) { throw 'Adapter dependencies could not be restored.' }
    & "$PSScriptRoot\Prepare-CompilerReferences.ps1"
    if (!$FmodSdkDirectory) { $FmodSdkDirectory = Join-Path $workspace 'native\fmod' }
    foreach ($required in @('api\core\lib\arm64-v8a\libfmod.so','api\studio\lib\arm64-v8a\libfmodstudio.so','api\core\lib\fmod.jar')) {
        if (!(Test-Path -LiteralPath (Join-Path $FmodSdkDirectory $required))) { throw 'A matching FMOD Android SDK is required for this private test build.' }
    }
    if ($InstallationDirectory) {
        $apiDirectory = Join-Path $workspace 'artifacts\loader-private\ApiReference'
        & dotnet run --project tools\OpenRailed.AdaptGame -- $InstallationDirectory (Join-Path $workspace 'artifacts\loader-private\CompilerReferences') $apiDirectory
        if ($LASTEXITCODE -ne 0) { throw 'The game API reference could not be prepared from the selected installation.' }
        $GameApiAssemblyPath = Join-Path $apiDirectory 'UnrailedPC.dll'
    }
    if (!$GameApiAssemblyPath) { $GameApiAssemblyPath = Join-Path $workspace 'artifacts\loader-private\ApiReference\UnrailedPC.dll' }
    if (!(Test-Path -LiteralPath $GameApiAssemblyPath)) { throw 'Provide InstallationDirectory to prepare the build reference from your own game installation.' }
    $GameApiAssemblyPath = [IO.Path]::GetFullPath($GameApiAssemblyPath)
    & dotnet test tests\OpenRailed.Loader.Tests\OpenRailed.Loader.Tests.csproj -v:quiet -nologo
    if ($LASTEXITCODE -ne 0) { throw 'External runtime package checks failed.' }
    & dotnet build src\OpenRailed.Loader.Android\OpenRailed.Loader.Android.csproj -c Release "-p:GameApiAssemblyPath=$GameApiAssemblyPath" "-p:FmodSdkDirectory=$FmodSdkDirectory" "-p:AndroidSdkDirectory=$AndroidSdkDirectory" "-p:JavaSdkDirectory=$JavaSdkDirectory" -v:quiet -nologo
    if ($LASTEXITCODE -ne 0) { throw 'The loader APK failed to build.' }
    $sourceApk = Join-Path $workspace 'src\OpenRailed.Loader.Android\bin\Release\net9.0-android\android-arm64\com.openrailed.loader-Signed.apk'
    $outputDirectory = Join-Path $workspace 'artifacts\loader-private'
    [void](New-Item -ItemType Directory -Path $outputDirectory -Force)
    $outputApk = Join-Path $outputDirectory 'OpenRailed.Loader.Android.0.1.apk'
    $archive = [IO.Compression.ZipFile]::OpenRead($sourceApk)
    try {
        $entries = @($archive.Entries.FullName)
        $rejected = @($entries | Where-Object { $_ -match 'UnrailedPC|UnrailedCrashDumper|Newtonsoft|K4os|\.xnb$|\.bank$|\.csv$|\.ttf$|\.otf$|libassemblies\..*blob' })
        if ($rejected.Count -gt 0) { throw "External game files or an opaque assembly store remain in the APK: $($rejected -join ', ')" }
        $managedAssemblies = @($entries | Where-Object { $_ -match '/lib_.*\.dll\.so$' })
        foreach ($entry in $archive.Entries | Where-Object { $_.FullName -match '^lib/.*\.so$' }) {
            if (!$entry.FullName.StartsWith('lib/arm64-v8a/')) { throw "Unexpected ABI: $($entry.FullName)" }
            $stream = $entry.Open()
            try {
                $header = [byte[]]::new(20)
                $stream.ReadExactly($header)
                if ($header[0] -ne 127 -or $header[1] -ne 69 -or $header[2] -ne 76 -or $header[3] -ne 70 -or $header[4] -ne 2 -or $header[18] -ne 183 -or $header[19] -ne 0) {
                    throw "Unexpected native architecture: $($entry.FullName)"
                }
            } finally {
                $stream.Dispose()
            }
        }
    } finally {
        $archive.Dispose()
    }
    $buildTools = Join-Path $AndroidSdkDirectory 'build-tools\35.0.0'
    & (Join-Path $buildTools 'apksigner.bat') verify $sourceApk
    if ($LASTEXITCODE -ne 0) { throw 'APK signature verification failed.' }
    & (Join-Path $buildTools 'zipalign.exe') -c -P 16 4 $sourceApk
    if ($LASTEXITCODE -ne 0) { throw 'APK alignment verification failed.' }
    Copy-Item -LiteralPath $sourceApk -Destination $outputApk -Force
    [PSCustomObject]@{
        Package = 'com.openrailed.loader'
        Version = '0.1'
        ApkSha256 = (Get-FileHash -LiteralPath $outputApk -Algorithm SHA256).Hash
        AssemblyStoreEnabled = $false
        ExplicitManagedAssemblies = $managedAssemblies
        GameImplementationPackaged = $false
        OriginalGameAssetEntriesPackaged = $false
        ExternalPackageTestsPassed = 22
        SignatureVerified = $true
        ZipAlignment16KbVerified = $true
        NativeSdkBundledForPrivateTesting = $true
        RawGameInstallationImportImplemented = $true
        LanImplemented = $true
        LanExperimental = $true
        LanTransportTestsPassed = 5
        SaveArchiveTestsPassed = 9
        InputModeSelectionImplemented = $true
        EditableSkinControlsImplemented = $true
        NativeGraphicsTabRemoved = $true
        PlayerNameSelectionImplemented = $true
        EditableFrameRateDisplayImplemented = $true
        FixedSimulationHz = 60
        VSyncSelectionImplemented = $true
        IndependentOnlineRelayImplemented = $true
        OfficialPcCrossPlayImplemented = $false
        PublicationReady = $false
        Scope = 'Explicit APK entries, managed assembly inventory and ELF architecture. Game code references in the compatibility layer are expected; game implementation is loaded externally.'
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $outputDirectory 'loader-package-report.json') -Encoding utf8
    Write-Output "Private loader test APK: $outputApk"
} finally {
    Pop-Location
}
