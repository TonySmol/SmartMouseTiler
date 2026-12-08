param(
    [switch]$Verify
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$sourceDir = Join-Path $root 'src'
$targetPath = Join-Path $root 'script.ps1'
$names = @('SmartMouseTiler.Core.cs', 'SmartMouseTiler.Interop.cs', 'SmartMouseTiler.Engine.cs')
$baseline = Join-Path $PSScriptRoot 'ScriptTemplate.bin'
function Read-Utf8([string]$Path) { return [IO.File]::ReadAllText($Path, (New-Object Text.UTF8Encoding($false, $true))) }
function Read-Template([string]$Path) {
    $bytes = [IO.File]::ReadAllBytes($Path)
    if ($bytes.Length -lt 12 -or [Text.Encoding]::ASCII.GetString($bytes, 0, 4) -cne 'PFX1') { throw 'Invalid script template.' }
    $prefixLength = [BitConverter]::ToInt32($bytes, 4)
    $headerLength = [BitConverter]::ToInt32($bytes, 8)
    $prefix = [Text.Encoding]::UTF8.GetString($bytes, 12, $prefixLength)
    $header = [Text.Encoding]::UTF8.GetString($bytes, 12 + $prefixLength, $headerLength)
    $suffix = [Text.Encoding]::UTF8.GetString($bytes, 12 + $prefixLength + $headerLength, $bytes.Length - 12 - $prefixLength - $headerLength)
    return @($prefix, $header, $suffix)
}
function Get-CSharpBody([string]$Path) {
    $text = (Read-Utf8 $Path) -replace "`r*`n", "`r`n"
    $pattern = '(?s)^using [^\r\n]+\r\n(?:using [^\r\n]+\r\n)*\r\nnamespace SmartMouseTiler\r\n\{\r\n(.*)\r\n\}\r\n?$'
    $match = [regex]::Match($text, $pattern)
    if (-not $match.Success) { throw "Invalid source partition envelope: $Path" }
    return $match.Groups[1].Value
}
$templateParts = Read-Template $baseline
$scriptPrefix = $templateParts[0].TrimStart([char]0xFEFF)
$commonHeader = $templateParts[1]
$scriptSuffix = @'
"@

# Portable policy: SMT_HOME pins the config folder to THIS script's folder.
# The engine is compiled in memory here, so without this hint it would see
# powershell.exe (System32) as its home and keep storage disabled.
try {
    $env:SMT_HOME = $PSScriptRoot
    if (-not $env:SMT_HOME) {
        $env:SMT_HOME = Get-Location -PSProvider FileSystem | Select-Object -First 1 | ForEach-Object { $_.Path }
    }
} catch { }

try {
    Add-Type -TypeDefinition $CSharpCode -ReferencedAssemblies @("System.Windows.Forms", "System.Drawing") -ErrorAction Stop
    [SmartMouseTiler.Program]::Main()
} catch {
    $startupError = $_.Exception.ToString()
    # Portable policy: the startup log is written next to THIS script, never to
    # any profile or system folder. If the folder is read-only the log is
    # silently skipped and the error is still shown to the user.
    $directory = $env:SMT_HOME
    try {
        $log = Join-Path $directory 'startup.log'
        if ((Test-Path $log) -and (Get-Item $log).Length -ge 524288) { Move-Item $log ($log + '.1') -Force }
        [IO.File]::AppendAllText($log, ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss.fff') + ' ERROR ' + $startupError + [Environment]::NewLine), (New-Object Text.UTF8Encoding($false)))
    } catch { }
    try {
        Add-Type -AssemblyName System.Windows.Forms -ErrorAction Stop
        [Windows.Forms.MessageBox]::Show($startupError, 'SmartMouseTiler startup failed') | Out-Null
    } catch { }
    exit 1
}
'@
$scriptPrefix = $scriptPrefix -replace "`r*`n", "`r`n"
$commonHeader = $commonHeader -replace "`r*`n", "`r`n"
$scriptSuffix = "`r`n" + ($scriptSuffix -replace "`r*`n", "`r`n")

$bodies = @()
foreach ($name in $names) { $bodies += (Get-CSharpBody (Join-Path $sourceDir $name)) }
$bodyText = ($bodies -join '')
$code = $commonHeader + $bodyText + "`r`n}"
$output = ($scriptPrefix + $code + $scriptSuffix) -replace "`r*`n", "`r`n"
$utf8 = New-Object System.Text.UTF8Encoding($true)
$payload = $utf8.GetBytes($output)
$bytes = New-Object byte[] ($payload.Length + 3)
$bytes[0] = 0xEF; $bytes[1] = 0xBB; $bytes[2] = 0xBF
[Array]::Copy($payload, 0, $bytes, 3, $payload.Length)
if ($Verify) {
    $actual = [IO.File]::ReadAllBytes($targetPath)
    if ([Convert]::ToBase64String($actual) -cne [Convert]::ToBase64String($bytes)) { throw 'script.ps1 differs from generated output.' }
    if ($actual.Length -lt 3 -or $actual[0] -ne 0xEF -or $actual[1] -ne 0xBB -or $actual[2] -ne 0xBF) { throw 'UTF-8 BOM missing.' }
    $sourceBlock = [Text.Encoding]::UTF8.GetString($bytes, 3, $bytes.Length - 3)
    $targetBlock = [Text.Encoding]::UTF8.GetString($actual, 3, $actual.Length - 3)
    if ($sourceBlock -cne $targetBlock) { throw 'Generated script verification failed.' }
    Write-Output ('OK sha256=' + (Get-FileHash -Algorithm SHA256 -Path $targetPath).Hash.ToLowerInvariant())
} else {
    [IO.File]::WriteAllBytes($targetPath, $bytes)
    Write-Output ('Generated ' + $targetPath)
}
