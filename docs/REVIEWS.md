# FreeRAR 0.3.10 review log

1. [Explorer and file opening](https://github.com/ashajkofci/FreeRAR/actions/runs/52040134341) covered Unicode commands, large selections and file associations. The Windows tests created and unpacked 400 files through the installed Explorer extension. Separate runs verified 2,600 files each for RAR, ZIP and 7Z.
2. [Drag extraction](https://github.com/ashajkofci/FreeRAR/actions/runs/52043314475) covered selected-entry totals, tray controls, password prompts and late cancellation. The native Windows folder tests also verified three 1,100-file transfers and empty destinations after cancellation.
3. [Shared selection handling](https://github.com/ashajkofci/FreeRAR/actions/runs/52045217249) covered matching, clipboard transfer, edited temporary files and permissions after switching archives. Testing 4,096 selected entries in one 8,192-file ZIP took a median of 280 ms after indexing, down from 1,058 ms across five runs per build. This measures the Test command on that ZIP.
4. The [published update test](../.github/workflows/test-update.yml) uses the original 0.3.9 downloads and exercises portable, current-user and all-users upgrades. It checks the installed version, package files and settings after the update link is clicked. Run it once 0.3.10 is the latest stable release.

# FreeRAR 0.3.9 review log

## Updater

1. Reviewed startup and manual checks together. A manual check now supersedes a pending automatic check and refreshes the daily cache. Tests cover stale and malformed entries, cancellation and an unavailable cache. Installation still requires verification of the signed manifest and installer.
2. Tested the signed setup against a separate copy of the published 0.3.8 portable ZIP. An existing folder named README.md could be displaced. The installer now rejects a folder or reparse point where a package file belongs. Repeated the conflict and locked-DLL tests and verified that the original files survived rollback. A successful update matched all 18 package files and kept a personal file.
3. Reviewed all-users elevation and restart. The initiating process checks the registered version when elevated setup returns. Added a separate [live Windows test](../.github/workflows/test-update.yml) for the published 0.3.8 update link. Run it after a newer release becomes the latest stable download.

## Drag and drop

1. Compared [WinRAR's drop targets](https://documentation.help/WinRAR/HELPWinShellDrag.htm) with the FreeRAR file list, toolbar and address bar. Tested opening an archive, adding to one, read-only targets and self-drops. Only copy operations are offered.
2. Checked the selection inside a subfolder across RAR, ZIP, 7Z, TAR and TAR.GZ. Verified Unicode names, zero-byte files, empty folders, omitted siblings, an unchanged source archive and a separate GZ stream.
3. Deferred extraction until a destination accepts the drop. Tested cancellation, an archive changed during the drag, encrypted ZIP and RAR files and declining the password prompt.
4. Checked copies between archive folders. Opening a dragged archive uses a separate read-only temporary copy. The default destination for a new archive stays outside the temporary source folder.
5. Reviewed cleanup with delayed readers, locked files and a closing window. Cleanup now retains files added or edited by a recipient and retries locked copies on close.
6. Exercised the [Windows folder drop target](https://learn.microsoft.com/en-us/windows/win32/api/oleidl/nf-oleidl-idroptarget-dragenter) directly. A 120-cycle stress run included 80 copies and 40 drag leaves across five formats. These are automated shell and control tests without mouse input. The signed Release build passed all 89 checks with interoperability enabled.

# FreeRAR 0.3.8 review log

## Round 1 · Release identity

Reviewed the existing per-build Authenticode certificate and added a separate update public key. The release workflow signs the exact SHA256SUMS.txt bytes and checks its signature against the key in the tagged source before publication. The client limits downloads to GitHub HTTPS hosts, accepts only newer stable versions and verifies the signature and versioned installer digest before launch. The tests reject altered manifests, duplicate entries, incorrect versions, damaged installers, invalid redirect targets and mismatched keys.

## Round 2 · Settings and installation scope

Ordinary silent setup would have applied installation defaults again. The update path now stages the package beside the installed files, waits for FreeRAR to exit and replaces only package files. It skips settings, registration and shortcut creation. A locked Explorer DLL triggered rollback in the local portable test. All 18 original files were preserved. An isolated restart test waited for the parent to exit before launching a replacement program.

## Round 3 · Verification

The .NET Framework 4.8 client connected to the public GitHub API using the system TLS defaults. A separate legacy-target test harness initially failed negotiation and was corrected to match the application target. Protected downloads without a manifest signature were rejected. The Release suite passed 74 local checks including interoperability, and the [disposable Windows test](https://github.com/ashajkofci/FreeRAR/actions/runs/52032006892) verified both installation scopes, rollback, portable mode, file associations, shortcuts and an unchanged settings file. Windows controls any administrator consent prompt. The new updater requires a one-time manual upgrade from releases through 0.3.7.

# FreeRAR 0.3.7 review log

## Round 1 · Signing boundaries

Reviewed packaging order and which files FreeRAR produces. The application, archive engine, Explorer extension and setup helper are signed in a staging directory. NSIS signs the uninstaller before embedding it, and the finished installer is signed last. Dependencies retain their upstream signatures. The app now contains the self-extractor template so user-created executables do not inherit the project's signature.

The Windows release build passed all 71 local checks with `-Interop`, including valid and damaged self-extracting archives. All 18 files shared by the installer and portable ZIP matched. The Authenticode certificate is self-signed, and Windows reported an untrusted root on the test PC, as expected.

## Round 2 · Independent verification

An isolated installation exposed a syntax error in the signature checker. After correction, the clean build passed 68 checks without the optional external tools. The verifier checked all six Authenticode signatures, including the installed uninstaller, against the build's public certificate. Negative controls rejected an unsigned binary and a binary signed by a different build. The isolated uninstall completed and no temporary signing certificate remained in the personal store. No Windows root certificate was installed.

## Round 3 · Release automation

Reviewed workflow permissions, package integrity, manifest handoff, tag checks and rerun behavior. The release job requires the five internal binary names and adds the installer, portable ZIP and SHA256SUMS.txt to the signed provenance statement. Workflow lint passed. Local simulations exercised valid and invalid versions, drafts, existing releases, changed tags, corrupt manifests and missing binary records. Only the valid scenario reached the mock publish step.

See [verification instructions and limitations](SIGNING.md).

# FreeRAR 0.3.6 review log

## Round 1 · Extraction workflow

Compared WinRAR 7.13 help with the [progress window documentation](https://acritum.com/software/manuals/winrar/html/helpexecarccmd.htm) and the [temporary folder FAQ](https://documentation.help/WinRAR/HELPFAQ.htm). FreeRAR keeps the current file above a second bar for the entire batch. The header identifies the archive and its position in the batch. The window shows recent speed, active elapsed time and estimated time left. Background hides the windows and keeps the overall progress in the notification area.

Normal Extract To operations still stage each file beside its destination and check it before the final move. This avoids copying a complete extraction from the system temporary folder, including across volumes. Nested archive viewing and clipboard staging are separate operations and were left unchanged.

## Round 2 · Totals and timing

The estimate shares the extraction filter, including selected folders, prefixes and include/exclude masks. It uses archive metadata for indexed formats and marks stream estimates with ≈. A batch of empty files falls back to counting completed files. Skips advance progress without inflating speed. Pauses and time spent in questions are excluded. The overall percentage stays below 100 until the last write succeeds.

A 16-file TAR.GZ test initially showed 99% at every entry because the decoder buffered the entire compressed input. The estimate now also checks decoded TAR position against the gzip size. The regression verifies less than 10% at the first file and 40–60% at the midpoint. Gzip's size field wraps at 4 GiB, so these totals remain estimates.

## Round 3 · Window and release checks

Rendered the WinForms window with sample data in English, French, German, Arabic and Simplified Chinese. Adjusted native bar animation and right-to-left layout. Checked label widths in all 22 locales. The UI tests exercise separate current and overall percentages, tray state, restoration, cancellation, and exclusion of pauses and questions from the timer. The test waits for the worker before pausing it.

The Release build passed 71 checks with `-Interop` and native Explorer menu checks. The stress suite passed 100 paused RAR cancellations and 288 mixed-format SHA-256 checks. The installer is unsigned.

# FreeRAR 0.3.5 review log

## Round 1 · Benchmark design and compatibility

Ran the 0.3.4 archive code and the updated code against a deterministic 512 MiB file and 10,000 files of 8 KiB each. The optional `tests/Compare.ps1` runner times one process at a time, excluding fixture creation, verification and cleanup. It measures archive creation with the optional second verification pass disabled. The application still tests new archives by default. All extractors receive the same archive for each format and dataset. The runner checks paths, lengths and SHA-256 digests, and uses 7-Zip to unpack every newly created archive.

The encoder review found that the [managed 7Z writer](https://github.com/adamhathcock/sharpcompress/blob/0.50.12/src/SharpCompress/Writers/SevenZip/SevenZipWriter.cs) compresses files individually. FreeRAR now groups small files into limited solid blocks and streams large members through a multithreaded LZMA2 encoder. The existing native helper also compresses independent raw DEFLATE chunks. ZIP headers and the central directory remain in input order. Encrypted ZIP writing is unchanged.

## Round 2 · Memory, file handling and cancellation

Reviewed each buffer limit, temporary output, exception and cancellation path. Each ZIP batch contains at most 64 small members. Large unencrypted ZIP entries can use one temporary compressed file. A high-entropy sample exposed expansion at the fast setting. The writer now stores the member if DEFLATE would enlarge it. Tests cover incompressible and compressible members, non-aligned chunk tails, empty directories, Unicode names, timestamps, selection and cancellation.

Only complete, verified small files enter the parallel write queue. The queue drains before normal overwrite questions and before a password retry. An early change to the pause checkpoint caused two cancellation regressions. Restored the checkpoint for streamed writes, then verified cancellation and cleanup for both ZIP and RAR. Full 7Z passes may use the native decoder. Individual selections and previews retain their existing access path. The native decoder keeps a memory limit. This restricts single-stream parallelism.

## Round 3 · Worker limits and release checks

Measured the RAR worker at several thread counts. A uniform eight-thread limit slowed the small-file workload on the 24-thread test machine. RAR creation can now use up to 24 threads when at least 6 GiB of memory is available, with a separate 768 MiB maximum compression workspace budget. This scheduling budget does not cap total process memory. ZIP and 7Z use smaller work groups. Comparing compiler profiles did not justify increasing the native helper from 4.18 MB to 5.53 MB.

Rechecked the final diff, Rust formatting, dependency inventory and license notices. The Windows Release build passed 69 checks with `-Interop` and the native Explorer menu tests. The stress run verified 100 paused RAR cancellations and 288 output hashes. WinRAR 7.13 independently unpacked new RAR, ZIP and 7Z fixtures. All 19 files matched the isolated installation, setup payload and portable ZIP. Verified that the timed FreeRAR binaries matched the packaged binaries. The installer remains unsigned.

# FreeRAR 0.3.4 review log

The review covered the 0.3.3 extraction workflow and shared file replacement code. Tests used generated files on Windows 10 x64.

## Round 1 · Password retries

A ZIP with a plain entry followed by an encrypted entry replayed the first write on retry. In Rename mode this produced duplicate copies. FreeRAR now retains completed entries and earlier skip decisions during the single retry. Tests cover all four conflict modes, an incorrect session password, and password prompts for encrypted RAR, ZIP and 7Z. A file error mentioning `password.txt` no longer triggers a password prompt.

## Round 2 · File manager and Explorer

An existing file named `readme.txt` stopped batch extraction of `readme.txt.zip` because the suggested output directory was occupied. Explorer's menu could also show a different name from the directory it created. Both the managed and native regression checks failed before the fix and passed afterward. A portable background run with a ZIP and RAR sharing a stem preserved all three conflicting files and produced two separate folders with matching output hashes.

## Round 3 · Concurrent edits

An equal-length rewrite with the previous modification time could go undetected. Tests reproduced lost changes during overwrite confirmation and archive rebuild. FreeRAR now also compares [Windows change time](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_basic_info) where available. Replacing the input ZIP while a password prompt was open also reproduced mixed output. A changed source now stops the retry and preserves previously completed files.

These checks do not lock files. If the filesystem does not expose a usable change time, only size and modification time are available. A write between the final check and replacement is still possible.

## Round 4 · RAR cancellation

A paused extraction sometimes returned access denied when cancellation and cleanup both tried to stop the helper. The [Windows termination API](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-terminateprocess) can return this error after a process exits. Only one caller now initiates termination. The repeated cancellation test failed before the correction and passed on two consecutive 100-run checks afterward. Each cancellation retained the previous file and removed the staged copy.

## Round 5 · Verification

Reviewed the final changes and regression tests, checked whitespace, and rebuilt with warnings treated as errors. All 63 local checks with `-Interop` passed, along with native Explorer tests. The release stress run verified 288 SHA-256 digests across RAR, ZIP, 7Z, TAR, TAR.GZ and GZ using 1, 2, 4 and 8 workers. Each group ran the same 24 independent jobs three times.

All 19 runtime and documentation files matched between the build, portable ZIP, setup payload and isolated installation. The isolated uninstall completed and an unelevated machine installation request stopped before writing files. The binaries remain unsigned.

# FreeRAR 0.3.3 review log

## Cycle 1 · Background extraction and collisions

Compared the installed WinRAR 7.13 help with its documented [progress window](https://acritum.com/software/manuals/winrar/html/helpexecarccmd.htm) and [advanced extraction options](https://documentation.help/WinRAR/HELPExtractAdvOptions.htm). FreeRAR 0.3.2 had a worker and a modal cancel dialog. The new extraction window can move a batch to the notification area, restore it, pause, continue or cancel. A real WinForms message loop exercised foreground and background transitions, a worker question, failure cleanup, a nested modal archive and cancellation from an Explorer job. The test invokes the restore handler programmatically. It does not click a physical Windows tray icon.

Eight simultaneous writers reproduced late destination conflicts in Skip, Rename and Ask. The revised move keeps the verified staging file until the conflict is resolved. In Rename mode the eight workers produce complete copies without replacing the pre-existing file. Skip produces one file. Ask produces one file and seven questions when replacement is declined.

## Cycle 2 · Overwrite and cancellation safety

A second review found that a change during a question about an already existing file could escape the late-conflict check. The regression first failed and now passes. Both paths compare the destination's size and last-write timestamp with their pre-prompt values before replacing. This check does not lock the file. An edit preserving both values could go undetected.

Paused ZIP and RAR extraction with a staged file open, then cancelled. The existing file survived and the staging file was removed. Pause takes effect at a processing checkpoint. Cancellation does not remove files already completed in a batch.

## Cycle 3 · Release and concurrent extraction

Reviewed the final file publication paths, worker lifetime, owner restoration and shell arguments. Built with warnings treated as errors. All 59 local checks passed with `-Interop`, plus the native Explorer menu checks. Compared the 19 files from setup, portable ZIP and an isolated installation, then verified removal. The non-elevated all-users test returned Windows error 740 without writing files.

Ran WinRAR 7.13 with `x -ibck` and FreeRAR with `--folder --background` on the same RAR and ZIP archives. Checked in-place, foreground and separate-folder FreeRAR commands and eight simultaneous FreeRAR RAR/ZIP processes. A second comparison ran eight concurrent background processes per application against RAR and solid 7Z archives with nested directories and Unicode names. All 256 SHA-256 checks passed for each application. These were correctness checks.

### Reproducible worker test

On Windows 10 Pro x64, Intel Core i9-12900K, 24 logical processors, run `.\tests\bin\Release\net48\FreeRAR.Tests.exe --stress` after building. Each run extracts 24 independent jobs into separate directories. Four jobs use each of RAR, ZIP, 7Z, TAR, TAR.GZ and GZ. Each output is 8 MiB from the same seeded mix of random and repeated blocks. Three runs per worker count produced 288 files totaling 2.25 GiB. All SHA-256 checks passed.

| Workers | Three runs (seconds) | Median (seconds) | MiB/s |
| ---: | --- | ---: | ---: |
| 1 | 0.778, 0.756, 0.742 | 0.756 | 253.9 |
| 2 | 0.385, 0.389, 0.379 | 0.385 | 498.6 |
| 4 | 0.212, 0.206, 0.213 | 0.212 | 906.2 |
| 8 | 0.151, 0.146, 0.150 | 0.150 | 1277.3 |

Timing includes starting worker threads, decoding and writing 192 MiB per run. It excludes archive creation, hashing and cleanup. Input files may be cached. The results measure independent archive jobs on this PC. A single selection still runs in order, and a single archive can scale differently.

# FreeRAR 0.3.2 review log

## Cycle 1 · File associations

The previous setup listed FreeRAR under Open with and launched the Windows settings page. That registration did not associate an extension with the FreeRAR file class. Reviewed both scopes and added reversible class mappings for selected types. Checked repeat installation, deselection, registration without binding, preservation of a later third-party choice and upgrade cleanup of the old static submenu.

The first remote integration test found that a registered class can coexist with Windows returning OpenWith.exe as the effective handler. The tests now check both the executable registered with the class and the effective shell result. The application uses the actual result to list unresolved types and offers the corresponding file's Properties dialog. It does not edit the protected Windows UserChoice. The [per-user check](https://github.com/ashajkofci/FreeRAR/actions/runs/52009650492/job/160808780960) verified all six requested class mappings and open commands. The hosted Windows account returned the picker for RAR, 7Z, TAR, GZ and TGZ and Explorer for ZIP. FreeRAR correctly listed all six as requiring confirmation. Registration alone therefore does not guarantee double-click ownership. A local read-only test displayed the existing .gz handler correctly. The last interactive Change selection was not exercised.

## Cycle 2 · Native Explorer commands

Compared noninteractive shell queries of WinRAR 7.13 and FreeRAR for regular files, folders, single archives, mixed selections and multiple archives. FreeRAR uses original icons, direct commands, dynamic names and a native x64 COM adapter. Verified the order, translated filename placeholders, folder names, escaped ampersands and multipart and TAR.GZ stems. Reviewed command quoting and added handling for Unicode verbs. Tested separate, shared and in-place extraction on RAR and ZIP files and compared output hashes.

The [Windows installation test](https://github.com/ashajkofci/FreeRAR/actions/runs/52009050842) activated the registered extension and invoked its quick RAR creation and named extraction commands. Both file classes resolved to the packaged executable when queried by ProgID. On that fresh Windows image, the effective associations for RAR and 7Z still required the Windows chooser.

## Cycle 3 · Packaging

The local release suite passed 51 checks plus the native menu tests. All 19 runtime and documentation files matched the installer, portable ZIP and isolated installation. The test uninstaller cleaned up the temporary installation. Inspected localized dialog sizing across all 22 locales. Email composition requires a compatible desktop MAPI client. No email was sent, and no existing user file association was changed. The Windows 11 compact menu remains outside this classic-menu implementation.

# FreeRAR 0.3.1 review log

## Cycle 1 · Installation scope and permission handling

Reviewed scope selection, the Windows runas request, the cancellation path, installation destinations and registry ownership. The default current-user path requires no elevation. The elevated child accepts a numeric selection and uses a fixed Program Files destination. User preferences and the optional Default apps screen stay in the original process context. The shared uninstaller requests elevation if needed.

Tightened validation of machine-only commands and avoided unnecessary write access to unrelated registrations. Extended the isolated installer build to execute the permission check. Running its machine request without elevation returned Windows error 740 before creating any files. The tests simulate consent, denial and child failure without asking for credentials.

## Cycle 2 · Windows integration and release

- Reviewed both shortcut locations, the uninstall keys and the account-specific settings behavior. Checked all 44 combinations of the two installer states and 22 UI locales at the test scale.
- All 48 local checks passed with external interoperability enabled. The release compiled without warnings. Verified the 18 distribution files and the installer welcome page, removed the temporary installation and tested a RAR made by the portable build with 7-Zip.
- The [branch run on GitHub](https://github.com/ashajkofci/FreeRAR/actions/runs/52006228776/job/160797737797) installed for one account and all accounts on the same disposable Windows machine. It verified separate file type selections, shortcuts, Explorer registration and independent removal. The hosted runner is already elevated, so it cannot exercise the interactive Windows consent dialog.
- No changes were made to the developer computer's actual default apps or Windows installation. Send to remains an account-specific shortcut in the personal installer.

# FreeRAR 0.3.0 review log

## Cycle 1 · Locale coverage and dialog layout

Reviewed the interface strings, Windows locale fallback, ZIP and RAR compression settings, and the setup choices. Added 20 languages to English, with both Simplified and Traditional Chinese. The catalogs contain locally generated machine translations and manually edited terms. No translation service or model is needed at runtime. Checked all locale columns and rewrote common labels, compression vocabulary and destructive choices where needed. The layout check identified 31 potential overflows. Adjusted button widths and labels and added regression coverage for long translations.

## Cycle 2 · Live Windows checks

The setup page and application both picked French from the Windows UI. The setup page switched to English and Arabic with the existing extension selection preserved. Reviewed the archive view and Ctrl+S preferences on Windows. Removed a label overlap at the language selector, used whole rows in its dropdown and added an overlap check. The redesigned welcome page has a distinct application identity. The main UI can switch languages without closing the archive. Windows-provided dialogs and third-party diagnostics can still use other languages.

## Cycle 3 · Release verification

All 46 local checks passed with the optional external interoperability tests, including coverage of the 22 locale choices, selection persistence, settings compatibility, Windows associations under a test key and complete translation rows. The layout check of five screens in 22 locales produced no remaining text-size findings at the test scale. This is not native-speaker certification or comprehensive high-DPI testing.

Verified that all 18 distribution files matched across the build output, portable ZIP, production setup payload and a temporary test installation. Checked the embedded welcome executable separately and verified cleanup with the test uninstaller. The portable build produced a RAR accepted by 7-Zip. The test installation bypassed user registration and shortcuts. The active account's file associations and defaults were left alone.

The GitHub Actions branch run [52004323384](https://github.com/ashajkofci/FreeRAR/actions/runs/52004323384) built and uploaded a separate 0.3.0 installer, portable ZIP and checksums. The workflow also runs on the default branch. The project notice is included in both distributions. It clarifies attribution and licensing and does not constitute trademark clearance.

# FreeRAR 0.2.0 review log

Local Windows 10 x64 review. See the [coverage matrix](../FEATURES.md) for how individual features compare to WinRAR 7.13. These are developer review passes, not independent security certification.

## Integration

The Rust worker links bitplane/rars 0.13.6 directly. The earlier proprietary compression process was removed. The first interoperability pass exposed a volume numbering mismatch and a WinZip AES read failure. The worker now supplies the actual output paths and encrypted ZIP reads use SharpZipLib. The original 25 checks passed again, followed by new coverage of encrypted RAR and ZIP, split RAR and recovery of a deliberately changed payload.

## Cycle 1 · Archive creation and publication

Reviewed the new codecs, temporary paths and replacement checks. Isolated native RAR scratch output so cancellation cannot leave partially published archives. Rejected mixed numbering of pre-existing sets and preserved the first filename returned by the backend. Added tests for cancellation and conflicting sets. All 39 checks passed at 529e8eb.

## Cycle 2 · Windows and archive navigation

Invoked the Explorer command targets for RAR, ZIP and 7Z with paths containing spaces. Extract here and Extract to folder reproduced the sample file hashes. A second quick RAR creation produced a numbered sibling. Inspected the General and Advanced tabs on Windows. Aligned Tools with the documented command order while retaining the toolbar order. Added temporary read-only navigation for nested archives.

A Windows console set to UTF-8 intermittently exposed a preamble before the worker request. Reproduced the failure explicitly, handled the preamble and added a Unicode filename regression. Verified 41 checks at 484bc65. Seven additional fixtures from the upstream rars crate passed the native test operation, including a DOS-era archive, legacy PPMd and solid data, encrypted RAR 4.2 headers, and RAR 5 and 7 data.

## Cycle 3 · Self-extraction and error handling

Ran a generated self-extractor in verification mode and checked that a damaged counterpart fails. Reviewed cancellation, library loading and recovery from failed Explorer commands. Rebuilt from exported sources with locked Cargo and NuGet dependencies, the .NET 9.0.302 SDK, Rust 1.101.0 and NSIS 3.11. Release build passed with zero warnings and all 42 checks. The NuGet vulnerability audit reported no known vulnerable direct or transitive packages. The worker imports only Windows system libraries.

## Cycle 4 · Installer UI

Fixed clipping of TGZ and a remaining overlap between the first two checkboxes. Recompiled the setup program and confirmed that ZIP can be deselected independently. Cancelled the production setup before it could change the active account.

## Cycle 5 · Release checks

Inspected the final NSIS layout, verified the release file list and compared hashes of all 17 files across the production installer, portable ZIP, test installation and source build. The verification installer used a unique temporary folder with shortcut and registration changes disabled. Its uninstaller removed that folder. A separate registry test used an isolated key to verify selected handlers, submenu command quoting, cleanup and preservation of a pre-existing ZIP handler. The unpacked portable build created a compressed RAR accepted by 7-Zip.

Production installation, default-app confirmation, live Explorer menu rendering, Windows 11 and other display scales remain unverified. Printing and AMSI depend on the local provider and were not exercised against a live printer or security product. No public release or remote CI run was performed.

# FreeRAR 0.1.0 review log

Windows 10 x64, .NET Framework 4.8 target, .NET SDK 9.0.302. These are local developer reviews and checks. The Windows CI workflow is committed for use when a remote is configured.

## Integration checks

The first independent reads found code-page substitution for Unicode ZIP and TAR names, non-seekable TAR.GZ handling, and an optional RAR directory CRC. Explicit encoding and streaming fixes resolved those issues. ZIPs still drew a header error from 7-Zip. The platform ZIP writer passed the same checks. A Windows startup test caught an invalid unmodified Multiply menu shortcut. The file list now handles it directly.

A live Windows run opened and tested an externally produced solid 7Z with Alt+T. Alt+E extracted three files whose hashes matched the inputs. Backspace returned to the archive's parent. Alt+A created a RAR accepted by UnRAR. The status bar undercounted nested file sizes.

## Cycle 1 · Format integrity and navigation

Reviewed the archive streams, member model, selection and path checks at `7e7be4b`. Damaging or truncating a gzip trailer could escape detection after the TAR end markers. Verification now counts and checksums all expanded bytes, including padding. Added separate corruption and truncation tests. Folder totals include descendants without mutating the underlying archive entries. Verified an external password-protected solid 7Z and TAR.GZ.

Result at `ffb940f` was 20 passing checks. An external Windows tar 3.8.9 process exited with 0xC0000005 while creating a fixture containing a non-Latin filename on this host. The Windows tar interoperability test uses an ASCII path. FreeRAR's own TAR and TAR.GZ round trips still exercise accented and CJK names. FreeRAR does not use Windows tar at runtime.

## Cycle 2 · Editing and overwrite behavior

Reviewed replacement and cancellation code and the existing-archive Add workflow. Changed Add to merge by default, added a separate confirmed full-replacement choice, rejected self-import and duplicate source names, and checked destination length and timestamp before replacement. Regression tests simulate a concurrent change and a corrupt extraction over an existing file.

Result at `27bc4e3` was 23 passing checks. Replacement is per file. Concurrent changes with identical timestamps and sizes are outside this check.

## Cycle 3 · Windows integration and packaging

Reviewed batch paths, clipboard staging, download zone handling, the license inventory and the release file list at `c7a4a34`. Relative dialog paths now resolve against the suggested folder. Batch extraction disambiguates archives sharing the same stem. Opening a path directly avoids a startup scan of Documents. Added regression checks for relative names, colliding destinations and NTFS zone propagation.

Result at `323584c` was 25 passing checks, including optional interoperability tests. No compiler warnings. NuGet reported no known vulnerable packages in the direct or transitive dependency list during the local audit.

## Cycle 4 · Release verification

- Reviewed the cycle 3 diff and checked whitespace and Git object integrity.
- Cloned the local bare repository into an empty folder, confirmed tracking and fast-forward sync, then ran `./build.ps1 -Interop` with locked restore and warnings as errors.
- All 25 checks passed. The checkout remained clean. The independent tools were 7-Zip 22.01, RAR and UnRAR 7.13, and Windows tar.
- 7-Zip tested the 13-file portable ZIP. Every expanded file matched its build or source counterpart. The archive was 1,866,356 bytes, expanding to 3,765,887 bytes.
- Started the unpacked executable outside the build tree, navigated a RAR, confirmed the corrected nested size, previewed text and created a 7Z. 7-Zip tested that output successfully.

No further code corrections arose in this cycle. The release is unsigned. Windows 11 and high-DPI displays were not independently exercised.

## Follow-up backlog

1. Add fixtures for older RAR variants, split archives, long paths, legacy encodings and very large files.
2. Exercise Windows 11, display scaling and high contrast in a separate interactive test environment.
3. Evaluate encrypted creation, resource quotas and richer metadata preservation before extending editing support.
4. Arrange code signing before public distribution.
