# ConBlox 0.8.0 for Windows x64

Extract the entire ZIP and run **ConBlox.exe**. The app lives in the notification area. It requires .NET 10 Desktop Runtime for Windows x64 and Microsoft Edge WebView2 Runtime.

## Windows music

Open the music note on the toolbar. ConBlox follows the current session selected by Windows. The source label identifies the player, which may be a browser. Hover for its application ID. Artwork, artist, timeline and available transport buttons depend on the session. A player that only outputs audio and does not share Windows media metadata cannot be identified here.

Click the keyboard icon to open **Overlay → Keybinds** filtered to Music. Previous track, Play / pause, Next track and Open Music start unassigned. Set **Game only** as needed. Use these keys with the overlay closed. The pinned HUD passes clicks through to the game.

Pin **Music** to show the cover with the track. Edit the HUD to select Compact or Full or use `{song}`, `{artist}`, `{source}` and `{playback}` in any text widget. Very small widgets hide the cover to leave space for text. ConBlox reads the current session while needed and keeps no playback history or artwork files.

## Game guides

Open the book icon or **Game → Guides**. Select the Bee Swarm Simulator sample and click **Customize** to save an editable copy. **+ New** starts a blank guide. Add a title and optional Place ID, then add, reorder and remove blocks. Use **Preview** before saving. Changing games during editing leaves the draft in the editor. Save before quitting.

When a game changes, a guide for its Place ID or root Place ID takes priority over a general guide unless you previously selected another applicable guide for that place. The selector also lets you browse other games. Check off tasks as you go, or reset the list with the circular arrow. Pin the **Game guides** window for an in-game summary. The `{guide}` field shows the title and `{tip}` shows the next task or first tip. Click a tip's own pin to keep it on screen. Click again to resume automatic selection.

**Export** saves a portable JSON document, including the original bytes and metadata of any pictures. **Import** opens a new draft for review. Each saved page has its own local progress, excluded from exports. ConBlox stores guides with preferences in the local database. No scripts or external image locations are evaluated.

Save UTF-8 JSON with a `.conblox.json` extension to author a guide outside the app. A Place ID of 0 matches all games. The following file is a minimal example.

```json
{
  "version": 1,
  "title": "Field notes",
  "placeId": 1537690962,
  "blocks": [
    { "kind": "heading", "text": "Before leaving the hive" },
    { "kind": "task", "text": "Review active quests." },
    { "kind": "tip", "text": "Look for quests that share a field." }
  ]
}
```

The fourth block kind, `image`, takes a `text` caption (an empty string is allowed) and `image` containing base64 PNG or JPEG bytes. See the [complete illustrated file](bss.conblox.json) or [Russian example](bss.ru.conblox.json). Use 1–40 blocks, up to 80 characters for the title and 2,000 per block. Limits are 4 pictures, 3 MiB per picture, 6 MiB combined, 8,192 pixels per edge, 24 megapixels per picture and 9 MiB per guide.

## Browser

Use the plus button to open Roblox, or type a URL or search in the address bar. Middle-click a tab to close it. The history button lists pages from this session and can reopen a closed tab. Drag the empty title area to move the browser. The star saves bookmarks for the current game. Sign in directly on the Roblox website. WebView2 stores its own profile in %LOCALAPPDATA%\ConBlox\WebView.

## Browser HUD URL

Open the HUD editor, select Browser and click Edit (or its pencil button). **HUD page URL** accepts HTTP and HTTPS addresses; a bare domain is normalized to HTTPS. **Open page** previews or reloads the URL without leaving the editor. **Use current tab** takes the active normal browser tab's address.

**Apply**, closing the properties panel, **Done**, and **Save to menu** commit the pending valid URL with the layout. A game inherits the global HUD URL until it has its own saved layout. A fixed URL uses a separate WebView2 page with the same browser profile; switching or closing normal browser tabs does not change it. Leave the field empty to follow the active tab. Property Cancel, HUD Cancel, undo and redo restore the URL with the rest of the layout. Older layouts without a URL keep active-tab mode.

The HUD remains click-through in game. Change the address in the editor or use the normal browser for interactive browsing. Script/file URLs and addresses containing a username or password are rejected. Resetting positions and styles preserves the URL; Reset in the Browser properties panel restores the widget default.

## HUD widget actions

In the HUD editor, **Remove** on the bottom toolbar or **Delete** unpins the selected widget. Right-click a widget for Edit, Remove from HUD, Lock position and Bring to front. Double-click any part of the widget to open its properties. The properties panel also includes Remove from HUD.

Removal retains the saved widget configuration. Undo restores the widget and selection; redo removes it again. Save the layout with Done or Save to menu, or cancel the whole edit to discard removal. Delete is ignored by widget removal while a properties panel is open or a text field has focus. In-game HUD widgets stay click-through.

## Use the overlay

- Press **Ctrl + Shift + Space** to open or dismiss the overlay. Press **Esc** or click the backdrop to return to the game. With no Player running, double-click the tray icon for a preview.
- Open widgets from the bottom toolbar. Hover for names. Drag a title bar, resize from any edge or corner, or double-click the title to expand it.
- The pin opens the **HUD editor** for that widget. The pencil directly edits its in-game appearance. Closing the menu panel leaves the HUD in place. Click the highlighted pin again to unpin.
- Open the four-square icon to edit the entire HUD. **Widgets** toggles visibility. Drag a widget, use the arrow keys to nudge it or hold Alt while dragging to bypass snapping. Double-click or choose **Edit** for coordinates, size, colors, fields, background and opacity. Ctrl+Z and Ctrl+Y undo and redo. **Preview** hides editor controls until the next click. Drag the properties panel by its title. **Apply** keeps edits in the current layout. **Done** saves the layout and exits the overlay, including changes in the open properties panel. **Save to menu** saves and returns to the overlay. **Cancel** in the panel reverts that panel's edits. **Cancel** on the editor toolbar discards the entire edit. Esc closes properties or preview first, then cancels the editor.
- Without a selected game, HUD edits become defaults for new games. HUD positions use the available travel distance along each axis. A widget at the right edge stays there when the game resizes.
- The tray menu provides **Roblox settings**, **Overlay settings** and **Quit**.

| Shortcut | Action |
|---|---|
| Ctrl + K | Commands while the overlay is open |
| Ctrl + Shift + Space | Toggle overlay |
| Ctrl + Shift + F7 | Toggle pinned widgets |
| Ctrl + Shift + F8 | Select a translation area |
| Ctrl + Shift + F9 | Start a run or record a split |
| Ctrl + Shift + F10 | Pause or resume a run |

## Customize

Open the gear icon. **Appearance** follows Windows app mode and accent color. Choose **Desktop** to use your current Windows wallpaper or **Choose image** to import a local picture. ConBlox saves a resized copy in its data folder. **Remove** clears that copy without changing the original. The wallpaper only appears when the overlay is open.

**Header** lets you type your own text or insert live fields into the top left, subtitle and top right. Clear any line to hide it. **Widgets** controls which game statistics and toolbar buttons are visible. The **Widgets** tab also controls density, toolbar alignment and icon size. Right-click a toolbar icon to move it. **Keybinds** lets you assign actions, clear bindings with Backspace, check conflicts and scope shortcuts to the game. **Themes** saves named palettes and imports or exports JSON.
 
Use **Commands** to find session history, notifications, HUD editing and speedrun controls. In **Speedrun**, enter checkpoint names separated by commas. Start, then split at each checkpoint. The final split records a finish and updates the personal best for this game and route. The speedrun HUD shows elapsed time, the current stage and the delta to the previous best.

In **Performance**, click the pencil to select Inline, Compact or Debug and customize the template. FPS comes from Intel PresentMon. If Windows denies ETW access, use **Enable ETW** with Roblox running to request elevation for PresentMon only. Never run the whole overlay as administrator. Unsupported readings show a dash.

## Roblox

Enter a Roblox game link or numeric Place ID under **Game**. **Auto-detection** in the Game widget uses only join and disconnect events, game identifiers and join time from the active desktop Player log.

**Connect Roblox Player:** sign in to the desktop Roblox client, open **Profile**, choose **Roblox Player (local session)** and click **Connect / refresh**. ConBlox reads `%LOCALAPPDATA%\Roblox\LocalStorage\RobloxCookies.dat` using Windows data protection for the current Windows user. The session credential is never saved in ConBlox preferences, data cache, reports or logs, and is sent only to Roblox over HTTPS. The embedded browser receives the same credential as a Secure, HttpOnly session cookie, so Roblox opens already signed in. The imported cookie is removed on disconnect, account changes and normal app shutdown. Switching accounts, logging out, a missing session file or an expired session clears account data and notification baselines. Disable profile sync to stop authenticated requests and clear the in-memory credential.

**ConBlox Browser** remains an alternative source in Profile if you prefer a separate browser login. Sign in on Roblox inside Browser and connect that source. While Player is the selected source, Browser follows the connected Player account. Public profile search does not change the connected account.

**Friends** shows avatars, display names, usernames, online status and the current game when Roblox shares it. Search or filter All / Online / Favorites / In game. Compact rows show the name and current activity; hover for the username and full text. The profile button beside Refresh opens connection settings. The two notification switches have extra spacing. Favorites belong to the connected account. The profile button opens Roblox, where joining is available if the friend allows it. **Game notifications** and **Online notifications** can be toggled separately. The global Friends switch is in the notification inbox (bell).

Friend status refreshes every 30 seconds while notifications are enabled or the Friends widget is visible/pinned; the full paginated friend list refreshes every five minutes. Minimal two-line notifications show the friend’s avatar, name and game in a separate ConBlox window above the game, including with the overlay closed. The window stays on top, never activates, ignores clicks and does not use Windows notification banners. The default corner is bottom right; choose any of the four corners under the bell → Popup position. Cards dismiss automatically after a few seconds. There are no extra category labels on the card. If an avatar arrives late, the visible card updates from the shared image cache. Multiple notifications queue instead of replacing each other. The first snapshot, reconnects and error recovery establish a quiet baseline. Moving between places within the same game does not create another game notification. Hidden activity is shown without inventing a game title. Roblox privacy settings and API availability determine what can be displayed.

The signed-in account also supplies badge ownership when Roblox permits access. Stars track goals independently of earned badges. Missing and remaining counts require a successful check; unverified results are marked unknown. Visible/pinned badges refresh every five minutes. Local charts contain only recorded samples.

### Shared API and cache

Roblox modules use `Api.Fetch` or `AccountGet`, which go through the shared `ApiData` memory cache. The Roblox transport limits concurrent HTTP requests, applies timeouts and host-wide Retry-After, and refuses credential-bearing redirects. GitHub update checks share `ApiData` but use a separate transport restricted to the release API; credentials never follow CDN redirects. Identical concurrent requests share one task. Cache lifetimes depend on the resource: presence 25 seconds, servers 20 seconds, game data 45 seconds, users/friends/badges five minutes, thumbnails and Place-to-Universe lookup six hours. The cache holds up to 2,048 entries. Session-scoped data and pending replies are invalidated on disconnect or account changes; failed requests do not replace successful data.

`ApiData.TryGet` reads a snapshot and its timestamp without networking. `ApiData.Subscribe` returns a disposable subscription for data-change events; `Api.Subscribe` is the public-API convenience wrapper. `ApiData.Schedule` registers refresh cycles; the single app heartbeat calls `ApiData.Tick`. The game card subscribes to its shared game entry. Widgets use the same cached responses and do not create their own HTTP clients.

Open the wrench to edit supported values in %LOCALAPPDATA%\Roblox\GlobalBasicSettings_13.xml. Search by label or XML key. Hover for the original key. Undo individual edits using the arrow next to a changed field.

**Save** works while Player is closed. **Apply and restart** asks for confirmation, requests a regular shutdown, waits for Player to close and merges only edited fields into the latest file. It saves a backup next to the XML before replacing it. The **Launcher** tab offers Windows, Bloxstrap and Corestrap launch options and restore from backup. Rejoining the same server is not guaranteed. Backups may contain personal settings.

## Privacy and limitations

Local data is under %LOCALAPPDATA%\ConBlox. Notes and templates belong to the user. Game titles, web content, some Windows dialogs and existing notes may use their original languages. Translation uses local Windows OCR and sends only the selected text to MyMemory after opt-in. Screenshots are held in memory.

Use windowed or borderless Roblox Player. Exclusive fullscreen, Shift Lock, live ETW readings, game restarts and OCR depend on the Windows environment and require testing in a real session.

## Updates

Open **Overlay → Updates** or **Updates** in the tray menu. Automatic checks run at startup and every six hours. A newer stable Windows x64 release enables **Download & restart**; checks do not install anything on their own. Draft and prerelease versions are ignored.

For private releases, enable **Use saved GitHub sign-in for private releases**. This option is off by default and uses an existing Git / Git Credential Manager credential without prompting or persisting a token. An inaccessible repository, no published release or a network error skips the background check quietly. **Check now** refreshes metadata manually.

Downloads require a GitHub SHA-256 digest and matching application version. Only the expected release asset is accepted. Archives are size-limited; traversal paths, links, duplicate Windows filenames and recognized user-data paths and extensions are rejected. The helper starts from the update staging folder and acknowledges readiness before ConBlox closes. It waits for the original process to exit, backs up files, replaces release files and restarts ConBlox. A failed replacement restores the changed files. Backups and staging files remain under `%LOCALAPPDATA%\ConBlox\Updates`.

Run `ConBlox.exe --update-test` for isolated update tests. Add `--helper` to verify helper startup and its wait for the parent; the helper is cancelled before replacing the app. Add `--online` to read and download the latest release, using an existing GitHub login only if anonymous access is unavailable, verify it in a temporary folder, and remove that test data. The online test does not install or run the downloaded release.

## Build and test

~~~powershell
dotnet restore ConBlox.csproj -r win-x64
dotnet publish ConBlox.csproj -c Release -r win-x64 --no-restore --self-contained false -o dist/ConBlox
~~~

ConBlox.exe --test uses an isolated profile, a temporary settings copy if available and a mock target window. Add --online to exercise public Roblox APIs and WebView2. Check test.log and the PNG previews in the working directory.

[PresentMon 2.6.1](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.1) is included with its license in tools/PresentMon.LICENSE.txt.


Additional checks:

~~~powershell
ConBlox.exe --data-test
ConBlox.exe --media-test
ConBlox.exe --check-player-session
~~~

`--data-test` checks cache coalescing, TTL, invalidation of pending replies, subscriptions, scheduling, friend transitions, pagination and a synthetic Windows-protected session fixture. `--check-player-session` performs a read-only authenticated identity/friends/presence check using the Player session. Reports are `data-test.log` and `session-check.log`; the session report contains only success/failure and counts.

Add `--player-online` to `--test --online` to verify that an isolated WebView2 profile authenticates as the same Player account, with a Secure/HttpOnly session cookie. The imported cookie is removed after this test.

`--test` uses synthetic transport commands and metadata. `--media-test` is a read-only check of the actual Windows media manager. It logs field availability in `media-test.log`, without logging titles or source names or sending commands.

`ConBlox.exe --connect-player` enables Player sync and opens the overlay. The app version is shown in Profile, the window title and the tray tooltip.
