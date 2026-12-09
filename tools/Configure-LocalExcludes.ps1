$ErrorActionPreference = 'Stop'
$taskRepo = Split-Path -Parent $PSScriptRoot
$taskExclude = & git -C $taskRepo rev-parse --git-path info/exclude
if ($LASTEXITCODE -ne 0) { throw 'Run this script from a Git checkout.' }
if (![IO.Path]::IsPathRooted($taskExclude)) { $taskExclude = Join-Path $taskRepo $taskExclude }
$taskPatterns = @('**/bin/','**/obj/','artifacts/','native/','*.dll','*.exe','*.apk','*.aab','*.so','*.jar','*.zip','*.xnb','*.bank','*.jks','*.keystore','.env','.env.*')
$taskExisting = if (Test-Path -LiteralPath $taskExclude) { [IO.File]::ReadAllLines($taskExclude) } else { @() }
[IO.File]::WriteAllLines($taskExclude, @($taskExisting | Where-Object { $_ -ne '.gitignore' }) + @($taskPatterns | Where-Object { $_ -notin $taskExisting }))
Write-Output 'Local Git exclusions configured.'
