# Contributing to FreeRAR

Submit only work you have the right to contribute under the project's [MIT license](LICENSE). For third-party work, identify the source, exact version, license and required notices in the pull request. Preserve the conditions of each upstream license.

Do not submit proprietary RARLAB or WinRAR code, binaries, resources, keys, icons, screenshots or copied manual text. Do not use license-restricted UnRAR source to develop a compatible compressor. Use original artwork, documented formats, authorized test data and appropriately licensed libraries. Describe interoperability accurately and avoid implying endorsement. Review the [project notice](NOTICE.md) before distributing a build.

## Translations

Edit the UTF-8 tab-separated catalogs in `languages`. The first column is the English lookup key. Each other column is a locale. Keep entries on one line, preserve names such as FreeRAR and RARLAB, and keep file extensions, shortcuts and units meaningful. Short labels are particularly useful for buttons and column headers. The installer and standalone extractor embed only the strings they need. The main application embeds all catalogs.

The offline manual embeds [docs/USER-GUIDE.md](docs/USER-GUIDE.md). Use `##` for chapters, `###` for child topics and `####` for section headings. Keep each paragraph or list item on one line. Bold command labels are translated with the same catalogs as the interface. Use inline code for filenames and examples. End each topic with a separate line of Markdown links to other headings. Use simple heading names and update the context help IDs and tests when changing them.

## Verification

Include tests for changed archive behavior and verify that installer changes preserve existing Windows choices. Use generated, non-sensitive archive fixtures. Never attach user files or passwords to public test reports.

### Build and test on Windows

Use Windows x64, the .NET SDK (tested with 9.0.302), .NET Framework 4.8 Developer Pack, Rust stable for x86_64-pc-windows-msvc (tested with 1.101.0), Visual C++ build tools with a Windows SDK and PowerShell 7. NSIS 3.11 builds the installer. Run from the source checkout.

```powershell
.\installer\Get-NSIS.ps1
.\build.ps1
```

The first command downloads a pinned NSIS compiler into the ignored build directory and verifies both package hashes. Skip it if makensis.exe is on PATH or MAKENSIS is set. The build restores locked dependencies, compiles, tests, and writes Windows ZIP and setup EXE files under **artifacts**. Use **-PortableOnly** to skip NSIS. The optional **-Interop** suite uses local 7-Zip, UnRAR and Windows tar as independent test tools. The shipped programs do not require them.

After a build, run `.\tests\bin\Release\net48\FreeRAR.Tests.exe --stress` to exercise 100 paused RAR cancellations and time independent extractions at 1, 2, 4 and 8 workers. Each of three runs per worker count extracts 24 files across six formats and verifies SHA-256 outside the timer. The test uses temporary storage. Files in a single selection still extract in order. Pause takes effect at the next processing checkpoint.

To compare the local Release build with separately installed WinRAR and 7-Zip, use PowerShell 7 and a new scratch directory on a drive with several GiB free. This optional test uses synthetic data and can take a long time.

```powershell
.\tests\Compare.ps1 -WorkDir (Join-Path $env:TEMP ("FreeRAR-perf-" + [guid]::NewGuid())) -Runs 3 -SingleRunAboveSeconds 120
```

The script checks every output filename, size and SHA-256 digest outside the timer. It keeps reference archives and `results.csv` for comparisons. To test another build on the same inputs, reuse the directory with `-OnlyFreeRAR -Label Candidate` and point `-FreeRAR` at that build's FreeRAR.Tests.exe. The optional time threshold skips further repetitions of a case only after a verified run above that duration.

For development builds, sign in to GitHub and download the artifacts of a successful [Windows installers run](https://github.com/ashajkofci/FreeRAR/actions/workflows/windows.yml). The [project plan](docs/PROJECT.md) and [review log](docs/REVIEWS.md) cover the implementation and release checks.

### Archive engines

FreeRAR uses Windows Forms, SharpCompress, SharpZipLib and a Rust helper with [bitplane/rars](https://github.com/bitplane/rars/tree/v0.13.6), [sevenz-rust2](https://docs.rs/sevenz-rust2/0.30.0/) and [flate2](https://docs.rs/flate2/1.1.11/). See the [dependency notices](THIRD-PARTY-NOTICES.txt) for licenses.

FreeRAR automatically uses multiple cores for independent ZIP entries and large unencrypted ZIP members, LZMA2 blocks and RAR compression. Some 7Z archives now group small files into solid blocks of up to 2 MiB. Extracting one member may require decoding the preceding files in its block. For large ZIP members FreeRAR can spool one compressed member beside the destination. It keeps the streaming path for encrypted ZIPs and when local free space is limited.

Extraction can overlap decoding with up to eight writers for new files of 64 KiB or less. Two windows hold up to 32 files each. Existing files, flattened output and recovery operations use the ordered path. The normal post-compression test remains enabled by default.

The Explorer commands `--folder`, `--here`, `--separate` and `--extract` accept `--background` or `-ibck` before the input paths. For example, `FreeRAR.exe --folder --background "C:\Data\example.rar"` starts a background extraction into a named subfolder.

## Publishing a Windows release

Update `Version` in `Directory.Build.props`, the version shown in About and the documentation, including both download links in the README. After the reviewed commit reaches `master`, create and push an annotated tag named `vX.Y.Z` matching the project version. The following PowerShell commands use the version in the current checkout.

```powershell
$version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
git tag -a "v$version" -m "FreeRAR $version" && git push origin "refs/tags/v$version"
```

The [Windows installers workflow](https://github.com/ashajkofci/FreeRAR/actions/workflows/windows.yml) signs and verifies the packages, records [GitHub build attestations](docs/SIGNING.md), then publishes the installer, portable ZIP and SHA-256 checksums. A push to `master` tests the signing path without publishing. Pull requests and other branches only build and test. To test packaging locally, run `.\build.ps1 -Sign` with the Windows SDK installed. This creates a temporary code-signing identity for the build and removes its private key on completion.

To retry a failed release, choose **Run workflow** on `master` and enter an existing tag from version 0.3.8 onward in **release_tag**. Leave it blank for a build only. Published releases are left unchanged. If a draft exists, inspect its assets before publishing or retrying.

The `freerar-releases` GitHub environment limits access to `master` and version tags. Its secret `FREERAR_UPDATE_SIGNING_KEY` contains the Base64-encoded PKCS#8 private key corresponding to `src/UpdateKey.xml`. The signing step verifies its own output against the tagged public key before publication. Do not replace the key independently. Plan a transition signed by the old key before rotating. Losing access to the old key requires a manual installation for existing users.
