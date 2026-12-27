# CodexSwitcher

[简体中文](README.zh-CN.md) · [Download for Windows](https://github.com/cwccwc3233/CodexSwitcher/releases/latest)

An unofficial, experimental Windows tray app for opening multiple Codex desktop profiles, switching windows and sharing local conversations and project groups. English and Simplified Chinese are built into one executable. The language follows your Windows UI on first launch. Click **中文** or **English** to switch and save your preference.

![English interface](preview-en.png)

## Before you start

**Use only accounts you control and are authorized to share data between.** Profiles have separate sign-in directories but share session files and SQLite storage. Chats, project paths and other local data may become visible across accounts. Do not mix work and personal data. Cloud permissions still apply.

1. Use Windows 10/11 x64 with NTFS junction support, .NET Framework 4.8, Windows PowerShell 5.1 and the OpenAI.Codex desktop package. Install 64-bit Python 3.10–3.14 in its default per-user or Program Files location.
2. Quit the desktop client and back up %USERPROFILE%\.codex and any existing %LOCALAPPDATA%\CodexProfilesCN folder. Try non-sensitive test projects first.
3. Extract the Windows ZIP, launch CodexSwitcher.exe and review the sharing prompt. The first row represents the default profile. Choose **Add account**, then **Open** and sign in through the official client.
4. **Switch** focuses an existing window. **Resume** tries to open the most recently updated local chat. Closing the manager hides it in the tray. Use the tray menu to stop syncing and quit.

## Limits and privacy

- The manager uses CODEX_HOME, CODEX_SQLITE_HOME and directory junctions. Every five seconds it checks local project settings and merges changes. Conflicting edits are retained for manual resolution. Deletions do not propagate reliably and removed projects may reappear. Restarting a client may be necessary to refresh the sidebar.
- These internal formats can change. Concurrent writes and stale caches can cause inconsistencies. Avoid editing one conversation in multiple windows. Closing an instance may forcibly stop its background processes. Save work first.
- The manager has no telemetry or upload endpoint. The official client uses its own network services and manages sign-in files, which may be stored unencrypted. Never publish runtime directories, credentials, chat files or backups.
- Quitting does not undo junctions or data merges. To restore a backup, first exit all clients. Never clear the contents of linked sessions, archived_sessions or thread-writer-locks folders in secondary profiles. Doing so could erase the originals.

## Build and test

Run build.cmd on Windows to compile dist\CodexSwitcher.exe with the .NET Framework C# compiler. The executable embeds sync.py. Run python -B test_sync.py for temporary database tests covering concurrent additions, independent edits and conflicts. No real accounts are used in those tests.

The executable is unsigned. Review the code and build locally if preferred. MIT licensed. Keep the LICENSE file when redistributing. This project is not affiliated with OpenAI and does not bundle its client or Python.
