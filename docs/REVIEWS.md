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
