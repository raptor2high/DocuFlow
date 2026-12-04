# DocuFlow changelog

This log starts with the Settings redesign during MVP development. Add future entries at the bottom in the order they happen. For each change, record what was added, changed, or removed, what was checked, and what still needs work.

## 001 — 2 December 2026 — Settings redesign

### What changed and works now

- Settings opens in a wider, resizable window with DocuFlow’s logo and blue theme. The window has a translucent backdrop on supported Windows 11 versions and a solid background when the effect is unavailable.
- The sidebar groups pages under General, Files, Pro, and App. It scrolls independently, and the Tutorials button stays at the bottom.
- The search box filters the sidebar by page name and common setting names. **Ctrl+F** focuses search, **Enter** opens the first result, and **Esc** clears the search.
- The existing pages still open from the new sidebar. These are General, Appearance, Shortcuts, Wheel, Conversions, Your actions, Advanced, and About. The existing walkthrough still opens from **Open guide**.

### What still needs work

- **Keys and Editor** have pages for key bindings and editor defaults. Their new controls are placeholders.
- **Dock, Wheels, Scenes, Text snippets, Peek, and Screen corners** have their own pages. Creating shortcuts, wheels, presets, snippets, file previews, and corner actions is future work.
- **Upgrade, Buy me a coffee, and Tutorials** have pages with inactive buttons. Plans, contributions, and the tutorial library need to be connected.
- **Steady clicks** and the **Settings tour** appear in General as disabled controls. The **Rate DocuFlow** button becomes available when a rating channel is set up.

### What was checked

- The Release build passed. All eight existing Settings pages and all eleven placeholder pages opened.
- Search showed matching pages and an empty result message. Clearing search restored the navigation.
- The window rendered in light and dark mode, and Windows accepted the translucent backdrop for Settings.

## 002 — 2 December 2026 — Smoother Settings navigation and feature previews

### What changed and works now

- Switching Settings pages fades in the new content with a slight upward motion. The sidebar stays in place and each new page starts at the top. **Reduce motion** keeps a short fade, and turning off Windows animation effects skips the transition.
- **Keys** shows the current file wheel shortcut and lets you turn it on or off. Clicking its shortcut opens the existing editor in **Shortcuts**.
- **Editor** shows a preview of DocuFlow’s own photo editor and explains how to open the existing photo editing and trim tools from the file wheel.
- **General** has an **Extra tools** link that opens the planned **Upgrade** page.

### What still needs work

- **Appearance** shows planned controls for language, a manual Glass look switch, and a Small wheel size.
- **Keys** shows the planned reset button and shortcuts for Dock, Scenes, and the extra wheels. These new shortcuts are inactive.
- **Wheels** previews media controls, Spotify playlists, quick toggles, clipboard history, recent files, recently deleted files, and reusable text. The new controls are inactive.
- **Scenes** shows Gaming, Work, Study, and Chill examples. Saving and switching workspaces is future work.
- **Editor** shows planned ways to open it directly or from File Explorer. Straightening, Looks, extra markup tools, background removal, pixel art, and cutting a section from the middle of a video are also planned.

### What was checked

- The Release build passed in a separate folder while the running app held the standard Release files open. All 19 Settings pages rendered in light and dark mode.
- A live window check covered rapid page switches, reduced motion, scrolling at the minimum window size, searching for a preview, editing the file wheel shortcut through **Shortcuts**, and keeping the planned wheel controls disabled.

## 003 — 2 December 2026 — More visible page transitions

- The incoming Settings page now starts 26 pixels lower and eases into place over 300 milliseconds. The previous 8-pixel rise was hard to see.
- The fade starts with the page already partly visible so the upward motion is easier to follow. **Reduce motion** still uses a short fade only.
- The Release build passed. A live window check measured the longer rise and confirmed that the sidebar stays fixed, rapid switches land at the top of the last page, and turning on **Reduce motion** stops the slide.

## 004 — 3 December 2026 — General settings layout

- Grouped the General page into **Files and startup**, **After a task finishes**, **Help**, and **Extra tools**. The rows use DocuFlow's blue icon tiles and shorter descriptions.
- Kept the existing settings for File Explorer, startup, completion notifications, revealing new files, and Undo working. The guide still opens, and rating stays available in builds with a rating channel. Builds that offer the Premium tools switch now show it under **Extra tools**.
- **Steady clicks** and the **Settings tour** remain visible placeholders. Their functionality is still to be built.
- The Release build passed. Checked the light and dark layouts, scrolling at the minimum window size, the five switches, and the guide, rating, and Extra tools buttons.

## 005 — 3 December 2026 — Help buttons in General

- Added question-mark buttons for **Work only in File Explorer**, **Launch at Windows sign-in**, **Show completion notifications**, **Show new files in File Explorer**, and **Undo button**.
- Each button opens a short explanation next to its setting. The buttons can be reached with the keyboard, and **Esc** closes the help.
- The Release build passed. Verified all five explanations in light and dark mode and checked that opening help leaves the setting values alone.

## 006 — 3 December 2026 — Smaller help buttons and bulleted tips

- Made the five **?** icons in General 70% of their previous size and kept the same click area.
- Split each help explanation into two bullet points. The Release build passed, and all five popovers were checked in light and dark mode.

## 007 — 3 December 2026 — Steady clicks

- Added the working **Steady clicks** switch, its four-arrow target icon, and the requested description to General. It starts off.
- Turning it on allows more pointer movement before Windows starts a drag, with a minimum threshold of 16 pixels on each axis. Larger custom thresholds are preserved. This applies to apps that use the Windows drag setting.
- Turning it off or resetting DocuFlow restores the horizontal and vertical settings saved before enabling it. The restore point survives an app restart.
- The Release build passed. Checked both switch states, restart recovery, failed updates, and restoration. A live Windows API check temporarily changed both drag thresholds from 14 to 16 pixels and verified they returned to 14.

## 008 — 3 December 2026 — Clearer Steady clicks description

- Updated the description in General to explain where Steady clicks helps prevent accidental drags and how to restore the previous Windows settings.

## 009 — 3 December 2026 — Removed the language picker

- Removed the Language row from Appearance and its search keyword. DocuFlow opens in English.

## 010 — 3 December 2026 — Glass look

- Added a working **Glass look** switch in Appearance. On shows a softly blurred backdrop in Settings and supported DocuFlow windows. Off switches to a solid background and clears the file wheel's blur.
- The preference is saved and defaults to On. Windows Transparency effects and high contrast can keep the background solid.
- The Release build passed. Verified On and Off with Windows Desktop Acrylic in light and dark mode, and checked that the switch saves its value and turns off the wheel's blur.

## 011 — 3 December 2026 — Colored sidebar icons

- Added 19 original full-color icons to the Settings sidebar, including Tutorials. Each icon reflects its page, such as a palette for Appearance and a keyboard for Keys.
- The sidebar uses system-colored symbols in Windows high contrast mode.
- The Release build passed. Rendered the complete sidebar in light and dark mode and checked that search and navigation still work.

## 012 — 3 December 2026 — Blue and orange sidebar icons

- Recolored the sidebar icons with blue, cyan, and orange sampled from the DocuFlow logo. The Release build passed, and all 19 icons were checked in light and dark mode.

## 013 — 3 December 2026 — Blue General icons

- Switched the General sidebar group to shades of blue. The Appearance palette and Shortcuts arrow now match the blue gear and keyboard.

## 014 — 3 December 2026 — Detailed sidebar artwork

- Redrew all 19 Settings sidebar icons using a wider range of colors, with highlights and small details suited to each page. Increased their display size to 24 pixels.
- The Release build passed. Checked the full sidebar in light and dark mode, including Settings search and page navigation.

## 015 — 3 December 2026 — Blue Appearance icon

- Restored the earlier blue palette icon for Appearance.

## 016 — 3 December 2026 — Slower page transitions

- Settings pages now fade in over 300 milliseconds and rise into place over 450 milliseconds.
- The Release build passed. Checked the timing, rapid page switching, and Reduce motion in a live Settings window.

## 017 — 3 December 2026 — Fade before glide

- New Settings pages start fully transparent. They fade into view for 300 milliseconds while holding still, then glide upward for 450 milliseconds.
- The Release build passed. Verified the two stages, rapid page switching, and Reduce motion in a live Settings window.

## 018 — 3 December 2026 — Synchronized page transitions

- Settings pages now fade in from fully transparent and glide upward at the same time. Both effects finish in 300 milliseconds.
- The Release build passed. Verified the timing, rapid sidebar switching, and Reduce motion.

## 019 — 3 December 2026 — Blue sidebar palette

- Recolored all 19 Settings sidebar icons in shades of blue, keeping their detailed shapes. The Release build passed and the icons were checked in light and dark mode.

## 020 — 3 December 2026 — Sidebar icon accents

- Wheel keeps its single blue disc. Wheels now shows two more widely spaced discs, one teal and one blue, so the two pages are easier to tell apart.
- Added mint and berry paint dots to Appearance, a violet pencil to Editor, and a teal arrow to Conversions.
- Checked all 19 icons in light and dark mode, tested sidebar navigation and search, and built the Release version.

## 021 — 3 December 2026 — Appearance settings check

- Removed the Reduce motion toggle and its saved preference. DocuFlow still follows the Windows Animation effects setting.
- Clarified that System follows the Windows app theme. Verified that all three themes apply immediately and that Glass look switches between acrylic and a solid background on this PC.
- The open wheel now updates when the theme or accent changes. Verified that Windows accent applies to the controls and wheel, and that turning it off restores DocuFlow blue.
- Enabled Small wheel size. Checked all four sizes in the preview and the normal wheel. The preview now rejects file drops and still closes automatically.

## 022 — 3 December 2026 — Shortcuts settings

- Organized the Shortcuts page, added help buttons, and updated the How it works guide to reflect the selected wheel key and centre-release setting.
- Added planned entries for using the file under the pointer, pasting an image or text as a file, re-sorting after a rename, and creating custom shortcuts and macros.
- Checked the existing controls, help popups, and Settings search in light and dark mode. The Release build passed.

## 023 — 3 December 2026 — Keyboard shortcut fixes

- DocuFlow keeps the active shortcut when Windows refuses a replacement. Settings explains the conflict so you can try another combination.
- Both reset options restore Ctrl + Alt + Space immediately when it’s available. If it’s busy, DocuFlow keeps the shortcut that already works.
- The guide and clipboard hint now show when the wheel shortcut is off or unavailable. Verified conflicts and resets with real Windows hotkey registrations.

## 024 — 3 December 2026 — Explorer right-click menu

- Added **Open in DocuFlow** to the desktop build’s File Explorer menu. On Windows 11, find it under **Show more options**.
- The command opens one wheel for the whole selection, including files and folders selected together. Windows can start DocuFlow in the background when it’s closed.
- The Shortcuts toggle adds or removes the menu and reports registration problems. Verified single-item selection, mixed selection, background launch, and cleanup with the Windows shell. The Release build passed.

## 025 — 3 December 2026 — Shortcuts placeholder controls

- Added visible disabled switches for Use the file under the pointer, Paste as a file, and Re-sort after a rename. Added a disabled Unlock button under Your shortcuts & macros.
- Kept the Planned labels beside the feature names and put the main shortcut rows in one continuous list.
- Verified the row order, placeholder controls, existing settings bindings, and help in light and dark mode. The Release build passed.

## 026 — 3 December 2026 — Clipboard shortcut fix

- Copied images now get separate temporary files, even when captured within the same second. An earlier image remains available to the wheel or a running job.
- DocuFlow retries a busy clipboard without pausing the Settings or wheel interface between attempts. If reading still fails, it asks you to copy the files or image again.
- Checked copied files and folders, same-second captures, image transparency, bitmap fallback, and the Explorer and Pictures destinations. The Release build passed.

## 027 — 3 December 2026 — File under the pointer

- Enabled **Use the file under the pointer** in Shortcuts. With nothing selected, the wheel shortcut can use the file you point at in File Explorer or on the desktop without changing the selection.
- Selected files take priority. If DocuFlow cannot identify a file under the pointer, the clipboard can still supply a file or image when enabled.
- Verified the saved switch, custom shortcut text, full Windows file paths, and rejection of ambiguous names. The Release build passed.

## 028 — 3 December 2026 — Paste as a file

- Enabled **Paste as a file** as an opt-in shortcut. Press Ctrl + V in the File Explorer file list to save a copied image as PNG or copied text as UTF-8 TXT.
- Copied files and folders still use Windows paste. Explorer text fields and other apps keep their usual Ctrl + V behavior. New files get unique, timestamped names.
- Verified the active Explorer folder, address-field exclusion, keyboard listener registration, image and text contents, and filename collisions. Rechecked the clipboard wheel fallback. The Release build passed.

## 029 — 4 December 2026 — Re-sort after a rename

- Enabled **Re-sort after a rename** in Shortcuts. It starts off and remembers your choice.
- When you rename a selected file or folder, DocuFlow reapplies the current sort order in that Explorer tab and keeps the renamed item selected.
- Verified a real Explorer rename moved the file into its new position and kept it selected. Checked that duplicate rename messages trigger one sort, and that switching the feature off or working in a different tab leaves the view alone. The Release build passed.

## 030 — 4 December 2026 — Your shortcuts and macros

- Replaced **Unlock** with **Add shortcut** in Shortcuts. Record a key combination, add one or more built-in conversion or tool steps, and arrange them in the order you want. Saved shortcuts can be edited, turned off, or deleted.
- Select files in File Explorer and press the shortcut to run the steps. One progress card shows the result. DocuFlow saves the finished files to your Conversions output location and keeps the originals.
- Verified the live Resize to 1920 px → WebP shortcut, saved step order, key conflicts, safe output naming, and what happens when a step is skipped or fails. The Release build passed.

## 031 — 4 December 2026 — Macros marked as planned

- Restored **Your shortcuts & macros** to a locked **Planned** card in Shortcuts. The app hides the editor and leaves macro hotkeys inactive.
- Kept the implementation and saved macros for later. Verified that a paused macro leaves its key combination available to the wheel and that saved steps survive a settings reload. The Release build passed.

## 032 — 4 December 2026 — Click instead of holding

- Fixed centre release so the wheel stays open when **Click instead of holding** is on, whichever release signal Windows delivers first. Letting go keeps the selection ready for the next click.
- Verified a live Windows drag into the centre and a separate outside click to dismiss it. Also checked that clicking an option runs one job, Esc cancels, and a centre release with the switch off cancels. The Release build passed.

## 033 — 4 December 2026 — Safer wheel keyboard shortcut

- Kept the wheel shortcut tied to the window and selection you started with. The automatic copy used for VS Code and some Explorer views stops if the focus changes or you start another action.
- The shortcut skips automatic copy when it cannot safely back up the clipboard. It only restores the old contents if the clipboard still holds the copy it requested.
- Verified the copy-and-restore path in VS Code and File Explorer, checked that a newer clipboard item is left alone, and rechecked shortcut conflicts and turning the shortcut off. The Release build passed.

## 034 — 4 December 2026 — Mouse shortcuts respect Pause

- Assigned mouse buttons keep their usual behavior while DocuFlow is paused or still reading the previous selection. Resume restores the wheel shortcut.
- Verified that pausing or switching the shortcut off mid-press handles both halves of the click consistently. Rechecked keyboard shortcut conflicts. The Release build passed.

## 035 — 4 December 2026 — Keyboard shortcut Pause and Resume

- Pause closes the wheel and releases its keyboard shortcut so other apps can use those keys. Resume tries to reclaim the saved shortcut if it’s enabled.
- If Windows can’t reclaim the keys, DocuFlow keeps your saved choice and shows **Retry shortcut** in Settings. You can also record or reset the keys while paused.
- Verified Pause, Resume, Retry after another window claimed the keys, editing and resetting while paused, and leaving an intentionally disabled shortcut off. The Release build passed.

## 036 — 4 December 2026 — Packaged Explorer menu

- Added **Open in DocuFlow** for files and folders to the MSIX package. It uses one wheel for the selection. The **Right-click menu** toggle controls whether the packaged command appears.
- Built an x64 test MSIX and checked that it contains the extension, that the toggle saves its state, and that the command handler accepts a mixed selection in one request.
- Windows blocked installing the unsigned test package on this PC. The installed Windows 11 menu and startup from the menu still need a signed package or a development machine that permits registration.

## 037 — 4 December 2026 — Shortcut conflicts and Explorer verification

- The wheel shortcut picker keeps Ctrl + C for Copy, Ctrl + V for Paste, and Shift + Alt + C for Copy Path in VS Code. It explains each reserved combination and keeps the picker open so you can try another.
- If an older setup saved one of those combinations, DocuFlow restores Ctrl + Alt + Space and keeps your shortcut switch and Paste as a file preference. Added a test for those upgrades and for valid custom shortcuts.
- The packaged Explorer command now gives DocuFlow the full paths of the selected items. Verified in a signed Windows 11 test package that the menu opens the wheel when DocuFlow is closed or running, including for a file and a folder selected together. Verified that the Settings toggle hides and restores the command.
