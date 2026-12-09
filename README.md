# Quest Cursor Lock

Stops your PC mouse from escaping into Horizon OS when you use **Mixed Reality Link / Virtual Display** on a **Meta Quest 3 / 3S**.

A recent Virtual Display / Mixed Reality Link update lets the PC mouse leave the Windows desktop and control the Quest itself (other windows, the environment, sitting on chairs...). That's handy for work, but terrible for gaming: every time you flick the mouse toward an edge, it falls out of the game into the black void. The official toggle for it ("Computer Inputs") hasn't reached every headset yet, so there's often no way to turn it off.

**Quest Cursor Lock fixes it from the PC side.**

## How it works

The Quest only takes the mouse when the cursor reaches the edge of the Windows screen. Quest Cursor Lock keeps the cursor inside a box slightly smaller than your monitor (100 px from each edge by default), so it never touches the edge.

- Mouse movement is still delivered to games, so pushing against the limit keeps turning the camera (tested on cloud gaming in Chrome).
- It uses a low-level mouse hook plus `ClipCursor`, so the limit holds even when you flick the mouse hard.
- It locks to whichever monitor the cursor is on when you lock it, and adjusts itself if that monitor's resolution changes (e.g. a game going fullscreen).
- If a game confines the cursor to its own window inside the box, that stricter limit is left alone.

## Download & use

### Option A: `.exe` (easiest)
1. Grab `QuestCursorLock.exe` from [Releases](../../releases).
2. Run it. A shield icon appears in the tray and the cursor is locked.

The exe is built by GitHub Actions straight from `src/QuestCursorLock.cs` ([workflow](.github/workflows/build.yml)), and each release lists its SHA-256. It's not code-signed, so Windows SmartScreen may warn you: click **More info → Run anyway**. Some antivirus tools flag any app that uses a mouse hook. If you'd rather not run an exe, use option B.

### Option B: script (no exe)
1. Download the repo (**Code → Download ZIP**) and extract it.
2. Double-click `QuestCursorLock.bat`.

The script compiles the same C# source on the fly with Windows' built-in PowerShell, so you can read every line that runs.

### Controls
| Action | How |
|---|---|
| Lock / unlock | **Ctrl+Shift+Alt+L**, or double-click the tray icon |
| Quit | Right-click the tray icon → **Exit** |

Tray icon: 🛡️ shield = locked, plain window = free.

### Options
- Exe: `QuestCursorLock.exe --margin 50 --no-lock-on-start`
- Script: edit `$Margin` at the top of `QuestCursorLock.ps1`, or run `QuestCursorLock.ps1 -Margin 50 -LockOnStart $false`

If the cursor still escapes, raise the margin. If the box feels too small, lower it.

## Requirements
- Windows 10/11 (uses .NET Framework 4.x, which ships with Windows)
- Meta Quest 3 / 3S with Mixed Reality Link or Virtual Display

## Notes
- If your headset has the **Computer Inputs** toggle in Virtual Display settings, turning it off does the same thing natively and you don't need this.
- Lock the cursor while it's on the screen you're actually using. The lock applies to the monitor the cursor is on.
- Nothing is installed and nothing touches the network. Quit from the tray and everything goes back to normal.

## Português

Impede o rato do PC de sair do ecrã do Windows para o Horizon OS quando usas o Mixed Reality Link / Virtual Display no Quest 3/3S. Abre o `.exe` (ou o `QuestCursorLock.bat`), e o rato fica preso numa caixa 100 px mais pequena que o ecrã. **Ctrl+Shift+Alt+L** liga e desliga; para sair, clica com o botão direito no ícone da barra de tarefas → Exit.

## Releases

Releases are automatic: every push to `main` that changes `src/` builds the exe and publishes the next version (patch bump, e.g. `v1.0.0` → `v1.0.1`). Put `[minor]` or `[major]` in the commit's first line (the PR title, when squash-merging) for a bigger bump, or `[skip release]` to skip it. You can also run the **Build** workflow by hand (Actions → Build → Run workflow) and pick the bump, or push a `v*` tag yourself.

## License

[MIT](LICENSE)
