# FreeRAR 0.3.10 feature comparison

The comparison uses the installed WinRAR 7.13 help topics for menus, archiving, extraction, settings, SFX, integration and the wizard. Public references include the [interface guide](https://techshelps.github.io/WinRAR/html/HELPInterfaceIntro.htm), [File](https://documentation.help/WinRAR/HELPFileMenu.htm), [Commands](https://documentation.help/WinRAR/HELPCommandsMenu.htm), [Tools](https://documentation.help/WinRAR/HELPToolsMenu.htm), [screenshots](https://www.win-rar.com/partners/affiliates/index.php?afid=500) and [product overview](https://www.win-rar.com/products-winrar.html).

## Implemented workflows and boundaries

| Area | Available in FreeRAR | Boundaries |
| --- | --- | --- |
| Language | Automatic Windows UI detection and 20 additional languages. Installer and Settings share the selector. | English fallback. Windows controls and some engine diagnostics use their own languages. |
| File | Open, Save a copy, drive and address controls, read password, clipboard, wildcard selection, invert, Exit | Session passwords only. Clipboard file copies expire on exit. |
| Commands | Add, extract, test, view, delete, rename, print, quick extract, comments, recovery data and lock | Print covers text up to 512 KiB. RAR locks require a single eligible RAR 5 archive. |
| Tools | Wizard, scan, convert, repair, self-extract, find, information, reports and benchmark | Find matches names in the current disk folder or whole archive. Scanning uses Windows AMSI with a size limit. The benchmark measures end-to-end processing. |
| Favorites | Save, navigate, keyboard shortcuts, remove | No custom descriptions or drag reordering. |
| Options | Default format, hidden files, toolbar visibility, list layout, folder tree, dark file list, import/export, session log and Windows integration | No third-party themes or persistent password manager. |
| Updates | Daily GitHub release checks and one-click verified updates, including portable copies | Shared installations require Windows administrator approval. |
| Help | Searchable offline manual, related topics, keyboard shortcuts and F1 help in dialogs | Detailed articles are in English. Navigation, quick start and command labels follow the interface language. |
| RAR | Open-source rars worker, RAR 5 compression, encrypted headers and payloads, solid mode, optional BLAKE2sp and quick-open data, recovery records, split-volume creation and reading | Writes RAR 5 only. No separate REV generation, editing across split sets or guaranteed recovery of arbitrary damage. |
| Add dialog | Multiple files and folders, method and dictionary choice, verification, named profiles, dated names, previous-version backups, comments and encryption | Rebuild-based edits can change metadata. No mirrored synchronization, individual file version chains or full NTFS permission backup. |
| Extract dialog | Destination tree, create folders, replace/update/freshen, ask/skip/rename, flatten, filters, time preservation and Explorer display | Unsupported link types, duplicate names and unsafe Windows paths are rejected. |
| Parallel processing | ZIP entry and large-file compression, LZMA2 blocks, RAR workspace scheduling, small-file output | The decoder still consumes solid streams in order. Overwrites and flattened output stay ordered. |
| Background extraction | Start in the notification area or move a running extraction there. Restore, pause, continue or cancel from the tray. | Pause is cooperative. The window shows current file and overall progress, speed, elapsed time and estimated time left. Streamed totals are approximate. Separate processes can run concurrently. |
| Drag and drop | Open an archive on the toolbar or address bar. Drop files into the current archive folder or copy selected files and folders out to Explorer. | Copy only. Dragging out uses temporary space. Targets must support Windows file drops. |
| Explorer | Per-user or administrator-approved all-users setup, verified file associations and direct native commands for single and multiple selections | Send to is per-user only. Windows retains control over defaults. Windows 11 exposes the classic menu under Show more options. |
| Self-extracting archives | Standalone interactive ZIP extractor with integrity verification | No embedded setup scripts, silent execution, custom logos or RAR-format SFX. |
| Automation | Command targets for Explorer, direct path opening, build script, tests and Windows CI | Does not implement WinRAR's full command-line language, configuration syntax or scripting. Email drafts require a compatible MAPI desktop client. |

## Remaining compatibility work

- Extend read coverage for CAB, ISO, LZH, UUE, legacy split naming and unusual ZIPX methods. Add independent test fixtures for the additional readers.
- Extend search to file contents, archive-recursive disk searches and in-place editing of nested archives.
- Extend archival metadata handling, encrypted edits, per-file time and permission controls, recovery volumes and advanced filters.
- Add Windows 11 compact menu integration, broader DPI and accessibility testing, and publicly trusted Windows signing.

## Engineering references

- [bitplane/rars 0.13.6](https://github.com/bitplane/rars/tree/v0.13.6) and [writer limits](https://github.com/bitplane/rars/blob/v0.13.6/docs/writer-limits.md)
- [Published RAR 5 format](https://www.rarlab.com/technote.htm)
- [Windows Default apps](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-default-apps-settings), [Explorer menu handlers](https://learn.microsoft.com/en-us/windows/win32/shell/context-menu-handlers), and [AMSI](https://learn.microsoft.com/en-us/windows/win32/api/amsi/nf-amsi-amsiscanbuffer)
