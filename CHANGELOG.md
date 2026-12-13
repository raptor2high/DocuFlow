# DocuFlow changelog

This log starts with the Settings redesign during MVP development. Add future entries at the bottom in the order they happen. For each change, record what was added, changed, or removed, what was checked, and what remains incomplete.

## 001 — Settings redesign

### What changed and works now

- Settings opens in a wider, resizable window with DocuFlow’s logo and blue theme. The window has a translucent backdrop on supported Windows 11 versions and a solid background when the effect is unavailable.
- The sidebar groups pages under General, Files, Pro, and App. It scrolls independently, and the Tutorials button stays at the bottom.
- The search box filters the sidebar by page name and common setting names. **Ctrl+F** focuses search, **Enter** opens the first result, and **Esc** clears the search.
- The existing pages still open from the new sidebar. These are General, Appearance, Shortcuts, Wheel, Conversions, Your actions, Advanced, and About. The existing walkthrough still opens from **Open the guide**.

### What still needs work

- **Keys and Editor** have pages for key bindings and editor defaults. Their new controls are placeholders.
- **Dock, Wheels, Scenes, Text snippets, Peek, and Screen corners** have their own pages. Creating shortcuts, wheels, presets, snippets, file previews, and corner actions is future work.
- **Upgrade, Buy me a coffee, and Tutorials** have pages with inactive buttons. Plans, contributions, and the tutorial library need to be connected.
- **Steady clicks** and the **Settings tour** appear in General as disabled controls. The **Rate DocuFlow** button becomes available when a rating channel is set up.

### What was checked

- The Release build passed. All eight existing Settings pages and all eleven placeholder pages opened.
- Search showed matching pages and an empty result message. Clearing search restored the navigation.
- The window rendered in light and dark mode, and Windows accepted the translucent backdrop for Settings.

## 002 — Smoother Settings navigation and feature previews

### What changed and works now

- Switching Settings pages fades in the new content with a slight upward motion. The sidebar stays in place and each new page starts at the top. **Reduce motion** keeps a short fade, and turning off Windows animation effects keeps the transition short too.
- **Keys** shows the current file wheel shortcut and lets you turn it on or off. Clicking its shortcut opens the existing editor in **Shortcuts**.
- **Editor** shows a preview of DocuFlow’s own photo editor and explains how to open the existing photo editing and trim tools from the file wheel.
- **General** has an **Extra tools** link that opens the planned **Upgrade** page.

### What still needs work

- **Appearance** shows planned controls for language, a manual Glass look switch, and a Small wheel size.
- **Keys** shows the planned reset button and shortcuts for Dock, Scenes, and the extra wheels. These new shortcuts are inactive.
- **Wheels** previews media controls, Spotify playlists, quick toggles, clipboard history, recent files, recently deleted files, and reusable text. The new controls are inactive.
- **Scenes** shows Gaming, Work, Study, and Chill examples. Saving and switching workspaces is future work.
- **Editor** shows planned ways to open it directly or from File Explorer. Straightening, Looks, extra markup tools, background removal, pixel art, and cutting a section from the middle of a video are not built yet.

### What was checked

- The Release build passed in a separate folder while the running app held the standard Release files open. All 19 Settings pages rendered in light and dark mode.
- A live window check covered rapid page switches, reduced motion, scrolling at the minimum window size, searching for a preview, editing the file wheel shortcut through **Shortcuts**, and keeping the sidebar fixed.

## 003 — More visible page transitions

- The incoming Settings page now starts 26 pixels lower and eases into place over 300 milliseconds. The previous 8-pixel rise was hard to see.
- The fade starts with the page already partly visible so the upward motion is easier to follow. **Reduce motion** still uses a short fade only.
- The Release build passed. A live window check measured the longer rise and confirmed that the sidebar stays fixed, rapid switches land at the top of the last page, and turning on **Reduce motion** shortens both effects.

## 004 — General settings layout

- Grouped the General page into **Files and startup**, **After a task finishes**, **Help**, and **Extra tools**. The rows use DocuFlow's blue icon tiles and shorter descriptions.
- Kept the existing settings for File Explorer, startup, completion notifications, revealing new files, and Undo working. The guide still opens, and rating stays available in builds with a rating channel.
- **Steady clicks** and the **Settings tour** remain visible placeholders. Their functionality is still to be built.
- The Release build passed. Checked the light and dark layouts, scrolling at the minimum window size, the five switches, and the guide, rating, and Extra tools buttons.

## 005 — Help buttons in General

- Added question-mark buttons for **Work only in File Explorer**, **Launch at Windows sign-in**, **Show completion notifications**, **Show new files in File Explorer**, and **Undo button**.
- Each button opens a short explanation next to its setting. The buttons can be reached with the keyboard, and **Esc** closes the help.
- The Release build passed. Verified all five explanations in light and dark mode and checked that opening help leaves the setting values alone.

## 006 — Smaller help buttons and bulleted tips

- Made the five **?** icons in General 70% of their previous size and kept the same click area.
- Split each help explanation into two bullet points. The Release build passed, and all five popovers were checked in light and dark mode.

## 007 — Steady clicks

- Added the working **Steady clicks** switch, its four-arrow target icon, and the requested description to General. It starts off.
- Turning it on allows more pointer movement before Windows starts a drag, with a minimum threshold of 16 pixels on each axis. Larger custom thresholds are preserved. This applies to apps that use the standard Windows drag threshold.
- Turning it off or resetting DocuFlow restores the horizontal and vertical settings saved before enabling it. The restore point survives an app restart.
- The Release build passed. Checked both switch states, restart recovery, failed updates, and restoration. A live Windows API check temporarily changed both drag thresholds from 14 to 16 pixels and verified the threshold was restored.

## 008 — Clearer Steady clicks description

- Updated the description in General to explain where Steady clicks helps prevent accidental drags and how to restore the previous Windows settings.

## 009 — Removed the language picker

- Removed the Language row from Appearance and its search keyword. DocuFlow opens in English.

## 010 — Glass look

- Added a working **Glass look** switch in Appearance. On shows a softly blurred backdrop in Settings and supported DocuFlow windows. Off switches to a solid background and clears the file wheel's blue accent blur.
- The preference is saved and defaults to On. Windows Transparency effects and high contrast can keep the background solid.
- The Release build passed. Verified On and Off with Windows Desktop Acrylic in light and dark mode, and checked that the switch saves its value and turns off the wheel's blur.

## 011 — Colored sidebar icons

- Added 19 original full-color icons to the Settings sidebar, including Tutorials. Each icon reflects its page, such as a palette for Appearance and a keyboard for Keys.
- The sidebar uses system-colored symbols in Windows high contrast mode.
- The Release build passed. Rendered the complete sidebar in light and dark mode and checked that search and navigation still work.

## 012 — Blue and orange sidebar icons

- Recolored the sidebar icons with blue, cyan, and orange sampled from the DocuFlow logo. The Release build passed, and all 19 icons were checked in light and dark mode.

## 013 — Blue General icons

- Switched the General sidebar group to shades of blue. The Appearance palette and Shortcuts arrow now match the blue gear and keyboard.

## 014 — Detailed sidebar artwork

- Redrew all 19 Settings sidebar icons using a wider range of colors, with highlights and small details suited to each page. Increased their display size to 24 pixels.
- The Release build passed. Checked the full sidebar in light and dark mode, including Settings search and page navigation.

## 015 — Blue Appearance icon

- Restored the earlier blue palette icon for Appearance.

## 016 — Slower page transitions

- Settings pages now fade in over 300 milliseconds and rise into place over 450 milliseconds.
- The Release build passed. Checked the timing, rapid page switching, and Reduce motion in a live Settings window.

## 017 — Fade before glide

- New Settings pages start fully transparent. They fade into view for 300 milliseconds while holding still, then glide upward for 450 milliseconds.
- The Release build passed. Verified the two stages, rapid page switching, and Reduce motion in a live Settings window.

## 018 — Synchronized page transitions

- Settings pages now fade in from fully transparent and glide upward at the same time. Both effects finish in 300 milliseconds.
- The Release build passed. Verified the timing, rapid sidebar switching, and Reduce motion.

## 019 — Blue sidebar palette

- Recolored all 19 Settings sidebar icons in shades of blue, keeping their detailed shapes. The Release build passed and the icons were checked in light and dark mode.

## 020 — Sidebar icon accents

- Wheel keeps its single blue disc. Wheels now shows two more widely spaced discs, one teal and one blue, so the two pages are easier to tell apart.
- Added mint and berry paint dots to Appearance, a violet pencil to Editor, and a teal arrow to Conversions.
- Checked all 19 icons in light and dark mode, tested sidebar navigation and search, and built the Release version.

## 021 — Appearance settings check

- Removed the Reduce motion toggle and its saved preference. DocuFlow still follows the Windows Animation effects setting.
- Clarified that System follows the Windows app theme. Verified that all three themes apply immediately and that Glass look switches between acrylic and a solid background on this PC.
- The open wheel now updates when the theme or accent changes. Verified that Windows accent applies to the controls and wheel, and that turning it off restores DocuFlow blue.
- Enabled Small wheel size. Checked all four sizes in the preview and the normal wheel. The preview now rejects file drops and still closes automatically.

## 022 — Shortcuts settings

- Organized the Shortcuts page, added help buttons, and updated the How it works guide to reflect the selected wheel key and centre-release setting.
- Added planned entries for using the file under the pointer, pasting an image or text as a file, re-sorting after a rename, and creating custom shortcuts and macros.
- Checked the existing controls, help popups, and Settings search in light and dark mode. The Release build passed.

## 023 — Keyboard shortcut fixes

- DocuFlow keeps the active shortcut when Windows refuses a replacement. Settings explains the conflict so you can try another combination.
- Both reset options restore Ctrl + Alt + Space immediately when it’s available. If it’s busy, DocuFlow keeps the shortcut that already works.
- The guide and clipboard hint now show when the wheel shortcut is off or unavailable. Verified conflicts and resets with real Windows hotkey registrations.

## 024 — Explorer right-click menu

- Added **Open in DocuFlow** to the desktop build’s File Explorer menu. On Windows 11, find it under **Show more options**.
- The command opens one wheel for the whole selection, including files and folders selected together. Windows can start DocuFlow in the background when it’s closed.
- The Shortcuts toggle adds or removes the menu and reports registration problems. Verified single-item selection, mixed selection, background launch, and cleanup with the Windows shell. The Release build passed.

## 025 — Shortcuts placeholder controls

- Added visible disabled switches for Use the file under the pointer, Paste as a file, and Re-sort after a rename. Added a disabled Unlock button under Your shortcuts & macros.
- Kept the Planned labels beside the feature names and put the main shortcut rows in one continuous list.
- Verified the row order, placeholder controls, existing settings bindings, and help in light and dark mode. The Release build passed.

## 026 — Clipboard shortcut fix

- Copied images now get separate temporary files, even when captured within the same second. An earlier image remains available to the wheel or a running job.
- DocuFlow retries a busy clipboard without pausing the Settings or wheel interface between attempts. If reading still fails, it asks you to copy the files or image again.
- Checked copied files and folders, same-second captures, image transparency, bitmap fallback, and the Explorer and Pictures destinations. The Release build passed.

## 027 — File under the pointer

- Enabled **Use the file under the pointer** in Shortcuts. With nothing selected, the wheel shortcut can use the file you point at in File Explorer or on the desktop without changing the selection.
- Selected files take priority. If DocuFlow cannot identify a file under the pointer, the clipboard can still supply a file or image when enabled.
- Verified the saved switch, custom shortcut text, full Windows file paths, and rejection of ambiguous names. The Release build passed.

## 028 — Paste as a file

- Enabled **Paste as a file** as an opt-in shortcut. Press Ctrl + V in the File Explorer file list to save a copied image as PNG or copied text as UTF-8 TXT.
- Copied files and folders still use Windows paste. Explorer text fields and other apps keep their usual Ctrl + V behavior. New files get unique, timestamped names.
- Verified the active Explorer folder, address-field exclusion, keyboard listener registration, image and text contents, and filename collisions. Rechecked the clipboard wheel fallback. The Release build passed.

## 029 — Re-sort after a rename

- Enabled **Re-sort after a rename** in Shortcuts. It starts off and remembers your choice.
- When you rename a selected file or folder, DocuFlow reapplies the current sort order in that Explorer tab and keeps the renamed item selected.
- Verified a real Explorer rename moved the file into its new position and kept it selected. Checked that duplicate rename messages trigger one sort, and that switching the feature off or working in a different app stops it.

## 030 — Your shortcuts and macros

- Replaced **Unlock** with **Add shortcut** in Shortcuts. Record a key combination, add one or more built-in conversion or tool steps, and arrange them in the order you want. Saved shortcuts can be edited or removed.
- Select files in File Explorer and press the shortcut to run the steps. One progress card shows the result. DocuFlow saves the finished files to your Conversions output location and keeps the original files unchanged.
- Verified the live Resize to 1920 px → WebP shortcut, saved step order, key conflicts, safe output naming, and what happens when a step is skipped or fails. The Release build passed.

## 031 — Macros marked as planned

- Restored **Your shortcuts & macros** to a locked **Planned** card in Shortcuts. The app hides the editor and leaves macro hotkeys inactive.
- Kept the implementation and saved macros for later. Verified that a paused macro leaves its key combination available to the wheel and that saved steps survive a settings reload. The Release build passed.

## 032 — Click instead of holding

- Fixed centre release so the wheel stays open when **Click instead of holding** is on, whichever release signal Windows delivers first. Letting go keeps the selection ready for the next click.
- Verified a live Windows drag into the centre and a separate outside click to dismiss it. Also checked that clicking an option runs one job, Esc cancels, and a centre release with the switch off cancels the wheel.

## 033 — Safer wheel keyboard shortcut

- Kept the wheel shortcut tied to the window and selection you started with. The automatic copy used for VS Code and some Explorer views stops if the focus changes or you start another action.
- The shortcut skips automatic copy when it cannot safely back up the clipboard. It only restores the old contents if the clipboard still holds the copy it requested.
- Verified the copy-and-restore path in VS Code and File Explorer, checked that a newer clipboard item is left alone, and rechecked shortcut conflicts and turning the shortcut off. The Release build passed.

## 034 — Mouse shortcuts respect Pause

- Assigned mouse buttons keep their usual behavior while DocuFlow is paused or still reading the previous selection. Resume restores the wheel shortcut.
- Verified that pausing or switching the shortcut off mid-press handles both halves of the click consistently. Rechecked keyboard shortcut conflicts. The Release build passed.

## 035 — Keyboard shortcut Pause and Resume

- Pause closes the wheel and releases its keyboard shortcut so other apps can use those keys. Resume tries to reclaim the saved shortcut if it’s enabled.
- If Windows can’t reclaim the keys, DocuFlow keeps your saved choice and shows **Retry shortcut** in Settings. You can also record or reset the keys while paused.
- Verified Pause, Resume, Retry after another window claimed the keys, editing and resetting while paused, and leaving an intentionally disabled shortcut off. The Release build passed.

## 036 — Packaged Explorer menu

- Added **Open in DocuFlow** for files and folders to the MSIX package. It uses one wheel for the selection. The **Right-click menu** toggle controls whether the packaged command appears.
- Built an x64 test MSIX and checked that it contains the extension, that the toggle saves its state, and that the command handler accepts a mixed selection in one request.
- Windows blocked installing the unsigned test package on this PC. The installed Windows 11 menu and startup from the menu still need a signed package or a development machine that permits registration.

## 037 — Shortcut conflicts and Explorer verification

- The wheel shortcut picker keeps Ctrl + C for Copy, Ctrl + V for Paste, and Shift + Alt + C for Copy Path in VS Code. It explains each reserved combination and keeps the picker open so you can try another.
- If an older setup saved one of those combinations, DocuFlow restores Ctrl + Alt + Space and keeps your shortcut switch and Paste as a file preference. Added a test for those upgrades and for valid combinations.
- The packaged Explorer command now gives DocuFlow the full paths of the selected items. Verified in a signed Windows 11 test package that the menu opens the wheel when DocuFlow is closed or running, and that mixed selections arrive together.

## 038 — Keys settings page

- Rebuilt Keys around the file wheel and added the Your Wheels, In File Explorer, Mouse and Keyboard, and Sleep in These Apps groups.
- The file wheel shortcut can be changed, switched off, retried, or reset from Keys. It uses the same setting as Shortcuts. Reset all keys restores the default assignment for the available shortcut.
- Added planned rows for Dock, Scenes, Media wheel, Quick toggles, Clipboard wheel, Recent files, Just deleted, Just closed, Text wheel, Peek, Input lock, Focus follows the mouse, and Add an app. Their switches remain off.

## 039 — Keys layout and descriptions

- Refined the Keys cards with aligned controls, outlined symbols, and clearer group headings. The file wheel card has a blue outline, and a shortcut conflict appears in the theme’s error colour.
- Shortened the descriptions and explained what Dock and Scenes will need. Suggested keys remain visible, with planned switches off so the page accurately shows which shortcuts are active.

## 040 — Keys visual preview

- Updated the Keys page with round line-icon badges, aligned shortcut fields, and short descriptions. Grouped the wheel, Explorer, mouse and keyboard, and app controls.
- Made Keys a read-only preview for this phase. Reset all keys and Add an app are placeholders. The file wheel row shows the saved shortcut and its current status. Changes to the working shortcut still update Shortcuts.

## 041 — Reset all keys

- Enabled **Reset all keys** in Settings → Keys. It restores the default wheel shortcut, Ctrl + Alt + Space, and keeps the current On, Off, or Paused state.
- If the default is already in use while the shortcut is active, DocuFlow keeps the saved shortcut and explains what happened. Try Reset again when the keys are free.
- Verified the new button against real Windows shortcut registrations. Checked conflicts, retry, repeated clicks, both settings pages, and that the assignment stays saved after reloading settings.

## 042 — The wheel in Keys

- Made **The wheel** editable directly in Settings → Keys. Record a keyboard or mouse shortcut, switch it on or off, or retry after Windows reports a conflict. Keys and Shortcuts show the same saved assignment.
- Long shortcut names now wrap onto additional lines. Esc cancels recording, Tab leaves the control, and Backspace restores the default.
- Verified both settings pages, reserved keys, Windows registration conflicts and retry, mouse recording, Pause and Resume, and long names at the minimum window width.

## 043 — Dock

- Added a Dock page for pinning, editing, reordering, and removing apps, websites, and folders. Dock uses Windows to open each item and shows an error if the target is unavailable.
- Added a compact launcher beside the pointer. Open it from the Dock page or press Ctrl + Alt + D. Use the mouse or keyboard to choose a pin, and press Esc to close.
- Made Dock’s shortcut editable in Keys. It releases the shortcut when Dock is empty, switched off, or paused. Keys also offers Retry after a conflict. Reset all keys restores the Dock and file-wheel defaults.
- Verified the pin editor, saved order, shortcut lifecycle, and launch of a test app through the Dock popup on Windows.

## 044 — Scenes

- Added saved workspaces to **Settings → Scenes**. Create, rename, reorder, or remove a scene, and choose which apps, websites, and folders it opens together.
- Added a scene picker you can open from Settings or with **Ctrl + Alt + S**. Change the shortcut or switch it off in **Keys**. DocuFlow leaves the shortcut free when there are no saved scenes, when the switch is off, or while paused.
- If an item fails to open, the other items still open. **Retry failed items** tries only the items that failed. **Reset all keys** restores the default Scenes shortcut and keeps your workspaces.
- Verified saving and editing scenes, resolving a shortcut conflict, launching a test app from the picker, and recovering from a missing app on Windows.

## 045 — Media wheel

- Added **Open Media wheel** in **Settings → Wheels**. See the current track and artist, play or pause, skip forward or back, and toggle shuffle when the player supports it through Windows.
- Added Windows volume up, volume down, and mute. The wheel shows the current output level and keeps the volume controls available when there is no active player.
- Added an optional **Ctrl + Alt + M** shortcut in **Keys**. It starts off, can be changed or retried, and releases when DocuFlow pauses. **Reset all keys** restores the default shortcut and keeps the switch state.
- Added an **Open Spotify** link when the Spotify desktop app is the current player. Save tracks to Liked Songs in Spotify.
- Verified playback, shuffle, volume, mute, and shortcut handling with a Windows test player. Built an x64 MSIX with Windows media access declared.

## 046 — Quick toggles

- Added **Open Quick toggles** in **Settings → Wheels**. The wheel shows Wi-Fi, Bluetooth, and the default microphone’s current state. Mute or unmute the microphone without opening Windows Settings.
- Wi-Fi and Bluetooth ask before turning off. The wheel checks the adapter state after a change and offers the matching Windows Settings page if Windows blocks the change or the adapter is unavailable.
- Switch DocuFlow between light and dark mode, restore **Follow Windows**, or open Windows Colors to change the system theme.
- Added an optional **Ctrl + Alt + T** shortcut in **Keys**. It starts off, can be changed or retried, and releases when DocuFlow pauses. **Reset all keys** restores the default while keeping the switch state.
- Verified the microphone, theme, and shortcut changes on Windows. Checked live radio indicators and the confirmation prompts while keeping the active connections up.
- Built the x64 MSIX and checked that it includes the Windows radio capability.

## 047 — Clipboard wheel

- Added **Open Clipboard wheel** in **Settings → Wheels**. Turn on clipboard history to keep up to eight recent text, image, and file copies in memory. Choose one from the wheel, then paste normally.
- The wheel skips private copies, cut files, and temporary copies made by DocuFlow to read a selection. **Clear history** and turning history off remove DocuFlow’s copies while leaving the Windows clipboard alone.
- Added the optional **Ctrl + Alt + V** shortcut in **Keys**. History and the shortcut start off. The shortcut can be changed to keep Word’s Paste Special available. Pausing stops capture and releases the shortcut.
- Verified that text, formatting, image transparency, and file paths survive reuse. Missing files are removed from history, and a newer clipboard copy takes priority over a pending restore.

## 048 — Recent files

- Added **Open Recent files** in **Settings → Wheels**. It shows up to eight local files from Windows Recent Items, the top level of Downloads, and files DocuFlow saved during this session. It follows your current sort and removes missing files.
- Select a document to open it, or drag a file into another app or folder to copy it. Selecting an installer, script, or shortcut shows it in File Explorer. A missing file is removed from the list automatically.
- Added the optional **Ctrl + Alt + R** shortcut in **Keys**. It starts off, can be changed or retried, and is released when DocuFlow pauses. **Reset all keys** restores the default combination and keeps the switch state.
- Verified ranking, duplicates, incomplete downloads, missing files, and shortcut conflicts. A Windows drag test confirmed that the drop received the original file path with Copy only and left the clipboard unchanged.

## 049 — Just deleted

- Added **Open Just deleted** in **Settings → Wheels**. It shows up to eight files or folders from the Windows Recycle Bin, newest first. Each tile shows the name and original folder.
- Select a tile to restore that exact item. If the original location already contains something with the same name, the wheel leaves both items in place and explains how to retry. **Refresh** and **Open Recycle Bin** stay available.
- Added the optional **Ctrl + Alt + Z** shortcut in **Keys**. It starts off, can be changed or retried, and releases when DocuFlow pauses. **Reset all keys** restores the default and keeps the switch state.
- Verified on Windows that files and folders return to their original locations, two deleted versions with the same name can be restored separately, and a name conflict leaves both items intact. Also checked the list and shortcut controls.
- Built the desktop version and an unsigned x64 MSIX. The Windows restore checks ran on the desktop version.

## 050 — Just closed

- Added **Open Just closed** in **Settings → Wheels**. It remembers up to eight closures and lets you reopen a local File Explorer folder or tab, a matched saved document, or an app. If Windows cannot reopen an item, the wheel explains why.
- **Just closed history** starts off. Turn it on from Wheels or from the wheel itself. The list stays in memory and clears when you turn history off, pause, quit, or select **Clear history**.
- Added the optional **Ctrl + Alt + J** shortcut in **Keys**. It starts off, can be changed or retried, and is released when DocuFlow pauses. **Reset all keys** restores the default and keeps the switch state.
- Verified with a test app, a saved Notepad document, and File Explorer on Windows. Checked tab closure, missing folders, shortcut conflicts, pause and resume, and older settings. The desktop build and unsigned MSIX were built.

## 051 — Text wheel

- Added a circular Text wheel with eight clickable wedges. Use the mouse, arrow keys, or Tab to choose an action. The centre describes the highlighted action.
- Added **Copy clean**, **UPPERCASE**, **lowercase**, **Title Case**, **Search**, **QR code**, **Save as note**, and **Remind me**. Search opens the default browser with a Bing query. QR codes are generated from the selected text.
- The optional **Ctrl + Alt + X** shortcut starts off and can be enabled or changed in **Settings → Keys**. It reads selections from apps that expose them to Windows Accessibility without touching the clipboard.
- **Manage reminders** in Wheels lets you view, snooze, or remove reminders. DocuFlow encrypts the reminder text on this PC and shows due reminders while it runs, or the next time it opens.
- Verified the eight wedge hit targets in Windows, light and dark rendering, Chrome and desktop text selection, password protection, the manual input path, keyboard activation, notes, QR preview, and reminder storage.

## 052 — Smoother Text wheel opening

- Text wheel now opens with the same centred expansion and fade as the Shift-drag file wheel. It uses the file wheel’s short fade when Windows animation effects are off.
- Checked both opening animations on Windows with motion enabled and with reduced motion.

## 053 — Peek file previews

- Select a file, folder, or supported Windows item on the desktop or in File Explorer and press **Space** to open Peek. Press **Space** again or **Esc** to close it. Peek is on by default and can be turned off in Keys.
- Peek displays text, images, PDF pages and supported media. Shortcuts, folders and other files can show an icon and details. Browse multiple selected items with the arrow controls.
- The preview offers **Open**, **Show in folder**, and **Note**. Text files also offer **Copy text**. Media plays on request.
- Verified on Windows that Space opens the selected file in File Explorer and on the desktop, and the next Space closes it. Also checked held-key repeats, text and image previews, PDF page navigation, and the Open, folder, Note, copy, and media controls.

## 054 — One desktop build

- Kept the release with Peek as the main app. Launch it from `src/DocuFlow.App/bin/Release/net10.0-windows10.0.19041.0/DocuFlow.exe`. Windows’ right-click menu now uses this same copy.
- Removed 41 older app copies, old test packages, preview images, and temporary build files. The project is about 16.7 GiB smaller. The source, tests, and tools for making Store packages are still available.

## 055 — Peek opens from the file

- Peek now grows and fades in from the selected file or folder on the desktop or in File Explorer. It takes about a quarter second and settles in the centre of the same screen.
- Peek uses a short fade when Windows animation effects are off. It also fades in when Windows can’t provide the item’s position.

## 056 — Input lock

- Added Input lock under **Settings → Keys**. It starts off. Turn it on and press **Ctrl + Alt + L** to lock or unlock, or choose a different key combination or a mouse side button.
- Turn off **Lock the mouse too** to keep using the mouse. While locked, a small banner shows how to unlock. In keyboard-only mode the banner also has an **Unlock** button.
- **Try it now** unlocks automatically after 15 seconds. You can also hold **Esc** for three seconds and release it. Switching to the Windows security screen releases the lock so you can choose **Cancel** or approve the sign-in.
- Checked on Windows that the shortcut locks and unlocks, both input modes work, shortcut conflicts leave input usable, and the trial restores input automatically.

## 057 — Sleep in these apps

- Removed **Focus follows the mouse** from Keys and settings search.
- Added **Sleep in these apps** under **Settings → Keys**. Choose an open app from **Add an app**, or browse to its program file. DocuFlow remembers the list, and each entry has a **Remove** button.
- While a listed app is in focus, DocuFlow gives it the keyboard and mouse shortcuts and pauses the drag trigger and Peek. DocuFlow resumes when you switch away. A manual pause stays in effect until you resume it.
- Verified on Windows that the picker lists running apps, a listed app receives a real keyboard shortcut and mouse side button, and switching away restores them to DocuFlow. Also checked duplicate entries, missing program files, removing entries, and manual pause.

## 058 — Media wheel redesign

- Rebuilt Media Wheel as six controls around the pointer. The centre shows the track and artist, then shows a hint when you point to a control. It follows DocuFlow’s theme and wheel size.
- Play, Pause, Next, and Previous close the wheel after the player accepts the command. Louder, Quieter, and Mute keep it open and show the current output level. Quick volume clicks are applied in order and the latest control wins.
- Extra controls such as Shuffle and Open Spotify are under **More** when available.
- Checked all six hit targets, playback commands, repeated volume clicks, mute, shortcut conflicts, and the light and dark themes on Windows.

## 059 — Softer Media Wheel and track skipping

- Softened the wedge outlines and rim, added a blurred backdrop when Glass look is on, and kept track titles and artist names to one line each. Hover to read the full text.
- Next and Previous now ask the active player directly, even when its reported shortcut support is stale or incomplete. If the player declines the skip, the wheel stays open and shows which direction was rejected.
- Checked both directions against a Windows media session, confirmed the wheel stays open when a skip is declined, and reviewed the light and dark layouts.

## 060 — Keep Media Wheel open

- Play, Pause, Next, and Previous keep the Media Wheel open and update the playback button or track in place.
- Verified all four controls with a Windows media player. Press **Esc** or the Media Wheel shortcut again to close it.

## 061 — Fix Media Wheel hover

- Media Wheel buttons glow while the pointer is over them and return to normal as soon as it leaves, even after a click. Verified in light and dark themes.

## 062 — Rebuild Quick Toggles

- Quick Toggles now opens as a six-part wheel around the pointer. The highlighted control shows its current state and what clicking will do. Click the centre, tap the wheel key, press Esc, or press the wheel shortcut again to close it.
- Added **Desktop icons** to hide or show desktop icons and **Stay awake** to keep the screen and PC awake until you turn it off or quit DocuFlow. **Dark mode** now switches Windows between light and dark mode rather than changing only DocuFlow.
- Wi-Fi, Bluetooth, and the default microphone stay on the wheel. Windows Settings opens when a device is unavailable or Windows blocks direct control.
- Checked light and dark layouts, both directions for desktop icons, Windows colors and microphone mute, and that Stay awake survives reopening the wheel. Checked live Wi-Fi and Bluetooth states with Windows adapters.

## 063 — Match Quick Toggles icons

- All six Quick Toggles icons now use the same blue background in each theme, regardless of their on or off state.

## 064 — Paste from Clipboard Wheel

- Clipboard Wheel now opens as a circle with the newest copy at the top. Hover or use the arrow keys to preview an item. The wheel follows DocuFlow’s colors, size, and Glass look.
- Open it with its shortcut and select an item to paste into the original window. If Windows can’t return to the same window and focused control, the selected copy is ready for Ctrl + V. Opening the wheel stops the previous clipboard preview.
- Clipboard history stays opt-in and in memory. Clear history still leaves the current Windows clipboard alone.

## 065 — Enable clipboard history by default

- Clipboard history starts on with new settings. Existing saved choices are respected, and the Clipboard Wheel shortcut still has its own switch.

## 066 — Rebuild Recent Files wheel

- Recent Files now opens as a circular wheel around the pointer, with up to eight files and the newest at the top. Hover over a file to see its name, folder, and how recent it is. Click to open it, or drag it out to copy it.
- The wheel includes Downloads, Windows Recent Items, DocuFlow saves, and recently changed files in common folders such as Documents, Pictures, and Videos. The broader scan follows the Windows recent-item setting. When that setting is off, the wheel looks only in the main Downloads folder.
- Checked the light and dark layouts, shortcut, file order, missing-file recovery, and Windows drag-to-copy. Click the centre or press Esc to close. Press F5 to refresh.

## 067 — Keep clipboard previews contained

- Long Clipboard Wheel previews and their hints now stay on one line each and end with an ellipsis when they run out of room in the centre.

## 068 — Rebuild Just Deleted wheel

- Just Deleted opens as a circular wheel showing up to eight Recycle Bin items, newest first. Hover to see the item name, when it was deleted, and its original folder. Click the centre or press Esc to close.
- Click a file or folder to restore it to its original location. A successful restore closes the wheel and shows a confirmation when completion notifications are on.
- Checked real Windows restores, separate versions with the same name, existing-file conflicts, and items already restored elsewhere. The wheel also links to the full Recycle Bin.

## 069 — Rebuild Just Closed wheel

- Just Closed opens as a circular wheel with up to eight recently closed apps, saved documents, and File Explorer folders. Hover for the name and closure time. Click a slice to reopen it, or click the centre or press Esc to close the wheel.
- Improved capture when a window closes before DocuFlow finishes looking up its details. History stays optional and only lasts for the current session.
- Checked reopening a desktop app, a saved Notepad document, and a File Explorer folder. Also checked Explorer tab tracking, missing folders, and both themes.

## 070 — Fix Keys reset and Peek label

- **Reset all keys** now restores defaults when DocuFlow shortcuts were swapped. It keeps each shortcut’s On or Off setting. If another app holds a key needed for the swap, DocuFlow keeps the saved assignments and reports the conflict.
- **Peek** now shows **Space** as its built-in shortcut, with a hint explaining where it works. The Peek switch still turns the shortcut on or off.

## 071 — Expand Wheel settings previews

- Settings → Wheel now previews Convert, Tools, and Actions for Photos, Video, Audio, PDF, Documents, Archives, and Any file wherever those modes apply.
- Added dimmed placeholders for upcoming tools and formats, plus planned controls for Simple layout and choosing the starting mode. New file actions will be built one at a time.
- You can still hide or rearrange available slices and use Reset, Undo changes, or Save. Planned slices appear only in Settings.

## 072 — Build Conversions settings

- Added help for where new files go and how each JPG quality setting affects the result. Choose a folder once and switch between it and saving beside the original whenever needed.
- Added planned cards for Your presets and Watch folders. The list below them shows supported formats and wraps long descriptions to fit the window.

## 073 — Complete Conversions details

- Added all 35 rows from the Conversions reference, from image formats through Web pages. Features and formats still in development are marked Planned, and CorelDRAW conversion says when it needs the drawing reader.

## 074 — Match static Conversions reference

- The 35 rows now show the reference descriptions in their original order, with no status labels. The list is titled Formats and tools reference.

## 075 — Build Peek settings page

- Peek settings now has a built-in demonstration, a Space shortcut switch, and short guides for using Peek and the file types it can preview.
- The demo shows opening and closing Peek with Space and browsing a photo, a PDF and a video. It can be paused or replayed, or stepped through when Windows animations are off.

## 076 — Refine the Peek preview

- Gave Peek a larger, lighter preview with a centered play button. The demo starts on demand, and the page keeps the Space switch and guides below the preview.

## 077 — Loop the Peek demo

- The demo starts and repeats while you’re on the Peek page. It stops when you leave. Removed the playback and key buttons from the preview.

## 078 — Update the Peek video

- The Peek video uses DocuFlow’s dark blue background, with the Echo watermark removed.

## 079 — Add Screen corners

- Assign each corner to copy files to OneDrive, a USB drive or a folder, or to open Print or Share. A chosen folder can move files instead. A copy gets a new name if the destination already has a file with that name.
- The separate Corner app switch puts an app or folder one click away from the bottom-right corner. Both switches start off and respect Pause and Sleep in these apps.
- The settings page has an empty space for the upcoming demo video.

## 080 — Animate Screen corners

- The drop targets and corner app launcher now grow out from the edge as quarter circles. They glow under the pointer or when a file can be dropped on them.

## 081 — Soften the corner glow

- The glow follows the curved edge and fades out where it meets the screen edges.

## 082 — Add the Screen corners preview

- The supplied demo loops while the Screen corners page is open. Removed the watermark from the bottom-left corner.

## 083 — Build Advanced settings UI

- Added the performance, settings transfer, backups, and usage stats rows, with help buttons for all eleven Advanced settings.
- Folder selection, file pickers, status messages, and the restore menu can be previewed. The existing drag detection, logging, data folders, and reset controls remain available.

## 084 — Remove the What’s new popup

- DocuFlow no longer opens the old mouse-shortcut announcement after startup.

## 085 — Refresh About for 1.0.0

- Updated the About page with the DocuFlow logo and version, support details, Quit, community, upgrade, updates, privacy, and the MIT licence.
- Community and future release notes have placeholders. The old startup announcement stays removed.
- Set the app version to 1.0.0 and the Windows package version to 1.0.0.0.

## 086 — Build Text snippets UI

- Added the Text snippets guide, empty video area, inline draft editor, starter shortcuts, and examples for the date, time, day, and clipboard fields.
- The practice box previews suggestions in Settings. Drafts stay in the current window. System-wide expansion and saving snippets are planned.

## 087 — Add the Text snippets preview

- The supplied demo loops while the Text snippets page is open. Removed the watermark from the bottom-left corner.

## 088 — Make Text snippets work

- Add, edit, and delete snippets in Settings. Completed snippets save on this PC and work after restarting DocuFlow.
- Type a shortcut in a supported text field and press Tab on its suggestion to insert the text. The practice box works the same way and can test date, time, day, and clipboard fields.
- Suggestions respect the toggle, Pause, and the Sleep list. Password fields are skipped.

## 089 — Save and edit snippets

- Save closes the snippet editor and activates the saved shortcut. Edit reopens the row, and Cancel keeps the previous version.
- Suggestions now support more Windows text fields and retry when an app reports the caret late. Password fields and selected text are still skipped.

## 090 — Refresh the Dock page

- Added a centered space for the Dock demo video and a setup button that reveals the existing pin controls.
- The Dock key card shows the current shortcut, lets you turn it off, and opens its editor in Keys.
- Updated the caption, setup text, and shortcut descriptions to follow the reference wording with DocuFlow branding.

## 091 — Add the Dock demo

- Added a looping Dock video with a tighter crop, no watermark, and DocuFlow’s blue colours. The video stops when you leave Dock settings.

## 092 — Sharpen the Dock demo

- Exported the Dock preview from the original recording at its full cropped resolution, with sharper text and icons.

## 093 — Refresh the Scenes page

- Added a Scenes setup overview, a centered space for the demo video, and a card for the Scenes key.
- The page opens the existing scene editor and shows saved scenes under Manage Scenes. No new scene actions or trial rules were added.

## 094 — Add the Scenes demo

- Added a looping Scenes preview with a tighter crop, sharper labels, and DocuFlow’s blue colours. The watermark is outside the crop, and playback stops when you leave Scenes.

## 095 — Build the Dock workflow

- Added guided setup for apps, websites, folders, and a shortcut, followed by a chance to try the saved Dock.
- Dock opens as a wheel at the pointer. Manage pins from the wheel in Settings, drag to reorder them, and collect related pins under a group.
- Added installed-app search, browser selection for website pins, and a shortcut editor on the Dock page.

## 096 — Build the Scenes workflow

- Added guided setup for Gaming, Work, Study, Chill, and custom scenes. Choose what opens, which app windows close first, and whether to use Best performance or Xbox Game Bar.
- Pick a Scenes shortcut and try it from setup. The shortcut opens a wheel at the pointer. Click a slice to run its scene.
- Select a scene in Settings to see what it does, try it, edit it, move it around the wheel, or remove it.
- Apps close the same way they do when you click their window’s Close button. Scene actions that could not finish are reported, and failed launches can be retried.
- Checked first-time setup, shortcut conflicts, wheel selection, editing, reordering, and retrying a failed launch on Windows. Also checked that an app can decline a close request and keep running.

## 097 — Restore the Dock preview

- The original Dock overview and looping video stay visible after you save pins. Scroll down to manage your saved Dock.

## 098 — Show the preview when Dock is empty

- A saved Dock opens straight to the pin manager. The original setup screen and looping video appear before the first pin is saved and return when all pins are removed.

## 099 — Match Dock and Scenes shortcut controls

- Dock and Scenes now use the same shortcut controls and descriptions. **Turn off** frees the shortcut, and **Turn on** brings back the saved key. Both pages show a message if the saved key is already in use.

## 100 — Sharpen the Screen corners preview

- Recolored the original Screen corners animation in DocuFlow navy and cyan. Used a higher-resolution copy and made the preview a little wider so the labels are easier to read.

## 101 — Sharpen the Text snippets preview

- Re-rendered the email and address examples at twice the resolution. The demo uses DocuFlow navy and cyan, larger readable text, and the DocuFlow name in the caption.

## 102 — Refresh the Editor settings page

- Replaced the still image with an empty space for the Editor video. Added the **Open the Editor** button and numbered **Three ways in** and **What it does** sections.
- The page explains how to reach the current tools through the file wheel and labels the standalone editor and other planned tools.

## 103 — Open the standalone Editor

- **Settings → Editor → Open the Editor** opens an independent window with a brief loading screen. Launching it again brings the open window forward.
- Added Home with eight canvas presets, an empty Recent page, searchable Help, a keyboard shortcut reference, and eight menus. The Editor follows DocuFlow’s light and dark themes.
- Editing commands, saving, and recording saved edits in Recent remain planned for the standalone workspace. The Settings video slot stays empty for the upcoming clip.
- Checked the Release build and verified launch, reopening, navigation, help search, menu visibility, resizing, and live theme changes on Windows.

## 104 — Maximize the Editor on launch

- The Editor opens maximized with the standard Windows title bar. Restore Down and Maximize still work during the session.

## 105 — Animate Editor page changes

- Editor pages fade in and glide up together with the same timing as Settings. The transition follows Windows animation and high contrast preferences.

## 106 — Animate Editor startup

- The DocuFlow logo fades and rotates into place. A progress line leads into a crossfade that reveals the menu and side panels, then brings in Home and its canvas presets in sequence.
- The startup animation follows Windows animation and high contrast preferences.
- Checked the animation at each stage on Windows, including opening with animations disabled and closing during startup.

## 107 — Refine the Editor workspace

- Refined Home with clearer file controls, canvas preset previews, and a dedicated empty state for Recent.
- Anchored feedback and planned tools in the navigation pane and improved the spacing of help links and shortcut keys. At narrower sizes the preset grid reflows and the help pages remain available from the navigation.
- Checked the maximized and restored layouts, light and dark themes, startup, and Help navigation on Windows.

## 108 — Align Editor Home with the reference layout

- Rebuilt the Editor home screen around a centred drop area, compact menu, fixed sidebars and eight canvas presets.
- Restored the greeting, shortcut labels, help summaries and offline notes. Removed the bottom status strip so the whole second row fits when maximized at 1920 × 1080 and 125% scaling.
- The import, editing and upgrade controls remain visual placeholders.
