# FreeRAR 0.3.6

**Independent project.** FreeRAR has no affiliation with RARLAB or win.rar GmbH. WinRAR and RAR are third-party names used to describe compatibility. See the [project notice](NOTICE.md) and [third-party licenses](THIRD-PARTY-NOTICES.txt).

FreeRAR is an MIT-licensed Windows archive manager. The application uses Windows Forms, SharpCompress, SharpZipLib and a Rust helper with [bitplane/rars](https://github.com/bitplane/rars/tree/v0.13.6), [sevenz-rust2](https://docs.rs/sevenz-rust2/0.30.0/) and [flate2](https://docs.rs/flate2/1.1.11/). It runs locally without WinRAR, a browser engine, a system service or a separate 7-Zip installation.

## Download from GitHub

Open [Windows installers](https://github.com/ashajkofci/FreeRAR/actions/workflows/windows.yml) and select a successful run for a commit you trust. Its artifacts include the setup executable, portable ZIP and SHA256SUMS.txt. Sign in to GitHub to download Actions artifacts. Pushes, pull requests and manual runs use the same build and test script.

## Install on Windows x64

Run **FreeRAR-0.3.6-setup.exe**, choose the installation scope, file types and Explorer options, then click **Install**. The executables are unsigned. Use Windows 10 or 11 x64 with .NET Framework 4.8 or 4.8.1.

- **Just me** is the default. Leave **Install for all users** off to install under `%LOCALAPPDATA%\Programs\FreeRAR` without requesting administrator rights.
- **Install for all users** puts FreeRAR in the 64-bit Program Files folder. Windows requests administrator approval when elevation is required. Declining returns you to setup with your choices intact. The Start menu shortcut, optional desktop shortcut, file handlers and Explorer menu are shared. Changes to shared integration and removal also require administrator rights.

Each account keeps its own preferences, favorites and default apps. The selected language applies to the person running setup. Other accounts start with their Windows language. If both scopes are installed, the personal copy may take precedence for that account. Windows lists the shared copy as **FreeRAR (All users)** for removal.

**File types** — Leave **Open selected file types with FreeRAR** enabled to associate the checked extensions with FreeRAR. Disable it for Open with registration only. TAR.GZ uses .gz. The installer checks the effective handler for each type. If Windows still has another choice, FreeRAR lists the unresolved types and their current apps. Select a row and choose **Properties → Change → FreeRAR**, then **Refresh**. This uses an empty temporary file of that type and never opens one of your archives. Revisit the list under **Options → Windows integration**.

Windows has the final say over a [protected default app](https://learn.microsoft.com/en-us/windows/apps/develop/windows-integration/default-apps-platform). FreeRAR leaves Windows UserChoice data untouched. Deselecting a type or uninstalling restores the previous class mapping only where FreeRAR still owns it. A later change by another program is preserved.

**Explorer** — Right-click files, folders or archives to see the commands directly. On Windows 11 choose **Show more options**. The native x64 extension uses the current selection to name the output and groups multiple inputs in one operation.

- Files and folders offer **Add to archive…**, **Add to “name.rar”** and two compression-and-email actions. Email opens an interactive draft in a compatible desktop MAPI client. FreeRAR supplies no recipients.
- A single archive offers **Open with FreeRAR**, **Extract files…**, **Extract here** and **Extract to “name\\”**.
- Select multiple archives to combine them, extract them together or give each one a separate output folder. Hold Shift for additional test, ZIP and 7Z actions in the classic menu.
- Updating from older versions removes the static submenu. If Explorer has retained an older extension, sign out and back in. The per-user installer also offers **Send to → FreeRAR**.

**Portable** — Extract all files from the Windows ZIP into the same folder and run **FreeRAR.exe**. Keep the helpers beside it. The portable build only registers file types if you ask it to in Options. Clear the integration choices before moving or deleting a registered portable installation.

## Language

The installer and app initially follow the Windows display language. Change it in setup or use **Options → Settings → Language** (Ctrl+S) at any time. Choose the first entry to resume automatic detection. FreeRAR stores your choice in your Windows account and uses English when it cannot match the system language.

English plus Arabic, Chinese (Simplified and Traditional), Czech, Dutch, French, German, Hindi, Indonesian, Italian, Japanese, Korean, Polish, Portuguese, Russian, Spanish, Swedish, Thai, Turkish, Ukrainian and Vietnamese are included offline. Translations are machine-assisted and welcome native-speaker corrections. Windows file pickers, system prompts, and some diagnostic messages use the language of Windows or their originating library.

## Archive support

| Type | Read and extract | Create |
| --- | --- | --- |
| RAR | Single archives and supported multipart sets, including encrypted and solid data | RAR 5 Store, Fast, Normal or Best. Normal is the new-install default. |
| ZIP | ZIP and compatible variants | Deflate with optional AES-256 |
| 7Z | Includes solid and password-protected data supported by SharpCompress | LZMA2 |
| TAR | Standard file and folder entries | Uncompressed |
| TAR.GZ / TGZ | Streamed with gzip length and checksum checks | Compressed TAR |
| GZ | Single gzip member | Single file |

Additional readers cover JAR, supported ZIPX methods, BZIP2, XZ, Lzip, Zstandard, Unix compress, common wrapped TAR extensions, ARJ, ARC and ACE. Codec and legacy-format variations may be unsupported. Plain compressed streams can require a full read to determine their size.

## Everyday commands

- **Open** — Ctrl+O, drag an archive onto the window or double-click it. Enter goes in, Backspace goes up, F4 edits the address. Double-click a nested archive to browse a temporary read-only copy. Save a copy to edit it.
- **Add** — Alt+A uses selected files and folders. General chooses format, method and update behavior. Advanced sets the password, solid compression, dictionary, name encryption, recovery percentage and split size. RAR-specific controls are disabled for other formats. Use Files to change inputs, Backup for dated names or copies, and Profiles to reuse settings without saving passwords.
- **Extract** — Alt+E chooses the destination, update and conflict behavior. Advanced filters names with masks such as `*.txt;*.md`. With no selection inside an archive, extraction covers the current folder. Multiple archives selected on disk use distinct subfolders. Alt+W skips conflicts.
- **Extraction progress** — The upper bar tracks the current file. The lower bar covers the entire selection, including all archives in a batch. Skipped files advance overall progress without contributing to transfer speed. The speed display follows recent activity. Time left is estimated from the average active rate. Pauses and time spent answering questions do not count toward elapsed time. An ≈ sign marks estimates for streams without an exact total. A moving bar means the size is unknown.
- **Background extraction** — Click **Background** in the progress window to move the operation to the Windows notification area. Hover over the icon for overall progress, speed and time remaining. Click to restore the window or right-click to pause, continue or cancel. Overwrite and password questions bring the window back. The file manager returns when the batch ends. Quick actions started in Explorer exit on completion.
- Choose **Extract To → Advanced → Background extraction** for one job or **Options → Settings → Background extraction** to start future jobs there, including Explorer commands. From a console use `FreeRAR.exe --folder --background "C:\Data\example.rar"`. The switch also works after `--here`, `--separate` and `--extract`. The alias `-ibck` is accepted in the same position.
- **Test and inspect** — Alt+T verifies data with available checksums. Alt+V previews text or hex without launching a member. F3 finds names and patterns. Ctrl+I prints small text files. Ctrl+P sets a read password for the session.
- **Copy and edit** — Ctrl+C stages files for Explorer. Paste before closing FreeRAR. Ctrl+V adds files. F2 renames. Delete asks for confirmation. Ctrl+F saves a favorite.
- **Protect and repair** — Alt+M changes a RAR or ZIP comment. Alt+P adds a RAR recovery record. Alt+L writes the RAR 5 edit-lock flag on eligible archives. This flag discourages changes and provides no confidentiality. Alt+R can use an existing recovery record or salvage readable entries to a separate ZIP.
- **Tools** — Alt+X produces a self-extracting ZIP for Windows. It asks for a destination, skips existing files and never starts extracted programs. Alt+D requests a Windows AMSI scan of supported entries up to 32 MiB each. Alt+B benchmarks archive creation and verification. Alt+Q converts an archive and Alt+G exports a report.

## Parallel processing

FreeRAR automatically uses multiple cores for independent ZIP entries and large unencrypted ZIP members, LZMA2 blocks and RAR compression. Some 7Z archives now group small files into solid blocks of up to 2 MiB. Extracting one member may require decoding the preceding files in its block. For large ZIP members FreeRAR can spool one compressed member beside the destination. It keeps the streaming path for encrypted ZIPs and when local free space is limited.

Extraction can overlap decoding with up to eight writers for new files of 64 KiB or less. Two windows hold up to 32 files each. Existing files, flattened output and recovery operations use the ordered path. The normal post-compression test remains enabled by default.

## Limits

Editing rebuilds archives in temporary storage. It can change comments, timestamps, permissions, dictionary settings and other metadata. Use **File → Save archive copy as** before important edits. A protected RAR is rebuilt with a 3% record unless another positive percentage is selected. Split, encrypted and locked archives are restricted. Start a multipart set from its first file.

Extraction rejects invalid Windows paths, duplicate names and unsupported links. Each file is staged beside its destination and verified before the final move. Normal extraction does not require a second copy of the archive contents in the Windows temporary folder. Before replacing a file, FreeRAR checks the size, modification time and Windows change time where available. This can detect competing writes but does not lock the destination. Cancelling can leave completed files. There is no total disk quota. Check available space before extracting unfamiliar archives. TAR has no per-file payload checksum. Windows download-zone information follows extracted files on filesystems supporting named streams.

Preferences and favorites are stored in `%LOCALAPPDATA%\FreeRAR`. Uninstall keeps preferences. The session log and passwords stay in memory. The antimalware provider controls its own reporting and sample submission policy.

## Source build and tests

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

The script checks every output filename, size and SHA-256 digest outside the timer. It keeps reference archives and results.csv for comparisons. To test another build on the same inputs, reuse the directory with `-OnlyFreeRAR -Label Candidate` and point `-FreeRAR` at that build's FreeRAR.Tests.exe. The optional time threshold skips further repetitions of a case only after a verified run above that duration.

The source includes a [feature comparison](FEATURES.md), project plan and review log under **docs**. FreeRAR's original code and artwork use the [MIT license](LICENSE). See [dependency notices](THIRD-PARTY-NOTICES.txt) for the separately licensed libraries, including Apache-2.0 for rars.
