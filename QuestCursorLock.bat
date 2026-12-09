@echo off
rem Starts Quest Cursor Lock in the background (tray icon). Keep this file next to QuestCursorLock.ps1.
if not exist "%~dp0QuestCursorLock.ps1" (
    echo QuestCursorLock.ps1 was not found next to this file:
    echo %~dp0
    pause
    exit /b 1
)
start "" powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%~dp0QuestCursorLock.ps1"
