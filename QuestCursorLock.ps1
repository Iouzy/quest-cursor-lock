# Quest Cursor Lock - script version (no .exe needed).
# Compiles src/QuestCursorLock.cs on the fly and runs it. Start it with QuestCursorLock.bat.
# Settings are changed from the tray icon (right-click > Settings) and shared with the exe.
# https://github.com/Iouzy/quest-cursor-lock - MIT License

[CmdletBinding(PositionalBinding = $false)]
param(
    # Optional, for this run only: distance in pixels from each screen edge.
    [int]$Margin = -1,
    # Optional, for this run only: lock immediately on start ($true) or not ($false).
    [Nullable[bool]]$LockOnStart = $null,
    # Anything else is passed to the app as is (e.g. --settings, --all-monitors, --autostart).
    [Parameter(ValueFromRemainingArguments = $true)][string[]]$Rest
)

$ErrorActionPreference = 'Stop'

try {
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    $source = Join-Path $PSScriptRoot 'src\QuestCursorLock.cs'
    Add-Type -Path $source -ReferencedAssemblies System.Windows.Forms, System.Drawing

    $argList = @()
    if ($Margin -ge 0) { $argList += '--margin', "$Margin" }
    if ($LockOnStart -eq $true) { $argList += '--lock-on-start' }
    if ($LockOnStart -eq $false) { $argList += '--no-lock-on-start' }
    if ($Rest) { $argList += $Rest }

    # How "Start with Windows" launches the script (the app appends --autostart).
    $launch = "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$PSCommandPath`""
    [QuestCursorLock.App]::Run([string[]]$argList, $launch)
}
catch {
    Add-Type -AssemblyName System.Windows.Forms
    [System.Windows.Forms.MessageBox]::Show("Quest Cursor Lock failed to start:`n`n$($_.Exception.Message)", "Quest Cursor Lock") | Out-Null
}
