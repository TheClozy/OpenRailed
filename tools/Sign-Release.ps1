param(
    [Parameter(Mandatory)][string]$InputApk,
    [Parameter(Mandatory)][string]$OutputApk,
    [Parameter(Mandatory)][string]$KeyStore,
    [string]$KeyAlias = 'openrailed-release',
    [string]$AndroidBuildTools = 'C:/android/android-sdk/build-tools/35.0.0'
)

$ErrorActionPreference = 'Stop'
$taskInput = [IO.Path]::GetFullPath($InputApk)
$taskOutput = [IO.Path]::GetFullPath($OutputApk)
if ($taskInput.Equals($taskOutput, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $taskOutput)) { throw 'Choose a new output file. Existing APKs are never replaced.' }
if (!(Test-Path -LiteralPath $taskInput -PathType Leaf) -or !(Test-Path -LiteralPath $KeyStore -PathType Leaf)) { throw 'Provide an existing APK and release keystore.' }
if (!$env:OPENRAILED_SIGNING_PASSWORD) { throw 'Set OPENRAILED_SIGNING_PASSWORD in this process before signing.' }
$taskSigner = Join-Path $AndroidBuildTools 'apksigner.bat'
& $taskSigner sign --ks $KeyStore --ks-key-alias $KeyAlias --ks-pass env:OPENRAILED_SIGNING_PASSWORD --key-pass env:OPENRAILED_SIGNING_PASSWORD --out $taskOutput $taskInput
if ($LASTEXITCODE -ne 0) { throw 'APK signing failed.' }
& $taskSigner verify --verbose --print-certs $taskOutput
if ($LASTEXITCODE -ne 0) { throw 'Signed APK verification failed.' }
& (Join-Path $AndroidBuildTools 'zipalign.exe') -c -P 16 4 $taskOutput
if ($LASTEXITCODE -ne 0) { throw 'Signed APK alignment verification failed.' }
Get-FileHash -LiteralPath $taskOutput -Algorithm SHA256
