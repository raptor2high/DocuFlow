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
