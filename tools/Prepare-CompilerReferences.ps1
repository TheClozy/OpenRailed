param()

$ErrorActionPreference = 'Stop'
$workspace = Split-Path -Parent $PSScriptRoot
$packageRoot = Join-Path $env:USERPROFILE '.nuget\packages'
$referencePackage = Get-ChildItem -LiteralPath (Join-Path $packageRoot 'microsoft.netcore.app.ref') -Directory | Where-Object Name -like '9.*' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if (!$referencePackage) { throw 'Build a .NET 9 project to install its compiler reference pack.' }
$destination = Join-Path $workspace 'artifacts\loader-private\CompilerReferences'
[void](New-Item -ItemType Directory -Path $destination -Force)
Get-ChildItem -LiteralPath (Join-Path $referencePackage.FullName 'ref\net9.0') -Filter '*.dll' -File | Copy-Item -Destination $destination -Force
Copy-Item -LiteralPath (Join-Path $packageRoot 'fna.net\2.2.11.2602\lib\net9.0\FNA.NET.dll') -Destination $destination -Force
Copy-Item -LiteralPath (Join-Path $referencePackage.FullName 'LICENSE.TXT') -Destination (Join-Path $destination 'DotNet.LICENSE.txt') -Force
Copy-Item -LiteralPath (Join-Path $packageRoot 'fna.net\2.2.11.2602\LICENSE') -Destination (Join-Path $destination 'FNA.LICENSE.txt') -Force
$legacyPackage = Join-Path $packageRoot 'microsoft.netframework.referenceassemblies.net452\1.0.3'
$legacyDirectory = Join-Path $destination 'LegacyProfile'
[void](New-Item -ItemType Directory -Path $legacyDirectory -Force)
$legacySource = Join-Path $legacyPackage 'build\.NETFramework\v4.5.2'
Get-ChildItem -LiteralPath $legacySource -Filter '*.dll' -File | Copy-Item -Destination $legacyDirectory -Force
if (Test-Path -LiteralPath (Join-Path $legacySource 'Facades')) { Copy-Item -LiteralPath (Join-Path $legacySource 'Facades') -Destination $legacyDirectory -Recurse -Force }
$legacyLicense = Get-ChildItem -LiteralPath $legacyPackage -File | Where-Object Name -match '^LICENSE' | Select-Object -First 1
if ($legacyLicense) { Copy-Item -LiteralPath $legacyLicense.FullName -Destination (Join-Path $destination 'LegacyReferences.LICENSE.txt') -Force }
$archive = Join-Path $workspace 'artifacts\loader-private\CompilerReferences.zip'
$zipStream = [IO.File]::Open($archive, [IO.FileMode]::Create)
$zip = [IO.Compression.ZipArchive]::new($zipStream, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in Get-ChildItem -LiteralPath $destination -File -Recurse) {
        $relative = [IO.Path]::GetRelativePath($destination, $file.FullName).Replace('\','/')
        if ($relative.StartsWith('ResolverCore/') -or ($file.Extension -ne '.dll' -and $file.Name -notlike '*LICENSE*')) { continue }
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $relative, [IO.Compression.CompressionLevel]::Optimal)
    }
} finally {
    $zip.Dispose()
    $zipStream.Dispose()
}
Write-Output "Compiler reference archive: $archive"
