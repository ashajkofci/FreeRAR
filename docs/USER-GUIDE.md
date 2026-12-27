# FreeRAR user guide

[Download FreeRAR](../README.md) · [Format support](../FEATURES.md) · [Verify a release](SIGNING.md)

## Quick start

#### Open archive
Use Ctrl+O to open an archive or drag it into the window.
Double-click a folder to open it. Press Backspace to go up.

#### Extract To
Choose Extract To and select a destination folder.
With no selection, all files in the current folder will be extracted.

#### Add
Select files or folders, then choose Add to create an archive.
For encryption, solid archives and split volumes, open the Advanced tab.

#### Settings
To change the language, open Settings in the Options menu.

#### Help topics
Use Ctrl+F to search the manual, F3 for the next result and Esc to clear the search or close help.

[Extract files](#extract-files) · [Create a new archive](#create-a-new-archive) · [Keyboard shortcuts](#keyboard-shortcuts)

### Open archive

**File → Open archive…**   ·   `Ctrl+O`

1. Choose an archive such as `Photos.zip` and click **Open** in the Windows file picker. You can also drop one archive onto the FreeRAR toolbar.
2. Double-click a folder or press **Enter** to go inside. Double-click the `..` row or press **Backspace** to go up. At the top level, going up returns to the folder containing the archive.
3. Click a column heading to sort. Click again to reverse the order. **Size** is the unpacked size. **Packed** is the compressed size when the format supplies it.

#### Change drive
Use **F4** to edit the address. Enter a folder path and press **Enter**. **Ctrl+D** opens the list of drives. Turn on **Options → Folder tree** to navigate with the left pane.

#### Opening nested archive
Double-click an archive inside another archive to browse a temporary, read-only copy. To edit it, choose **File → Save archive copy as…**, close the nested window and open the saved copy.

[View file](#view-file) · [Find files](#find-files)

### View file

**Commands → View file**   ·   `Alt+V`

Select one file. Double-click it, press **Enter** or click **View**. Supported archives open inside FreeRAR. Text and source code open in the built-in viewer, which reads up to 512 KiB.

#### Open a file in another app
Photos, PDFs, videos and other documents open in the app Windows uses for their file type. FreeRAR asks before opening programs and shortcuts. Only open files from a source you trust.

A file on disk opens in place. A file in an archive opens as a temporary copy. Keep FreeRAR open and use **Save As** in the other app to save edits to a permanent folder. To put the edited version back in the archive, add that saved file to the same archive folder.

#### Print file
For a text file up to 512 KiB, choose **Commands → Print file…** or press **Ctrl+I**. Print formatted documents from their usual Windows app.

[Add files to an existing archive](#add-files-to-an-existing-archive) · [Drag and drop](#drag-and-drop)

### Find files

**Tools → Find files…**   ·   `F3`

1. Open the archive or browse to the folder you want to search.
2. Type part of a name, such as `budget`, or a pattern such as `report-??.pdf`.
3. Choose a result and click **Go to**. FreeRAR opens its folder and selects the item.

Inside an archive, Find checks names throughout the archive. When browsing disk folders, it checks the current folder only. It does not search inside documents.

#### Select group
To select several matches in the current list, use **File → Select group…**. Enter `*.jpg` for all JPEGs with that extension. A star matches any number of characters. A question mark matches one. Use **File → Deselect group…** to remove matches.

Hold **Ctrl** while clicking for individual entries, or **Shift** to select a range. **Ctrl+A** selects everything in the current list.

[File filters](#file-filters) · [Keyboard shortcuts](#keyboard-shortcuts)

### Favorites

**Favorites → Add to favorites**   ·   `Ctrl+F`

Open the location you use often, then press **Ctrl+F** in FreeRAR's main window. You can bookmark a disk folder, an archive or a folder within an archive.

Open the **Favorites** menu to return to a saved location. The first ten entries have shortcuts from **Ctrl+1** through **Ctrl+9**, then **Ctrl+0**.

If a location has moved, remove the old entry with **Favorites → Organize favorites…**, then add the new one. Removing a favorite leaves the files in place. Temporary nested archives cannot be bookmarked.

[Import and export](#import-and-export) · [Find files](#find-files)

## Extract files

**Commands → Extract to the specified folder…**   ·   `Alt+E`

Use these steps to unzip a ZIP file or unpack a RAR, 7Z, TAR or GZ archive.

1. Open the archive. Select the files or folders to unpack. To unpack everything in the current folder, clear the selection first.
2. Click **Extract To**. Choose an empty destination with **Browse…**, type a folder name or select a folder in the tree. FreeRAR can create a missing folder.
3. On **General**, check how existing files will be handled. Select **Display files in Explorer** to see the result when extraction finishes.
4. Click **OK**. The archive stays in place.

#### Extract without confirmation
Press **Alt+W** for quick extraction to a folder named after the archive. For example, `Trip.zip` normally extracts into `Trip` beside the archive. This command skips existing files. The Explorer right-click commands can ask you about conflicts.

#### Extract without folder paths
Select this option to put the extracted files directly in the destination. If two folders contain `photo.jpg`, select **Rename automatically** to keep both.

[Overwrite mode](#overwrite-mode) · [File filters](#file-filters) · [Background extraction](#background-extraction)

### Overwrite mode

**Extract To → General**

First choose which files are eligible under **Update mode**. Then decide how to handle name conflicts under **Overwrite mode**.

#### Update mode
- **Extract and replace files** includes missing files and existing names, regardless of date.
- **Extract and update files** adds missing files and updates an existing file only if the archived copy is newer.
- **Freshen existing files only** updates older copies already on disk. It skips names missing from the destination.

#### Overwrite mode
- **Ask before overwrite** lets you decide for each conflict.
- **Overwrite without prompt** replaces eligible files automatically.
- **Skip existing files** keeps the files already on disk.
- **Rename automatically** keeps both copies by giving the incoming file a new name.

If you are unsure which copy to keep, extract to an empty folder and compare the results before replacing anything.

[Extract files](#extract-files) · [Troubleshooting](#troubleshooting)

### File filters

**Extract To → Advanced**

Use * and ? in file names. Separate patterns with a semicolon.

1. To unpack photos, enter `*.jpg;*.png` in **Include files matching**.
2. To omit thumbnails, enter `thumb*` in **Exclude files matching**. Exclusions take priority.
3. Leave **Restore file modification times** checked to retain the dates recorded in the archive.
4. Click **OK**. Filters apply to names within the current folder and selection, including subfolders.

For example, `holiday.jpg` passes both filters. `thumb-small.jpg` is excluded, and `notes.txt` does not match either included extension. Use `*` and leave the exclusion field empty to include all names.

[Find files](#find-files) · [Overwrite mode](#overwrite-mode)

### Background extraction

**Extract To → Advanced → Background extraction**

To start one job in the notification area, check **Background extraction** before pressing **OK**. During a longer extraction, click **Background** to hide the progress window. For future jobs, including drag and drop and right-click commands, enable **Options → Settings → Background extraction**.

#### Restore
Click the FreeRAR icon near the Windows clock to restore the window. Look under the hidden icons if needed. Right-click the icon to **Pause**, **Continue** or **Cancel**. FreeRAR brings a password or overwrite question back to the foreground.

#### Overall progress
The top bar tracks the current file. The bottom bar tracks the whole extraction. The speed shows bytes unpacked per second. Pausing stops the active timer. A moving bar means the size is unknown. The `≈` sign marks an estimate.

Cancelling a normal extraction leaves completed files in place. For a drag, cancelling before the handoff discards the temporary copies and stops the drop.

[Drag and drop](#drag-and-drop) · [Settings](#settings)

### Drag and drop

#### Open archive
Drop a single archive on the toolbar or address bar to open it. Drop a disk folder on the address bar to browse it.

#### Add files
Drop ordinary files or folders on the file list while browsing your computer to start a new archive. When an editable archive is open, dropping files on its list adds them to the current archive folder. Check the destination before clicking **OK**.

#### Extract files
Drag files or folders from inside an archive into a File Explorer folder. Press **Esc** before releasing the mouse to cancel. FreeRAR prepares copies only when you release over a destination that accepts them. The originals stay in the archive.

For longer jobs, click **Background** and use the tray icon to restore, pause or cancel. The progress bars measure extraction to temporary storage. Windows then handles the final copy and any name conflicts.

Use **Extract To** for large selections if the Windows drive has little free space. It avoids the extra temporary copy.

[Background extraction](#background-extraction) · [Copy files to clipboard](#copy-files-to-clipboard)

### Copy files to clipboard

**File → Copy files to clipboard**   ·   `Ctrl+C`

1. Select files in an archive and press **Ctrl+C**. Wait for FreeRAR to prepare the copies.
2. Keep the original FreeRAR window open. In File Explorer, open the destination and press **Ctrl+V**.
3. To add the copies to an archive instead, switch to another FreeRAR window, open the receiving archive and press **Ctrl+V**. Check the file list and confirm.

When the receiving FreeRAR window is browsing a disk folder, pasting creates a new archive in that folder by default. You can change the output path in the Add dialog.

[Drag and drop](#drag-and-drop) · [Add files to an existing archive](#add-files-to-an-existing-archive)

## Create a new archive

**Commands → Add files to archive…**   ·   `Alt+A`

1. Browse to the files on disk. Select the files and folders you want to compress, then click **Add**.
2. On **General**, enter an **Archive name**. Use **Browse…** to choose the output folder. Choose **ZIP** for a file that is easy to share.
3. Check the **Files** tab. Use **Add files…**, **Add folder…** or **Remove** to adjust the list. Removing a source from this list leaves the original on disk.
4. Keep **Test archived files** checked to verify the new archive. Select **Open archive when done** to inspect its contents.
5. Click **OK**. If the destination already exists, read the confirmation carefully.

If an archive is already open, **Add** updates it. Choose **Tools → Wizard… → Create a new archive** to start a separate archive instead.

[Archive format](#archive-format) · [Encryption](#encryption) · [Backup](#backup)

### Archive format

**Add → General → Archive format**

- **ZIP** works well for sharing files and folders across devices. FreeRAR can create encrypted ZIP files. The recipient needs a compatible reader.
- **RAR** creates RAR 5 archives. Choose it for split volumes, encrypted names, solid compression or recovery records.
- **7Z** uses LZMA2 compression. FreeRAR can read supported password-protected 7Z files. Choose ZIP or RAR to set a new password.
- **TAR** bundles files and folders without compression.
- **TAR.GZ** combines a TAR archive with gzip compression. FreeRAR also opens `.tgz`.
- **GZ** compresses one file. Choose TAR.GZ for folders or several files.

#### Compression method
Start with **Normal**. Choose **Fast** to prioritize speed or **Best** to try for a smaller file when available. **Store (no compression)** packages the data as it is. Available methods depend on the format.

FreeRAR also reads JAR, some ZIPX files, BZIP2, XZ, Lzip, Zstandard, Unix compress, ARJ, ARC and ACE. Some older compression methods have limited support.

[Create a new archive](#create-a-new-archive) · [RAR 5 options](#rar-5-options)

### Encryption

**Add → Advanced → Encryption**

1. Choose **RAR** or **ZIP** on **General**.
2. On **Advanced**, enter your password in **Password** and **Confirm password**. Use **Show password** to check for typing mistakes.
3. For RAR, select **Encrypt file names** if the names should also require a password. ZIP names remain visible.
4. Create the archive. Reopen it and test that you can read a file before removing any originals.

#### Set default password
Press **Ctrl+P** to set a password for reading archives in this window. Submit a blank value to clear it. To supply a password for one extraction, use **Extract To → Advanced**.

Passwords are kept in memory until you close the application.
FreeRAR cannot recover a forgotten password. Keep a separate copy in a safe place.

[RAR 5 options](#rar-5-options) · [Profiles](#profiles) · [Troubleshooting](#troubleshooting)

### RAR 5 options

**Add → Advanced → RAR 5 options**

- **Create solid archive** compresses files together. It can help with similar documents. Extracting one file may require reading earlier files first.
- **Quick open record** saves additional information to speed up opening the file list.
- **BLAKE2sp checksums** stores an additional content checksum.
- **Dictionary** controls the compression history size. Use **Automatic** unless you have a specific memory or compatibility requirement.
- **Recovery (%)** adds data for repairing damage. Enter `3` for a three-percent recovery setting, or `0` to turn it off.
- **Split volumes (MiB)** limits the size of each part when creating a new RAR. Leave it at `0` to make one file.

[Split volumes](#split-volumes) · [Protect archive](#protect-archive)

### Split volumes

**Add → Advanced → Split volumes (MiB)**

1. Create a new archive and select **RAR**.
2. Enter the desired part size in MiB. For example, enter `100` for parts of about 100 MiB each.
3. Click **OK** and keep all of the resulting parts together. Send every part to the recipient.

#### Unpack an archive
Put all parts in the same folder. Open the first part, such as `Photos.part01.rar`, and choose **Extract To**. FreeRAR reads the following parts as needed.

Select only the first part of a set. The command **Extract each archive to separate folder** is intended for independent archives. If a part is missing, get it before attempting to repair the archive.

[Extract files](#extract-files) · [Repair archive](#repair-archive)

### Profiles

**Add → Profiles**

Profiles save compression, verification and backup options. Passwords, comments and source paths are excluded.

1. Choose your preferred format and compression options.
2. Open **Profiles**, click **Save as…** and enter a name such as `Weekly backup`.
3. On a later job, select the profile and click **Apply**. Review the resulting settings, enter any required password and confirm the destination.

A profile may be unavailable if its format does not fit the current selection. For example, GZ takes only one file. Use **Remove** to delete an unwanted profile.

[Backup](#backup) · [Import and export](#import-and-export)

### Backup

**Add → Backup**

- **Append the date and time to the archive name** creates a dated name for a new archive. This is useful when you want separate snapshots.
- **Keep a dated copy before updating an existing archive** preserves the previous version before replacing it.

Backup copies are stored alongside the original. FreeRAR leaves all source files in place.

Before editing an important archive, save a separate copy.
Open the archive and choose **File → Save archive copy as…**. Store an independent backup on another drive if you need protection against disk failure.

[Add files to an existing archive](#add-files-to-an-existing-archive) · [Profiles](#profiles)

### Add files to an existing archive

**Commands → Add files to archive…**   ·   `Alt+A`

1. Open an editable archive and browse to the folder that should receive the files.
2. Click **Add** and select the files, or drop them onto the file list. Check the **Files** tab before clicking **OK**.
3. Confirm the update. A file with the same name in the destination folder can be replaced.

#### If archive exists
When creating an archive using an existing name, **Add and replace files** keeps unrelated entries. **Replace entire archive** creates a new archive from the chosen sources and discards the old contents.

#### Rename file
Select one entry and press **F2**. To remove entries, select them and press **Delete**. FreeRAR cannot rebuild an empty archive. When you are browsing a disk folder, Delete sends the selected disk items to the Recycle Bin.

Editing rebuilds the archive in temporary storage and can change metadata. For a locked, encrypted, split or read-only archive, extract the files and create a new archive with the settings you need.

[Backup](#backup) · [Copy files to clipboard](#copy-files-to-clipboard)

### Archive comment

**Commands → Add archive comment…**   ·   `Alt+M`

Open an editable RAR or ZIP, choose the command and enter your note. Review the proposed change before confirming it. For a new archive, use the **Comment** tab in the Add dialog.

A useful comment might identify the project, the date or the part to open first. Avoid storing passwords in a comment. Profiles leave comments out.

[Add files to an existing archive](#add-files-to-an-existing-archive) · [Profiles](#profiles)

## Tools

#### Wizard
Choose **Tools → Wizard…** to unpack, create, update or test an archive. Select an action and click **Next >**. FreeRAR opens the appropriate dialog.

#### Show information
Press **Alt+I** to see counts and sizes. For RAR files, check the number of volumes, solid compression, recovery and lock information. These details can help explain why an archive will not accept changes.

#### Generate report
Choose **Tools → Generate report…** to save the current listing as a tab-separated text file. Inside an archive, the report covers the archive entries. In a disk folder, it covers the current list.

#### Benchmark
Choose **Tools → Benchmark** to compare packing and testing speeds with a small mixed sample. Results include engine startup and file access. A large video or a folder of documents can give very different speeds.

[Test archive](#test-archive) · [Repair archive](#repair-archive) · [Convert archives](#convert-archives)

### Test archive

**Commands → Test archived files**   ·   `Alt+T`

Use Test to verify an archive and View to preview a file.

1. Select an archive on disk, or open it and select the entries you want to check. Clear the selection inside an archive to test the whole archive.
2. Click **Test**. Supply a password if asked.
3. Wait for **No errors found** or an error message. FreeRAR reads the data and checks available sizes and checksums without unpacking a permanent copy.

A successful test checks readability and integrity. Use **Scan archive for viruses…** separately if you want Windows to check the contents for threats.

[Repair archive](#repair-archive) · [Scan archive for viruses](#scan-archive-for-viruses)

### Protect archive

**Commands → Protect archive from damage…**   ·   `Alt+P`

To add recovery data to a supported RAR, save a separate copy first. Choose the command, enter a percentage from 1 to 100 and confirm the change. Higher settings add more recovery data and increase the archive size. Recovery has limits, so keep an independent backup.

For a new RAR, set **Recovery (%)** on the **Advanced** tab when creating it.

#### Lock archive
**Commands → Lock archive…** applies a permanent edit lock to an eligible RAR 5 archive. Check the contents first. A lock discourages changes but anyone who could read the files can still read them. Choose **Encryption** when creating an archive to require a password.

[Repair archive](#repair-archive) · [Encryption](#encryption)

### Repair archive

**Tools → Repair archive…**   ·   `Alt+R`

1. Keep the original archive. If you downloaded it, try getting a fresh copy first. For a split archive, check that every part is present.
2. Select the archive and choose **Repair**. If a RAR has recovery data, choose the recovery record option and save to a new RAR file.
3. If recovery data is unavailable, try saving readable entries to a new ZIP. This requires a readable file list. Review the recovery report for skipped entries.
4. Open the recovered file and run **Test**. Check that the items you need are present and open correctly.

A repair can be incomplete. Keep the original until you are satisfied with the result. FreeRAR cannot reconstruct a missing password.

[Test archive](#test-archive) · [Split volumes](#split-volumes)

### Convert archives

**Tools → Convert archives…**   ·   `Alt+Q`

Use conversion to make a separate archive in another format. For example, convert a 7Z archive to ZIP for someone whose software reads ZIP files.

1. Open or select the source archive.
2. Choose **Convert archives…** and select ZIP, 7Z, TAR, TAR.GZ or RAR in the save dialog.
3. Enter an unused filename. Keep enough disk space for the unpacked contents and the new archive.
4. Open and test the new file before sharing it.

Conversion rebuilds the contents. Compression settings, comments and other metadata may change. If the source cannot be converted directly, extract its files and use **Add** to choose the new format and protection.

[Archive format](#archive-format) · [Test archive](#test-archive)

### Self-extracting archive

**Tools → Convert archive to SFX…**   ·   `Alt+X`

A self-extracting archive is a Windows program that lets the recipient choose where to unpack the files.

1. Select a readable, unencrypted archive.
2. Choose **Convert archive to SFX…** and save under a new `.exe` name.
3. Open the result yourself and check the extracted files before sending it.

The payload is a ZIP. The program you create does not carry FreeRAR's release signature. If a mail service blocks executable attachments, share a regular ZIP instead.

[Create a new archive](#create-a-new-archive) · [Right-click commands](#right-click-commands)

### Scan archive for viruses

**Tools → Scan archive for viruses…**   ·   `Alt+D`

Select an archive and read the confirmation before starting. FreeRAR submits unpacked file contents to the Windows antimalware provider through AMSI. Your provider's own sample submission settings apply.

Read the report for detected threats and skipped files. The scan covers nonempty files up to 32 MiB each. Larger entries are skipped. Results depend on the provider available on the computer.

If the provider is unavailable or the report shows skipped entries, those files have not been cleared by this scan. Only open programs and shortcuts from sources you trust.

[Test archive](#test-archive) · [Troubleshooting](#troubleshooting)

## Settings

**Options → Settings…**   ·   `Ctrl+S`

- **Default archive format** sets the initial choice for a new archive.
- **Language** changes the interface. Choose **Use Windows language** to follow the system language automatically. English is the fallback.
- **Show toolbar** restores the large action buttons.
- **Show hidden files** includes hidden and system items in disk folders.
- **Use compact list view** switches from detailed columns to a list of names.
- **Background extraction** starts extraction jobs in the notification area.
- **Check for updates automatically** controls the daily update check.

Click **OK** to apply changes. The **Options** menu also lets you show the folder tree and switch the file list between dark and light backgrounds.

[Import and export](#import-and-export) · [Windows integration](#windows-integration) · [Check for updates](#check-for-updates)

### Import and export

**Options → Import and export**

1. Choose **Export settings…** and save the XML file somewhere you can find it again.
2. On the receiving computer, export its current settings as a backup.
3. Choose **Import settings…**, select your file and read the confirmation. Import replaces saved preferences, favorites and compression profiles.

Check that your favorite paths still exist. File associations and Explorer commands are managed separately. Passwords are not stored in profiles.

[Settings](#settings) · [Favorites](#favorites)

### Windows integration

**Options → Windows integration…**

Use Windows integration to manage file types and Explorer commands.

1. Check the file types you want to open with FreeRAR. TAR.GZ uses the `.gz` setting.
2. Enable **Open selected file types with FreeRAR** to request those defaults. Enable **Show FreeRAR in the Explorer context menu** to add right-click commands.
3. Click **Save**. If Windows still opens another app, select the affected type in the confirmation window. Choose **Properties**, then **Change**, select FreeRAR and click **Refresh**.

#### Install for all users
The installer normally installs for your account. An all-users installation can request administrator approval. Each person has separate preferences and Windows defaults.

A portable copy can run from an extracted folder. If you register it, clear its integration choices before moving or deleting that folder. Uninstalling an installed copy keeps your preferences and favorites.

[Right-click commands](#right-click-commands) · [Settings](#settings)

### Right-click commands

In File Explorer, right-click a file or folder. On Windows 11, look under **Show more options**. Hold **Shift** while right-clicking for additional commands.

- **Extract files…** opens the extraction options.
- **Extract here** puts files beside the archive.
- **Extract to** followed by a folder name creates or uses that folder.
- **Extract each archive to separate folder** gives each selected archive its own destination.
- **Add to archive…** opens the compression options. The named RAR command creates an archive directly or asks before updating an existing one.

Select only archives to see extraction commands. A mixture of archives and ordinary files offers compression. Extra commands include **Test archive**, **Compress to ZIP** and **Compress to 7Z** where available.

#### Compress and email
This opens a draft using a compatible desktop mail app. Review the attachment and add the recipients yourself. If no draft opens, create a ZIP and attach it in your usual mail app.

[Windows integration](#windows-integration) · [Split volumes](#split-volumes)

### Check for updates

**Help → Check for updates…**

Close other FreeRAR windows and let active jobs finish. Choose **Check for updates…** and confirm, or click the update link at the bottom of the main window. A manual check works even if FreeRAR checked earlier today.

FreeRAR verifies the signed checksums and installer before installing. Preferences, profiles, favorites and integration settings stay in place. Portable copies update in their current folder. All-users installations can request administrator approval. If you ran FreeRAR as administrator, you may have to reopen it yourself.

#### Automatic checks
At startup FreeRAR checks GitHub for the latest stable release up to once a day. It sends the app version with the request. It does not send archive names, files or preferences. The installer downloads only when you choose to update.

Turn automatic checks off under **Options → Settings → Check for updates automatically**. Versions through 0.3.7 need a one-time manual upgrade.

[Settings](#settings) · [Troubleshooting](#troubleshooting)

## Troubleshooting

#### An archive will not open
An incomplete download can look like a corrupt archive. Check that the download finished. If the name contains `.part01.rar`, put every part in the same folder and open the first one. If the file opens but reports a CRC or length error, run **Test**. Check the password on encrypted files before trying **Repair**.

#### A file is missing after extraction
Check your selection, the current folder and both filter fields. **Freshen existing files only** skips new files. **Skip existing files** leaves old copies in place. Try an empty destination with the default update mode.

#### Extraction stops
Check free space on the destination drive and, for drag and drop, the Windows drive. Try a short, writable path. FreeRAR rejects unsafe paths, duplicate Windows names and unsupported links. Ask for an archive with ordinary files and distinct names if these errors persist.

#### An action is unavailable
Select a single file before using View or Rename. For a nested archive, save a separate copy first. If editing is still unavailable, unpack the files and create a new archive.

#### An update fails
Close extra FreeRAR windows and try again. Check that a portable folder is writable. If signature verification fails, stop and retry the official release later.

#### View log
Press **Ctrl+L** to view the session log. Note the exact error and the action that triggered it. Remove private paths before sharing a report.

[Repair archive](#repair-archive) · [Windows integration](#windows-integration) · [Check for updates](#check-for-updates)

## Keyboard shortcuts

#### Open archive
- `Ctrl+O`   **Open archive…**
- `Ctrl+D`   **Change drive…**
- `F4`   **Address**
- `Backspace` or `Ctrl+Page Up`   **Up one level**
- `F3`   **Find files…**
- `F5`   **Refresh**
- `Ctrl+F`   **Add to favorites**
- `Ctrl+1` to `Ctrl+9`, then `Ctrl+0`   **Favorites**

#### Select files
- `Ctrl+A`   **Select all**
- `Num +`   **Select group…**
- `Num -`   **Deselect group…**
- `Num *`   **Invert selection**
- `Ctrl+C`   **Copy files to clipboard**
- `Ctrl+V`   **Paste files from clipboard**
- `F2`   **Rename file…**
- `Delete`   **Delete files…**

#### Commands
- `Alt+A`   **Add files to archive…**
- `Alt+E`   **Extract to the specified folder…**
- `Alt+W`   **Extract without confirmation**
- `Alt+T`   **Test archived files**
- `Alt+V`   **View file**
- `Ctrl+I`   **Print file…**
- `Ctrl+P`   **Set default password…**
- `Alt+M`   **Add archive comment…**
- `Alt+P`   **Protect archive from damage…**
- `Alt+L`   **Lock archive…**

#### Tools
- `Alt+I`   **Show information**
- `Alt+R`   **Repair archive…**
- `Alt+Q`   **Convert archives…**
- `Alt+X`   **Convert archive to SFX…**
- `Alt+D`   **Scan archive for viruses…**
- `Alt+G`   **Generate report…**
- `Ctrl+S`   **Settings…**
- `Ctrl+L`   **View log…**
- `Ctrl+W`   **Exit**

#### Help topics
- `F1`   **Help topics**
- `Ctrl+F`   **Search help**
- `F3` or `Shift+F3`   Next or previous matching topic
- `Alt+Left` or `Alt+Right`   **Back** or **Forward**
- `Esc`   Clear search or close help

[Quick start](#quick-start) · [Find files](#find-files)
