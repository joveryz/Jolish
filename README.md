# Jolish 🐈

Select text anywhere on Windows, press a hotkey, and get a translation — plus, for English you wrote, a polished version and a review book of your mistakes to go over every day.

Named after JoJo the cat: **Jo** + English / polish.

Powered by the official [GitHub Copilot SDK](https://github.com/microsoft/copilot-sdk), so it runs on your existing Copilot subscription.

## Features

- **One hotkey** (`Ctrl+Alt+Q` by default) works in any app; the result pops up next to the cursor, with the AI credits it used shown in the corner.
- **Chinese → English**: three versions in different tones — Formal, Casual, Concise.
- **English → Chinese**: a streamed translation; technical terms stay in English.
- **Polish & Review** (English, automatic): alongside the translation, a polished version with changes highlighted, and a list of issues (grammar, unnatural expressions, sentences worth reusing) explained in Chinese. Pick the ones you want and click **Save**.
- **Ask** (`Ctrl+Alt+W`): a chat window to ask how to write something in English, with follow-ups to refine the answer and the chat's credit usage shown.
- **Review book**: built-in **Review** window (tray → Review…, or double-click the tray cat) to browse, filter, search, edit, delete and mark entries as mastered, plus a **Flashcards** mode. Also exported as a markdown file grouped by grammar category and workplace scenario.
- Light / Dark theme (follows Windows by default), tray icon, start with Windows.

## Requirements

- Windows 10/11
- [.NET SDK](https://dotnet.microsoft.com/download) 10 or later (the one installed with Visual Studio works)
- A GitHub Copilot subscription and the GitHub Copilot CLI (`copilot`) on your `PATH` — needed once to sign in

## Getting started

### 1. Sign in (once)

Jolish keeps its Copilot credentials in its own folder, separate from your regular Copilot CLI sign-in. Run this in PowerShell and complete the browser sign-in:

```powershell
$env:COPILOT_HOME="$env:LOCALAPPDATA\Jolish\copilot"; $env:COPILOT_DISABLE_KEYTAR="1"; copilot login
```

The tray menu item **Copy sign-in command** copies the same command.

> The SDK's isolated mode doesn't use the system keychain, so the token is stored as a file under `%LOCALAPPDATA%\Jolish\copilot`, readable only by your Windows user. Don't sync or copy that folder.

### 2. Build and run

Double-click **`start.cmd`**. It stops any running Jolish, builds a Release version into `publish\`, and starts it.

Or from a terminal:

```powershell
dotnet run --project src\Jolish
```

### 3. Use it

1. Select text in any app.
2. Press `Ctrl+Alt+Q`.
3. For English, the polished version and issues appear below the translation. To save issues to the review book, keep the ones you want checked and click **Save** (nothing is saved otherwise).

To ask how to write something, press `Ctrl+Alt+W`, type your question (Chinese or English) and press Enter. Follow up in the same window; **New chat** starts over.

Right-click the tray cat for **Ask…**, **Review…**, **Open review.md**, **Settings…**, **Pause hotkey**, **Reconnect to Copilot** and **Exit**. Double-clicking the cat opens the Review window.

### Cross-platform app (preview: Windows + macOS)

`src/Jolish.Desktop` is the same app rebuilt with Avalonia so it also runs on macOS. It shares settings, sign-in and the review book with the Windows app; run only one of them at a time (both use the same hotkeys).

- **Windows**: double-click **`start-desktop.cmd`** (publishes into `publish-desktop\`), or `dotnet run --project src\Jolish.Desktop`.
- **macOS** (needs the .NET 10 SDK and the Copilot CLI): run `./build-mac.sh` in the repo. It builds `publish-mac/Jolish.app`, signs it ad hoc and starts it as a menu-bar app. Sign in with the command from the menu-bar item **Copy sign-in command**. Grant Jolish **Accessibility** (and **Input Monitoring** if asked) in System Settings → Privacy & Security, for the hotkeys and reading the selection; after a rebuild, remove the old Jolish entry and add it again.

Differences from the Windows app: the selection is always read by simulating copy (`Ctrl+C` / `⌘C`); the clipboard's text is restored afterwards, other clipboard content (e.g. images) is not. Clicking the tray icon doesn't open the Review window; use the tray menu.

## Settings

Saved in `%APPDATA%\Jolish\settings.json`:

| Setting | Notes |
|---|---|
| Model | Any model your account can use; a cheap, fast one is plenty. Usage is billed per token as GitHub AI Credits. |
| Hotkeys | Translate (`Ctrl+Alt+Q`) and Ask (`Ctrl+Alt+W`). Must include Ctrl, Alt or Win, and be different. |
| Theme | System / Light / Dark. |
| Review book folder | Defaults to a sibling `jolish-data` folder (a private git repo, synced automatically) if it exists, else `data\` in the Jolish repo (git-ignored), or `%LOCALAPPDATA%\Jolish\data` when run from elsewhere. |
| Start with Windows | |
| Prompt templates | Advanced; leave as-is to keep getting improved defaults. |

## Review book

```
jolish-data\           (or jolish\data\)
├── review.jsonl       source of truth, one entry per line
└── review.md          export, regenerated after every change — don't edit it
```

- Open **Review…** from the tray to browse, filter, search, edit, delete or mark entries as mastered (hidden unless "Show mastered"), or practise in **Flashcards** mode (Space shows the answer; 1 Again, 2 Got it, 3 Mastered).
- The model only analyzes the text; Jolish merges, deduplicates and renders the markdown itself.
- A repeated mistake increases its count once per day, so re-polishing a draft doesn't inflate it. A mastered mistake made again on a later day goes back into review.
- Entries keep your original sentences. This repo is public, so the review book must never be committed here: keep it in a **private** `jolish-data` repo cloned next to this one (`..\jolish-data`). When the review folder is a git repo, Jolish commits and pushes `review.jsonl` and `review.md` about 15 seconds after the last change (and on exit), so you can read `review.md` in the GitHub mobile app. Without it, Jolish uses the git-ignored `data\` folder.

## Privacy

- Selected text is sent to GitHub Copilot only when you press the hotkey.
- The log (`%LOCALAPPDATA%\Jolish\jolish.log`) records errors only — never selected text or model output.
- At most 4,000 characters are sent per request.

## Development

```powershell
dotnet build
dotnet test
```

| Path | Contents |
|---|---|
| `src/Jolish.Core` | Platform-independent: settings, prompts, language detection, word diff, review book, Copilot SDK client, review-repo sync |
| `src/Jolish` | Windows app (WPF): popup, Ask / Review / Settings windows, tray, themes, global hotkey, selection reading |
| `src/Jolish.Desktop` | Cross-platform app (Avalonia + SharpHook), Windows and macOS |
| `tests/Jolish.Tests` | Unit tests |
| `PLAN.md` | Design notes and decisions |

## Credits

The cat icon is the "Cat" emoji from [Fluent Emoji](https://github.com/microsoft/fluentui-emoji) by Microsoft, MIT license (see `src/Jolish/Assets/fluentui-emoji-LICENSE.txt`).
