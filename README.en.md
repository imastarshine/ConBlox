# ConBlox

[Русский](README.md) · English

A Windows overlay for Roblox. Check friends, keep notes for a game, open a browser or pin performance stats without leaving the game.

Current source version is **0.8.0** for Windows x64.

![Friends widget with sample data](docs/screenshots/friends.png)

## Run

Download the ZIP from [Releases](https://github.com/imastarshine/ConBlox/releases), extract the whole folder and run `ConBlox.exe`. Keep its DLLs and `tools` folder beside it.

You need the .NET 10 Desktop Runtime for Windows x64 and Microsoft Edge WebView2 Runtime. ConBlox stays in the notification area. Press **Ctrl + Shift + Space** to open or dismiss the overlay. Double-click the tray icon to preview it without Roblox running.

## Music and game guides

![Bee Swarm guide and Windows player with sample metadata](docs/screenshots/guides-music.png)

**Music** follows the current Windows media session. It shows the source, track, artist, artwork and timeline when available. Use the previous, play/pause and next buttons or click the keyboard icon to assign in-game shortcuts. Pin the player to display its cover and text in the click-through HUD. Support depends on the media app.

Open **Game guides** to customize the built-in Bee Swarm Simulator example, import a file or build a page with headings, tips, checklist tasks and images. Enter a Place ID to match a game, or leave it blank for a general guide. **Export** bundles the page and original images in a single `.conblox.json` file. Checklist progress stays local. See the [guide format and HUD fields](docs/guide.en.md#game-guides).

## Friends and notifications

Sign in to Roblox Player. In ConBlox, open **Profile**, choose **Roblox Player (local session)** and click **Connect / refresh**. The embedded browser then uses the same account.

The friends list has search, online and in-game filters, and favorites. Hover over a row to see the username and full activity text. The profile button opens Roblox, where joining depends on the friend's settings.

When a friend goes online or starts a game, a small ConBlox window appears above the game. It shows the avatar, name and activity, works with the overlay closed, and does not take focus or intercept clicks. Choose a corner under **Notifications → Popup position**.

![Notification preview](docs/screenshots/notification.png)

Presence refreshes every 30 seconds while notifications are enabled or the Friends widget is visible/pinned; the full friends list refreshes every five minutes. Friend notifications last 5.5 seconds and queue when several arrive together. The first snapshot after connecting stays quiet. Activity details depend on Roblox privacy settings and API availability.

## Browser HUD page

Select Browser in the HUD editor and click the pencil or **Edit**. Enter a page in **HUD page URL** and click **Open page** to preview it. **Use current tab** copies the active browser tab's address.

**Apply** keeps the change in the current edit; **Done** or **Save to menu** saves the layout. The URL belongs to that game's layout and stays independent of normal browser tabs. Without a selected game, it becomes the default. Leave it empty to follow the active tab. **Cancel** restores the previous page.

## Remove a HUD widget

Select a widget in the HUD editor and click **Remove** on the toolbar or press **Delete**. Right-click for **Edit…** and **Remove from HUD**. Double-click opens properties, which also has a removal button.

Removal unpins the widget and keeps its saved settings. **Ctrl+Z** restores it and its selection. **Done** or **Save to menu** saves removal; the editor's **Cancel** discards it. Delete in a text field does not remove a widget.

## Updates

ConBlox checks GitHub releases at startup and every six hours. When a newer version is available, a notification appears and **Overlay → Updates** offers **Download & restart**. Updates is also available from the tray menu.

The ConBlox repository is public, so updates work without a GitHub login. For private repositories, enable **Use saved GitHub sign-in for private releases**. It uses an existing Git / Git Credential Manager login without opening sign-in prompts or storing a token. This option is off by default. Missing access, an unavailable repository or a network failure skips the check without a popup error.

Download and installation start after you click the button. ConBlox verifies the archive SHA-256 and application version, saves notes and restarts through a separate installer. Previous files are backed up under `%LOCALAPPDATA%\ConBlox\Updates` and restored if file replacement fails. Preferences and notes in the data folder stay in place.

## Other tools

- Pin and edit a HUD with FPS, frame timing, CPU, RAM and game information.
- Keep notes and bookmarks for each game.
- Browse game details, public servers and badges.
- Use timers, speedrun splits and an OCR translator.
- Edit supported local Roblox settings with backups.

The [full guide](docs/guide.en.md) covers shortcuts, HUD editing, browser tabs, themes and the settings editor.

## Local data and account access

ConBlox stores preferences and notes in `%LOCALAPPDATA%\ConBlox`. Player sync reads `%LOCALAPPDATA%\Roblox\LocalStorage\RobloxCookies.dat` through Windows data protection for the current user. The session credential goes only to Roblox over HTTPS; it is not written to ConBlox preferences, the data cache or reports.

The embedded browser receives a Secure, HttpOnly session cookie. ConBlox removes the imported cookie when sync is disabled, the account changes or the app shuts down normally. A separate browser login is also available in Profile.

Translation sends selected text to MyMemory after opt-in. Use windowed or borderless Roblox. Exclusive fullscreen, Shift Lock, ETW and OCR behavior depend on the Windows environment.

## Build and checks

```powershell
dotnet restore ConBlox.csproj -r win-x64
dotnet publish ConBlox.csproj -c Release -r win-x64 --no-restore --self-contained false -o dist/ConBlox
```

```powershell
.\dist\ConBlox\ConBlox.exe --data-test
.\dist\ConBlox\ConBlox.exe --test
.\dist\ConBlox\ConBlox.exe --media-test
.\dist\ConBlox\ConBlox.exe --update-test
```

`--data-test` checks the API cache, subscriptions, request coalescing, scheduling, presence changes and a synthetic Windows-protected session. `--test` checks the interface in a temporary profile. Add `--online` for public Roblox API and WebView2 checks.

`--update-test` covers release access, checksums, archive paths, installation and rollback. Add `--helper` to test the separate installer startup without replacing the app.

The [full guide](docs/guide.en.md#build-and-test) also describes the optional Player session checks. The shared API layer is in `ApiData.cs` at the repository root.

ConBlox includes [Intel PresentMon 2.6.1](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.1) with its [license](tools/PresentMon.LICENSE.txt).
