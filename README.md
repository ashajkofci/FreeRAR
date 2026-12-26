# FreeRAR

FreeRAR is an MIT-licensed Windows archive manager. It uses Windows Forms and local libraries. There is no installer, browser runtime, file association change, background service or requirement to install WinRAR.

## Run

Extract **all** files from the portable ZIP into one folder, then open **FreeRAR.exe**. Requires Windows with .NET Framework 4.8 or 4.8.1. The build is unsigned. Open a folder or archive directly by passing its path to FreeRAR.exe.

| Format | Open, test, extract | Create |
| --- | --- | --- |
| RAR | Yes, including compressed archives supported by SharpCompress | RAR 5 Store built in. Optional compression through a separately installed Rar.exe |
| 7Z | Yes, including solid archives | LZMA2, the default format |
| TAR | Yes | Uncompressed |
| GZ | Yes | One file |
| TAR.GZ / TGZ | Yes | Choose TAR.GZ for multiple files and folders |
| ZIP | Yes | Deflate |

RAR Store preserves the data at its original size. If WinRAR is installed in Program Files, the RAR compression menu also offers Fast, Normal and Best via Rar.exe. These choices run the separate program under its own license. No WinRAR or 7-Zip binary is included.

## Use

- **Open** with Ctrl+O or drop an archive on the file browser. Enter opens a folder. Backspace goes up and returns from archive view. F4 edits the path. Ctrl+F bookmarks it.
- **Add** with Alt+A after selecting files or folders. Set the name, format and method. An existing destination defaults to adding and replacing matching files. Choose the whole-archive replacement option only if you intend to discard the previous contents.
- **Extract To** with Alt+E. Inside an archive, no selection means everything under the current folder. Multiple selected archives on disk extract to subfolders named after the archives. Alt+W skips existing files without prompting.
- **Test** with Alt+T. **View** with Alt+V previews text or hex without launching an archived program. **Find** with F3 searches file names. Use Ctrl+P to set or clear a read password in memory.
- **Copy** with Ctrl+C, then paste in Explorer before closing FreeRAR. Paste files with Ctrl+V to add them. F2 renames. Delete asks first. F1 opens help.
- **Tools** includes a wizard, format conversion, reports and Repair. Repair salvages readable entries to a separate ZIP and lists skipped entries. It needs a readable index and cannot reconstruct missing data.

## Limits and file handling

Editing rebuilds an archive in temporary storage. Allow disk space for the expanded files and new archive. Use **File → Save archive copy as** before editing important archives. Rebuilding can change compression, comments, permissions and other metadata. RAR edits use Store unless you select a separate compressor when adding files. GZ is single-file. Writing encrypted archives, split-volume sets, self-extracting executables and recovery records is outside this release.

Windows device names, unsafe paths, duplicate names and links may cause an archive to be rejected. Extraction stages each file before replacement. Cancellation can leave already completed files. Windows download-zone metadata is copied on filesystems supporting named streams. There is no global decompressed-size quota. Inspect the reported sizes and available disk space before extracting untrusted archives. TAR alone has no per-file data checksum.

Favorites and display settings are stored under `%LOCALAPPDATA%\FreeRAR`. Temporary clipboard copies are removed on normal exit when unlocked. Passwords are never saved to settings.

## Build and verify

Use a Windows machine with the .NET SDK (tested with 9.0.302) and .NET Framework 4.8 Developer Pack. Open `FreeRAR.sln` in Visual Studio or run these commands in PowerShell from the repository checkout.

```powershell
.\build.ps1
.\build.ps1 -Interop
```

The first command restores locked packages, builds with warnings as errors, runs the regression suite and writes the portable ZIP to `artifacts`. The optional second command also uses an installed 7-Zip, Windows tar, and RAR/UnRAR under Program Files. It checks independent readers, compressed RAR, TAR.GZ and solid encrypted 7Z. No tests modify file associations.

See [the project plan](docs/PROJECT.md) and [review log](docs/REVIEWS.md) in the source repository. FreeRAR is an independent project. See [LICENSE](LICENSE) and [third-party notices](THIRD-PARTY-NOTICES.txt).
