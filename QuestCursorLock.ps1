# Quest Cursor Lock - script version (no .exe needed).
# Compiles src/QuestCursorLock.cs on the fly and runs it. Start it with QuestCursorLock.bat.
# https://github.com/Iouzy/quest-cursor-lock - MIT License

param(
    # Distance in pixels from each screen edge. Raise it if the cursor still escapes.
    [int]$Margin = 100,
    # Lock immediately on start.
    [bool]$LockOnStart = $true
)

$ErrorActionPreference = 'Stop'

try {
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    $source = Join-Path $PSScriptRoot 'src\QuestCursorLock.cs'
    Add-Type -Path $source -ReferencedAssemblies System.Windows.Forms, System.Drawing
    [QuestCursorLock.App]::Run($Margin, $LockOnStart)
}
catch {
    Add-Type -AssemblyName System.Windows.Forms
    [System.Windows.Forms.MessageBox]::Show("Quest Cursor Lock failed to start:`n`n$($_.Exception.Message)", "Quest Cursor Lock") | Out-Null
}
