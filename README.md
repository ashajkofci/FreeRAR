# FreeRAR

FreeRAR is a free Windows app for opening, unpacking and creating **RAR, ZIP, 7Z, TAR, TAR.GZ and GZ** files. It’s open source and works offline. You don’t need WinRAR or 7-Zip.

## Download FreeRAR 0.3.10

| Choose a download | What to do next |
| --- | --- |
| **[Windows installer](https://github.com/ashajkofci/FreeRAR/releases/download/v0.3.10/FreeRAR-0.3.10-setup.exe)** (recommended) | Run the installer, choose the file types to open with FreeRAR and click **Install**. Keep **Add to File Explorer** checked for right-click shortcuts. |
| [Portable ZIP](https://github.com/ashajkofci/FreeRAR/releases/download/v0.3.10/FreeRAR-0.3.10-windows.zip) (no installation) | Right-click the ZIP, choose **Extract All**, then run **FreeRAR.exe** from the extracted folder. Keep the files together. |

FreeRAR runs on 64-bit Windows 10 and 11 (x64) with .NET Framework 4.8 or 4.8.1. FreeRAR signs its own programs with a self-signed certificate, so Windows may still show **Unknown publisher**. [Verify your download with GitHub](https://github.com/ashajkofci/FreeRAR/blob/master/docs/SIGNING.md). [Check for a newer release](https://github.com/ashajkofci/FreeRAR/releases/latest).

## Update FreeRAR

Starting with 0.3.8, FreeRAR checks GitHub for updates when you open the app, up to once a day. Click **Update to … and restart** at the bottom of the window. FreeRAR verifies the signed download before installing and keeps your settings, favorites and compression profiles.

If the update link is missing, choose **Help → Check for updates…** to check immediately, even if FreeRAR checked earlier today. Close other FreeRAR windows before you confirm. Turn automatic checks off in **Options → Settings**. Versions through 0.3.7 need a one-time manual upgrade.

## Unpack a RAR or ZIP file

1. In FreeRAR, choose **File → Open archive…** and select your RAR or ZIP.
2. If you want just a few files, select them. To unpack everything, leave the selection empty.
3. Click **Extract To** and choose a folder. Check **Display files in Explorer** if you want that folder to open automatically. Click **OK**.

To open just one document, double-click it inside the archive. FreeRAR shows text and code in its viewer. Photos, PDFs and other documents open in their usual Windows apps. Use **Save As** to keep any edits.

**File Explorer shortcut** — Right-click `Photos.zip` and choose **Extract to “Photos\\”** to put the files in a folder called `Photos`. **Extract here** puts them beside the ZIP.

## Create a ZIP file

1. In File Explorer, select your files or folders, right-click and choose **Add to archive…**. In FreeRAR itself, browse to the files, select them and click **Add**.
2. Choose **ZIP** under **Archive format**. Use **Browse…** to pick a name and location.
3. If you want a password, enter it twice on the **Advanced** tab. Click **OK** to create the ZIP.

## Drag and drop

- **Open an archive** by dropping it on the toolbar or address bar.
- **Add files** by dropping them on the file list of an open, editable archive. FreeRAR asks before saving.
- **Unpack files** by dragging them into a folder in File Explorer. This copies them and keeps the originals in the archive. For large selections, **Extract To** avoids an extra temporary copy.

## Keep working while files unpack

When you use **Extract To** or drag files out of an archive, the top bar tracks the current file and the bottom bar tracks the whole extraction. Click **Background** to hide the window, then click the FreeRAR icon near the Windows clock to bring it back.

![FreeRAR showing progress for the current file and the whole extraction, with speed, elapsed time and time remaining](https://raw.githubusercontent.com/ashajkofci/FreeRAR/master/docs/images/extraction.png)

## Quick fixes

Press **F1** or choose **Help → Help topics** for the offline manual. Press **Ctrl+F** inside help to search it. In the Add and Extract To dialogs, **F1** opens help for the current tab or option.

- **Missing right-click commands?** On Windows 11, try **Show more options**. In FreeRAR, check **Options → Windows integration → Show FreeRAR in the Explorer context menu** and click **Save**.
- **Another app opens your ZIP?** Right-click the ZIP in File Explorer, select **Properties → Change**, choose **FreeRAR** and confirm. Repeat for other file types as needed.
- **Several parts of one RAR?** Put them in the same folder and open the first one, such as `Photos.part01.rar`.
- **Prefer another language?** Choose **Options → Settings → Language**. FreeRAR follows Windows by default.

[User guide](https://github.com/ashajkofci/FreeRAR/blob/master/docs/USER-GUIDE.md) · [Report a problem](https://github.com/ashajkofci/FreeRAR/issues) · [Build and contribute](https://github.com/ashajkofci/FreeRAR/blob/master/CONTRIBUTING.md)

FreeRAR is independent of RARLAB and win.rar GmbH. [MIT license](LICENSE) · [Project notice](NOTICE.md) · [Third-party licenses](THIRD-PARTY-NOTICES.txt)
