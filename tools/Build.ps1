param(
    # Portable policy: build artefacts stay inside the project tree (tools\..\build),
    # never in %LOCALAPPDATA% or on the system drive profile.
    [string]$BuildDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'build'),
    [switch]$Deliver
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
# 3.6.0-beta3 (аудит B25): партиции src\ генерируются из modules.txt
# ПЕРВЫМ делом (Build-Script/Test-NativeSafety ждут их; в поставке их нет).
# Проверка через $? (не $LASTEXITCODE: у PS-скрипта он $null).
& (Join-Path $PSScriptRoot 'New-Partitions.ps1')
if (-not $?) { throw 'Partition generation failed' }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw "Compiler missing: $csc" }
[IO.Directory]::CreateDirectory($BuildDirectory) | Out-Null
$flags = @('/nologo','/langversion:5','/warn:4','/warnaserror+')
function Compile([string[]]$Arguments) {
    & $csc @flags @Arguments
    if ($LASTEXITCODE -ne 0) { throw "csc failed: $LASTEXITCODE" }
}
$core = Join-Path $BuildDirectory 'Core.dll'
$coreSource = Join-Path $root 'src\SmartMouseTiler.Core.cs'
Compile @('/target:library', ('/out:' + $core), $coreSource)
Write-Output 'Core compile (no Forms/Drawing references): OK'
$totalPass = 0
foreach ($test in (Get-ChildItem -LiteralPath (Join-Path $root 'tests') -Filter '*Tests.cs' | Sort-Object Name)) {
    if ($test.Name -eq 'NativeTests.cs' -or $test.Name -eq 'LifecycleTests.cs') { continue }
    $exe = Join-Path $BuildDirectory ($test.BaseName + '.exe')
    Compile @('/target:exe', ('/out:' + $exe), ('/r:' + $core), $test.FullName)
    $output = & $exe
    $exitCode = $LASTEXITCODE
    $output | Write-Output
    if ($exitCode -ne 0) { throw ($test.Name + ' failed: ' + $exitCode) }
    foreach ($line in $output) { if ($line -match '^PASS=(\d+) FAIL=0$') { $totalPass += [int]$Matches[1] } }
}
Write-Output ('CORE_TOTAL PASS=' + $totalPass + ' FAIL=0')
$app = Join-Path $BuildDirectory 'SmartMouseTiler.exe'
Compile @('/target:winexe', ('/out:' + $app), '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', $coreSource, (Join-Path $root 'src\SmartMouseTiler.Interop.cs'), (Join-Path $root 'src\SmartMouseTiler.Engine.cs'))
Write-Output 'Application compile (C# 5, warnings as errors): OK'
& (Join-Path $PSScriptRoot 'Build-Script.ps1')
& (Join-Path $PSScriptRoot 'Build-Script.ps1') -Verify
$tokens = $null; $parseErrors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'script.ps1'), [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count -gt 0) { throw ($parseErrors | Out-String) }
$assignment = $ast.Find({ param($node) $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -eq '$CSharpCode' }, $true)
if ($null -eq $assignment) { throw 'CSharpCode assignment not found' }
$evaluatedCode = & ([ScriptBlock]::Create($assignment.Extent.Text + '; $CSharpCode'))
$embedded = Join-Path $BuildDirectory 'Embedded.cs'
[IO.File]::WriteAllText($embedded, $evaluatedCode, (New-Object Text.UTF8Encoding($true)))
Compile @('/target:library', ('/out:' + (Join-Path $BuildDirectory 'Embedded.dll')), '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', $embedded)
Add-Type -TypeDefinition $evaluatedCode -ReferencedAssemblies @('System.Windows.Forms','System.Drawing') -ErrorAction Stop
Write-Output 'Generated PowerShell evaluated CSharpCode: csc + Add-Type OK (Main not called)'
if ($Deliver) {
    Copy-Item -LiteralPath $app -Destination (Join-Path $root 'SmartMouseTiler.exe') -Force
    Write-Output ('Delivered EXE sha256=' + (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $root 'SmartMouseTiler.exe')).Hash.ToLowerInvariant())
}
Write-Output 'BUILD_COMPLETE'
