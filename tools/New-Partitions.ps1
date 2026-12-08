param(
    [switch]$Verify
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$modulesPath = Join-Path $root 'modules.txt'
$src = Join-Path $root 'src'

# 3.6.0-beta3 (аудит B25): генератор src\-партиций из modules.txt —
# единственного источника порядка. Восстанавливает сборочную цепочку
# (Build.ps1 / Build-Script.ps1 / Test-NativeSafety.py ждут
# src\SmartMouseTiler.{Core,Interop,Engine}.cs, которых в поставке нет).
# ВАЖНО (байтовая совместимость с каноническим script.ps1): тела модулей
# склеиваются БЕЗ разделителя — точно как генератор script.ps1. Склейка
# через "`n" давала 33 лишних перевода строк: -Verify падал на 159 строках
# косметического диффа.
function Read-Utf8([string]$Path) {
    return [IO.File]::ReadAllText($Path, (New-Object Text.UTF8Encoding($false, $true)))
}

function Get-CSharpBody([string]$Path) {
    $text = (Read-Utf8 $Path) -replace "`r*`n", "`n"
    $pattern = '(?s)^using [^\n]+\n(?:using [^\n]+\n)*\nnamespace SmartMouseTiler\n\{\n(.*)\n\}\n?$'
    $match = [regex]::Match($text, $pattern)
    if (-not $match.Success) {
        throw "Invalid source partition envelope: $Path"
    }
    return $match.Groups[1].Value
}

$core = New-Object System.Collections.Generic.List[string]
$interop = New-Object System.Collections.Generic.List[string]
$engine = New-Object System.Collections.Generic.List[string]
foreach ($raw in (Read-Utf8 $modulesPath).Replace("`r", "").Split("`n")) {
    $rel = $raw.Trim()
    if ($rel.Length -eq 0) { continue }
    if ($rel.StartsWith('#')) { continue }
    $path = Join-Path $root ($rel -replace '/', '\')
    if (-not (Test-Path -LiteralPath $path)) {
        throw ("modules.txt lists a missing file: " + $rel)
    }
    $body = Get-CSharpBody $path
    if ($rel -like 'Domain/*') {
        $core.Add($body)
    }
    elseif ($rel -like '*WindowSystem.cs') {
        $interop.Add($body)
    }
    else {
        $engine.Add($body)
    }
}
if ($core.Count -eq 0) { throw 'No Domain modules found in modules.txt' }
if ($interop.Count -ne 1) { throw ('Expected exactly one Interop module, got ' + $interop.Count) }
if ($engine.Count -eq 0) { throw 'No Engine modules found in modules.txt' }

$coreHeader = @'
using System;
using System.Collections.Generic;
'@
$interopHeader = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
'@
$engineHeader = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;
'@

# Тела — БЕЗ разделителя (см. комментарий в шапке): партиция = заголовок
# + bodies('') + закрывающая. Build-Script.ps1 извлекает тела тем же
# регулярным выражением и склеивает партиции тоже без разделителя —
# итоговый script.ps1 байт-в-байт совпадает с каноническим.
function Build-Partition([string]$Header, $Bodies) {
    $text = $Header + "`n`nnamespace SmartMouseTiler`n{`n" + ($Bodies -join '') + "`n}`n"
    return ($text -replace "`r*`n", "`r`n")
}

$parts = @{
    'SmartMouseTiler.Core.cs' = Build-Partition $coreHeader $core
    'SmartMouseTiler.Interop.cs' = Build-Partition $interopHeader $interop
    'SmartMouseTiler.Engine.cs' = Build-Partition $engineHeader $engine
}
$utf8 = New-Object Text.UTF8Encoding($false)
[IO.Directory]::CreateDirectory($src) | Out-Null
foreach ($name in @('SmartMouseTiler.Core.cs', 'SmartMouseTiler.Interop.cs', 'SmartMouseTiler.Engine.cs')) {
    $target = Join-Path $src $name
    $bytes = $utf8.GetBytes($parts[$name])
    if ($Verify) {
        if (-not (Test-Path -LiteralPath $target)) { throw ('Missing generated partition: ' + $name) }
        $actual = [IO.File]::ReadAllBytes($target)
        if ([Convert]::ToBase64String($actual) -cne [Convert]::ToBase64String($bytes)) { throw ('Partition differs from modules: ' + $name) }
        Write-Output ('OK ' + $name)
    }
    else {
        [IO.File]::WriteAllBytes($target, $bytes)
        Write-Output ('wrote ' + $name + ' lines=' + ($parts[$name] -split "`n").Count)
    }
}
