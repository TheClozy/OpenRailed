param(
    [Parameter(Mandatory = $true)]
    [string]$Tag,
    [string]$ApkPath
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
    & python tools\Check-SourceBoundary.py
    if ($LASTEXITCODE -ne 0) { throw 'Source boundary check failed.' }

    & git tag -f $Tag
    if ($LASTEXITCODE -ne 0) { throw 'Failed to create git tag.' }

    & git push origin "refs/tags/$Tag" --force
    if ($LASTEXITCODE -ne 0) { throw 'Failed to push tag to origin.' }

    if ($ApkPath) {
        if (!(Test-Path -LiteralPath $ApkPath)) { throw "APK not found: $ApkPath" }
        $resolvedApk = (Resolve-Path -LiteralPath $ApkPath).Path
        $sha = (Get-FileHash -LiteralPath $resolvedApk -Algorithm SHA256).Hash.ToLowerInvariant()
        $shaFile = "$resolvedApk.sha256"
        "$sha  $(Split-Path -Leaf $resolvedApk)" | Set-Content -LiteralPath $shaFile -Encoding ascii

        & gh release upload $Tag $resolvedApk $shaFile --clobber
        if ($LASTEXITCODE -ne 0) { throw 'Failed to upload APK assets to GitHub Release.' }
    }

    Write-Output "Release $Tag triggered and updated."
} finally {
    Pop-Location
}
