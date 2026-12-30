[CmdletBinding(DefaultParameterSetName = 'Register')]
param(
    [Parameter(ParameterSetName = 'Register')]
    [string] $EditorPath = (Join-Path $PSScriptRoot '..\bin\Release\net8.0-windows\REViceEditor.exe'),

    [Parameter(Mandatory, ParameterSetName = 'Remove')]
    [switch] $Remove
)

$ErrorActionPreference = 'Stop'
$extensions = '.mp4', '.mkv', '.mov'
$progId = 'REViceEditor.Video'
$classes = 'HKCU:\Software\Classes'
$applicationKey = Join-Path $classes $progId

if (-not $Remove) {
    $editor = Get-Item -LiteralPath $EditorPath
    if ($editor.PSIsContainer -or $editor.Name -ne 'REViceEditor.exe') {
        throw 'Specify a built REViceEditor.exe.'
    }
}

if (-not ('REViceEditor.ShellAssociations' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace REViceEditor {
    public static class ShellAssociations {
        [DllImport("shell32.dll")]
        public static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
    }
}
'@
}

if ($Remove) {
    foreach ($extension in $extensions) {
        $openWithKey = Join-Path $classes "$extension\OpenWithProgids"
        Remove-ItemProperty -LiteralPath $openWithKey -Name $progId -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $applicationKey) {
        Remove-Item -LiteralPath $applicationKey -Recurse
    }
}
else {
    $commandKey = Join-Path $applicationKey 'shell\open\command'
    New-Item -Path $commandKey -Force | Out-Null
    Set-Item -LiteralPath $applicationKey -Value 'REVice Editor'
    Set-Item -LiteralPath $commandKey -Value ('"{0}" "%1"' -f $editor.FullName)
    foreach ($extension in $extensions) {
        $openWithKey = Join-Path $classes "$extension\OpenWithProgids"
        if (-not (Test-Path -LiteralPath $openWithKey)) {
            New-Item -Path $openWithKey -Force | Out-Null
        }
        New-ItemProperty -LiteralPath $openWithKey -Name $progId -PropertyType String -Value '' -Force | Out-Null
    }
}

# SHCNE_ASSOCCHANGED
[REViceEditor.ShellAssociations]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)
