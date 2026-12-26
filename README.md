# FreeRAR 0.3.1

**Independent project.** FreeRAR has no affiliation with RARLAB or win.rar GmbH. WinRAR and RAR are third-party names used to describe compatibility. See the [project notice](NOTICE.md) and [third-party licenses](THIRD-PARTY-NOTICES.txt).

FreeRAR is an MIT-licensed Windows archive manager. The application uses Windows Forms, a Rust worker linked to [bitplane/rars](https://github.com/bitplane/rars/tree/v0.13.6), SharpCompress and SharpZipLib. It runs locally without WinRAR, a browser engine, a system service or a separate 7-Zip installation.

## Download from GitHub

Open [Windows installers](https://github.com/ashajkofci/source/actions/workflows/windows.yml) and select a successful run for a commit you trust. Its artifacts include the setup executable, portable ZIP and SHA256SUMS.txt. Sign in to GitHub to download Actions artifacts. Pushes, pull requests and manual runs use the same build and test script.

## Install on Windows x64

Run **FreeRAR-0.3.1-setup.exe**, choose the installation scope, file types and Explorer options, then click **Install**. The executables are unsigned. Use Windows 10 or 11 x64 with .NET Framework 4.8 or 4.8.1.

- **Just me** is the default. Leave **Install for all users** off to install under `%LOCALAPPDATA%\Programs\FreeRAR` without requesting administrator rights.
- **Install for all users** puts FreeRAR in the 64-bit Program Files folder. Windows requests administrator approval when elevation is required. Declining returns you to setup with your choices intact. The Start menu shortcut, optional desktop shortcut, file handlers and Explorer menu are shared. Changes to shared integration and removal also require administrator rights.

Each account keeps its own preferences, favorites and default apps. The selected language applies to the person running setup. Other accounts start with their Windows language. If both scopes are installed, the personal copy may take precedence for that account. Windows lists the shared copy as **FreeRAR (All users)** for removal.

**Default apps** — Windows controls the final choice for each extension. Setup registers the selected types under Open with. Leave the last box checked to open Default apps and choose FreeRAR. On Windows 10 use the file-type list. On supported Windows 11 builds FreeRAR requests its app-specific settings page. TAR.GZ uses the .gz association. To change your selections later, use **Options → Windows integration**. [Microsoft documents the confirmation screen](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-default-apps-settings).

**Explorer** — Right-click one file or folder and open the FreeRAR submenu. Choose Add to archive, quick RAR, ZIP or 7Z. Archives also offer Open, Extract files, Extract here, Extract to named folder and Test. On Windows 11 look under **Show more options**. The per-user installer also adds the account-specific **Send to → FreeRAR** shortcut when Explorer integration is enabled. In either mode, select multiple items inside FreeRAR and use **Add**. Quick compression chooses a numbered name if the file already exists.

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
- **Test and inspect** — Alt+T verifies data with available checksums. Alt+V previews text or hex without launching a member. F3 finds names and patterns. Ctrl+I prints small text files. Ctrl+P sets a read password for the session.
- **Copy and edit** — Ctrl+C stages files for Explorer. Paste before closing FreeRAR. Ctrl+V adds files. F2 renames. Delete asks for confirmation. Ctrl+F saves a favorite.
- **Protect and repair** — Alt+M changes a RAR or ZIP comment. Alt+P adds a RAR recovery record. Alt+L writes the RAR 5 edit-lock flag on eligible archives. This flag discourages changes and provides no confidentiality. Alt+R can use an existing recovery record or salvage readable entries to a separate ZIP.
- **Tools** — Alt+X produces a self-extracting ZIP for Windows. It asks for a destination, skips existing files and never starts extracted programs. Alt+D requests a Windows AMSI scan of supported entries up to 32 MiB each. Alt+B benchmarks archive creation and verification. Alt+Q converts an archive and Alt+G exports a report.

## Limits

Editing rebuilds archives in temporary storage. It can change comments, timestamps, permissions, dictionary settings and other metadata. Use **File → Save archive copy as** before important edits. A protected RAR is rebuilt with a 3% record unless another positive percentage is selected. Split, encrypted and locked archives are restricted. Start a multipart set from its first file.

Extraction rejects invalid Windows paths, duplicate names and unsupported links. Files are staged individually. Cancelling can leave completed files. There is no total disk quota. Check available space before extracting unfamiliar archives. TAR has no per-file payload checksum. Windows download-zone information follows extracted files on filesystems supporting named streams.

Preferences and favorites are stored in `%LOCALAPPDATA%\FreeRAR`. Uninstall keeps preferences. The session log and passwords stay in memory. The antimalware provider controls its own reporting and sample submission policy.

## Source build and tests

Use Windows x64, the .NET SDK (tested with 9.0.302), .NET Framework 4.8 Developer Pack, Rust stable for x86_64-pc-windows-msvc (tested with 1.101.0), Visual C++ build tools with a Windows SDK and PowerShell 7. NSIS 3.11 builds the installer. Run from the source checkout.

```powershell
.\installer\Get-NSIS.ps1
.\build.ps1
```

The first command downloads a pinned NSIS compiler into the ignored build directory and verifies both package hashes. Skip it if makensis.exe is on PATH or MAKENSIS is set. The build restores locked dependencies, compiles, tests, and writes Windows ZIP and setup EXE files under **artifacts**. Use **-PortableOnly** to skip NSIS. The optional **-Interop** suite uses local 7-Zip, UnRAR and Windows tar as independent test tools. The shipped programs do not require them.

The source includes a [feature comparison](FEATURES.md), project plan and review log under **docs**. FreeRAR's original code and artwork use the [MIT license](LICENSE). See [dependency notices](THIRD-PARTY-NOTICES.txt) for the separately licensed libraries, including Apache-2.0 for rars.
