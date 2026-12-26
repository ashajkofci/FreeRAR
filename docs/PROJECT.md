# FreeRAR 0.2 release plan

| Milestone | Implementation | Acceptance |
| --- | --- | --- |
| RAR engine | Link the Rust rars library into the isolated freerar-engine process. Keep passwords off command lines. | Verify compression, encrypted headers, solids, splits, checksum failures and recovery without invoking a proprietary writer. |
| Windows integration | Per-user NSIS setup, Explorer commands, Send to, default-app registration and uninstall | Compare file hashes in an isolated install, remove the install, check registry behavior under a temporary key and preserve existing handlers. |
| Desktop features | Cover the Commands and Tools menus, profiles, backups, nested preview and advanced extraction | Compare the manual and running UI. Publish the supported boundaries in [FEATURES.md](../FEATURES.md). |
| Release | Test locked source builds, audit dependencies and record review cycles | Ship a Windows x64 installer, portable ZIP and tagged source. |

## Design decisions

- FreeRAR code remains MIT. The Apache-2.0 RAR library is a separate dependency. The worker reads a single JSON request and returns metadata or verified member streams. The Windows parent validates destination paths and publishes completed files.
- The installer registers supported handlers and opens the supported Windows settings screen. The user decides which file types to associate. The portable distribution remains available.
- The SFX stub only extracts user-selected data. It does not start embedded software. Profiles exclude passwords.
- Keep regression tests independent of a user's file associations. External comparison tools are optional test inputs only.

## Historical 0.1 release plan

One Windows desktop executable with local libraries, a familiar two-mode file browser and no shell installation. Keep FreeRAR code and artwork under MIT. Review scope and checks at each milestone.

| Milestone | Exit criteria |
| --- | --- |
| M1 Foundation | Windows solution, locked dependencies, license, design references and build plan |
| M2 Formats | List, create, view, test and selectively extract real RAR, 7Z, TAR, GZ, TAR.GZ and ZIP files. Check output with independent tools. |
| M3 Desktop | Six menus, matching command order and shortcuts, original toolbar, dialogs, navigation, favorites and cancellation |
| M4 Data protection | Check Windows paths, links, overwrite choices, damaged input, cancellation, editing and source preservation |
| M5 Release | Record at least two review cycles, repeat after corrections, verify clean build and portable ZIP, tag tested commit |

### 0.1 decisions

- Use .NET Framework 4.8 Windows Forms and the MIT-licensed SharpCompress package. Windows supplies the UI runtime. No browser engine or background service.
- Write stored RAR 5 blocks directly from the [published format](https://www.rarlab.com/technote.htm). Never substitute ZIP bytes for another format. Separate any optional proprietary compressor from our distribution.
- Treat archive names as untrusted. Never execute a member on double-click. Stage new files before replacement. Keep paths and timestamps where supported.
- Match the [interface manual](https://techshelps.github.io/WinRAR/html/HELPInterfaceIntro.htm), [command shortcuts](https://documentation.help/WinRAR/HELPCommandsMenu.htm), installed WinRAR 7.13 help and [official screenshots](https://www.win-rar.com/partners/affiliates/index.php?afid=500) for navigation and dialog layout. Use original code, icons and help.
- Run the same Windows verification script locally and in CI. Record release checks, corrections and deferred features in the review log.
