# FreeRAR 0.1 release plan

One Windows desktop executable with local libraries, a familiar two-mode file browser and no shell installation. Keep FreeRAR code and artwork under MIT. Review scope and checks at each milestone.

| Milestone | Exit criteria |
| --- | --- |
| M1 Foundation | Windows solution, locked dependencies, license, design references and build plan |
| M2 Formats | List, create, view, test and selectively extract real RAR, 7Z, TAR, GZ, TAR.GZ and ZIP files. Check output with independent tools. |
| M3 Desktop | Six menus, matching command order and shortcuts, original toolbar, dialogs, navigation, favorites and cancellation |
| M4 Data protection | Check Windows paths, links, overwrite choices, damaged input, cancellation, editing and source preservation |
| M5 Release | Record at least two review cycles, repeat after corrections, verify clean build and portable ZIP, tag tested commit |

## Decisions

- Use .NET Framework 4.8 Windows Forms and the MIT-licensed SharpCompress package. Windows supplies the UI runtime. No browser engine or background service.
- Write stored RAR 5 blocks directly from the [published format](https://www.rarlab.com/technote.htm). Never substitute ZIP bytes for another format. Separate any optional proprietary compressor from our distribution.
- Treat archive names as untrusted. Never execute a member on double-click. Stage new files before replacement. Keep paths and timestamps where supported.
- Match the [interface manual](https://techshelps.github.io/WinRAR/html/HELPInterfaceIntro.htm), [command shortcuts](https://documentation.help/WinRAR/HELPCommandsMenu.htm), installed WinRAR 7.13 help and [official screenshots](https://www.win-rar.com/partners/affiliates/index.php?afid=500) for navigation and dialog layout. Use original code, icons and help.
- Run the same Windows verification script locally and in CI. Record release checks, corrections and deferred features in the review log.
