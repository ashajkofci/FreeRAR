# FreeRAR user guide

[Download FreeRAR and get started](../README.md) · [Supported features and limits](../FEATURES.md)

## Choose a format

| Format | When to use it |
| --- | --- |
| ZIP | Share files with people who use different devices. Password-protected ZIPs use AES-256 and need a compatible app. |
| RAR | Create a RAR 5 archive, split it into parts, or add recovery data. |
| 7Z | Compress files with LZMA2. FreeRAR can open supported password-protected 7Z files. Choose RAR or ZIP to create an archive with a password. |
| TAR | Keep files together without compressing them. |
| TAR.GZ or TGZ | Combine folders and files into a compressed TAR archive. |
| GZ | Compress one file. For a folder, choose TAR.GZ. |

FreeRAR also opens JAR, some ZIPX files, BZIP2, XZ, Lzip, Zstandard, Unix compress, ARJ, ARC, ACE and several compressed TAR variants. Some older formats and compression methods have limited support.

## Open a file

Double-click a file, press **Enter**, or choose **View file** from the right-click menu. FreeRAR displays text and source code in its viewer and browses supported archives. Other files, including photos, PDFs and Office documents, open with the app Windows uses for that file type. FreeRAR asks before opening programs and shortcuts.

Files on disk open in place. When you open a document inside an archive, FreeRAR extracts a temporary copy. Keep the FreeRAR window open while you use it. Use **Save As** in the other app to keep edits in a folder of your choice. The original archive stays unchanged.

## Extract just what you need

Inside an archive, open a folder and click **Extract To** to unpack its contents. To extract only certain files, select them first. On the **Advanced** tab, enter a pattern such as `*.jpg;*.png` under **Include files matching** to extract just those image types.

Under **General**, choose **Ask before overwrite** if you want to decide what happens to each existing file. **Skip existing files** keeps the originals. **Rename automatically** keeps both copies. **Display files in Explorer** opens the destination after extraction.

For more than one archive, select them together in File Explorer. Choose **Extract each archive to separate folder** to keep their contents apart. For a single archive split into parts, select just the first part and leave the others in the same folder.

### Progress and background work

- Choose **Extract To → Advanced → Background extraction** for one job, or **Options → Settings → Background extraction** for future jobs, including drag and drop and right-click commands.
- Hover over the FreeRAR icon near the Windows clock for progress, speed and time remaining. Click it to restore the window. Right-click it to pause, continue or cancel.
- The window returns if FreeRAR needs a password or an overwrite decision. The timer stops while you answer and while the job is paused.
- An **≈** sign means the total is approximate. A moving bar means the size is unknown. Skipped files count toward overall progress without increasing the displayed transfer speed.
- Cancelling leaves completed files in place. Check available disk space before extracting unfamiliar archives. FreeRAR checks each file beside its destination before the final move. Invalid Windows paths, duplicate names and unsupported links can stop extraction.

## Drag and drop

When browsing your computer in FreeRAR, drop an archive onto the file list to open it. Drop ordinary files or folders there to start a new archive. Drop a folder onto the address bar to browse it instead.

When an archive is open, drop files on its file list to add them to the current folder. This also works for another archive. To open that archive instead, drop it on the toolbar or address bar. You can also copy files between two FreeRAR windows. Nested and encrypted archives are read-only.

Drag a selection from an archive to a File Explorer folder to copy it out. Press **Esc** before releasing the mouse to cancel. Once you drop the files, FreeRAR prepares temporary copies. Longer jobs show the same progress window as **Extract To**. Click **Background** to move it to the notification area. Click the FreeRAR icon near the clock to restore it, or right-click to pause, continue or cancel.

The progress bars cover extraction of your selection. If you cancel during this step, FreeRAR discards the temporary copies and the destination stays unchanged. Once the files are ready, Windows handles the final copy and any name conflicts. Temporary copies normally remain available for up to one minute or until you close the source window.

For large files or limited space on your Windows drive, use **Extract To**. It writes directly to the destination drive. If a program does not accept a drag, extract the files to a folder and open them from there.

## Create and edit archives

In FreeRAR's file browser, select the files or folders and click **Add**. Use **Browse…** to choose the output file. The **General** tab lets you choose the format and compression method. FreeRAR normally tests the new archive when it finishes.

- **Passwords.** Choose ZIP or RAR, then enter the same password in both fields on **Advanced**. For RAR files you can also select **Encrypt file names**. Profiles never store passwords.
- **Reuse settings.** On **Profiles**, save compression and backup choices for later. To keep a dated copy, check the options on **Backup**.
- **Split a RAR.** Choose RAR and enter a size in **Split volumes (MiB)** on the **Advanced** tab. Send every part to the recipient.
- **Keep the original.** Before changing an existing archive, choose **File → Save archive copy as…**. Editing rebuilds the archive and may change its comments, timestamps or other details. Some split, encrypted or locked archives cannot be edited directly.
- **Nested archives.** Double-click an archive inside another archive to browse a temporary read-only copy. Save a separate copy before editing.
- **Send by email.** The compression and email commands open a draft in a compatible desktop email app. Add the recipients yourself.

### Check or repair an archive

Click **Test** to check the contents for errors. If a multipart archive is incomplete, get the missing parts before trying a repair. **Tools → Repair archive…** can use recovery data in a RAR or save readable files to a separate ZIP. Repair cannot guarantee recovery. Keep the original until you have checked the recovered files.

## Update FreeRAR

Open **Help → Check for updates…** to check immediately. If a newer version is available, confirm the update. When FreeRAR finds an update during startup, click **Update to … and restart** in the status bar. Close other FreeRAR windows and let any archive operations finish first.

The updater checks the [release signature](SIGNING.md) before installation. It keeps your language, favorites, compression profiles, Explorer commands, shortcuts and file associations. An all-users installation still needs administrator approval. Portable copies update in their current folder without registering with Windows. Keep the folder writable. You may need to reopen the app yourself if you started it as administrator.

Automatic checks are on by default. At startup FreeRAR asks GitHub for the latest stable release and caches the version for 24 hours. It sends the app version as part of the request. It does not send archive names, files or preferences. No installer is downloaded until you choose to update. Turn checks off under **Options → Settings → Check for updates automatically**.

If verification fails, FreeRAR stops before running the installer. Retry later or check the [official release page](https://github.com/ashajkofci/FreeRAR/releases/latest). Versions through 0.3.7 require a manual upgrade to get this feature.

## Windows settings

The installer defaults to your account. Select **Install for all users** to share the program and Explorer commands with everyone on the PC. Windows may request administrator approval. Each person keeps their own settings, language and default apps.

To choose which files open in FreeRAR, go to **Options → Windows integration**. Select the file types you want, enable **Open selected file types with FreeRAR** and click **Save**. TAR.GZ uses the .gz setting. If Windows still uses another app, choose the file type in the list, click **Properties**, then **Change**. Select **FreeRAR**, confirm and click **Refresh**.

### Right-click commands

In File Explorer, right-click an archive and choose **Extract here** to unpack it in the same folder. Choose **Extract to** followed by a folder name to keep the files together. With several archives selected, use **Extract each archive to separate folder** for separate destinations. Selecting ordinary files or folders together with archives shows compression commands.

Hold **Shift** while right-clicking for extra commands to test archives or create ZIP and 7Z files. On Windows 11, look under **Show more options**. If the menu still shows old commands after an update, sign out of Windows and sign back in.

Inside FreeRAR, the right-click menu changes with your selection. For example, select a single file to rename it. Extract a copy first if an archive is read-only.

If you registered the portable app with Windows, clear its integration choices before moving or deleting the folder. Uninstalling an installed copy keeps your settings and favorites. The shared installation is listed as **FreeRAR (All users)**.

## Language

FreeRAR supports English, Arabic, Chinese (Simplified and Traditional), Czech, Dutch, French, German, Hindi, Indonesian, Italian, Japanese, Korean, Polish, Portuguese, Russian, Spanish, Swedish, Thai, Turkish, Ukrainian and Vietnamese. Select **Use Windows language** to return to automatic detection. English is the fallback. Some system dialogs and error messages use their own language.

## Useful shortcuts

| Key | Action |
| --- | --- |
| Ctrl+O | Open an archive |
| Alt+A | Add files |
| Alt+E | Choose where to extract |
| Alt+T | Test an archive for errors |
| Alt+V | View text or code, browse an archive, or open a file in its default Windows app |
| F3 | Find files by name |
| Ctrl+P | Set a password for reading archives during this session |
| Ctrl+C | Copy selected files for pasting into Explorer before closing FreeRAR |
| Alt+R | Try to repair a damaged archive or recover readable entries |
| Alt+Q | Convert an archive to another format |
| Alt+X | Create a self-extracting ZIP for Windows |
| Alt+P | Add a recovery record to a RAR |
| Alt+M | Edit a RAR or ZIP comment |
| Ctrl+F | Save the current location as a favorite |
| Ctrl+S | Open settings |
| F1 | Open help |
