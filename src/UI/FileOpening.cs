using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace FreeRAR;

internal sealed partial class MainForm
{
    static readonly HashSet<string> TextExtensions = new((
        ".txt .text .log .md .markdown .rst .nfo .csv .tsv .ini .cfg .conf .config .properties .env .toml .yaml .yml " +
        ".json .jsonc .jsonl .xml .xaml .xsl .xslt .html .htm .css .scss .less .sql .diff .patch .tex .srt .vtt " +
        ".c .h .cc .cpp .cxx .hpp .hxx .cs .fs .vb .java .kt .scala .go .rs .swift .m .mm .asm .py .pyw .rb .pl " +
        ".php .lua .r .dart .js .mjs .cjs .jsx .ts .tsx .vue .svelte .sh .bash .zsh .bat .cmd .ps1 .psm1 .psd1 " +
        ".vbs .vbe .wsf .hta .reg .inf .sln .csproj .vcxproj .props .targets .cmake .gradle .gitignore .gitattributes " +
        ".editorconfig .dockerignore").Split(' '), StringComparer.OrdinalIgnoreCase);

    internal static bool OpenAsText(string name)
    {
        string ext = Path.GetExtension(name);
        if (ext.Length == 0)
            return name.ToLowerInvariant() is "readme" or "license" or "copying" or "changelog" or "authors"
                or "makefile" or "dockerfile" or "gemfile" or "rakefile" or "procfile";
        if (TextExtensions.Contains(ext)) return true;
        using var key = Registry.ClassesRoot.OpenSubKey(ext);
        return string.Equals(key?.GetValue("PerceivedType") as string, "text", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool CanLaunchProgram(string name) => Path.GetExtension(name).ToLowerInvariant() is
        ".exe" or ".com" or ".scr" or ".msi" or ".msp" or ".msix" or ".msixbundle" or ".appx" or ".appxbundle"
        or ".appinstaller" or ".application" or ".appref-ms" or ".lnk" or ".url" or ".pif" or ".cpl" or ".msc"
        or ".chm" or ".scf" or ".gadget" or ".diagcab" or ".settingcontent-ms";

    void Preview(Member m)
    {
        if (m.Folder) throw new IOException(L.T("Select a file to view."));
        if (Formats.Supported(m.Key))
        {
            if (Inside) OpenNested(m);
            else OpenArchive(m.Key);
            return;
        }
        if (OpenAsText(m.Name))
        {
            Dialog.ViewText(this, m.Name + "  –  " + L.T("FreeRAR Viewer"), PreviewText(m));
            return;
        }
        if (CanLaunchProgram(m.Name) && !Confirm(L.T("This file can run a program. Open it?") + "\r\n" + m.Name)) return;
        OpenAssociated(m, start => Process.Start(start)?.Dispose());
    }

    internal void OpenAssociated(Member item, Action<ProcessStartInfo> launch)
    {
        var stage = Inside ? new ArchiveDrag(archive, prefix, new[] { item.Key }) : null;
        try
        {
            if (stage != null && (PrepareSelection(stage, L.T("Opening viewer")) != 1 || !File.Exists(stage.Files[0])))
                throw new FileNotFoundException(item.Name);
            launch(new ProcessStartInfo(stage?.Files[0] ?? item.Key) {
                UseShellExecute = true, ErrorDialog = true, ErrorDialogParentHandle = Handle,
                WorkingDirectory = Environment.SystemDirectory
            });
            // An existing application can receive the file without returning a
            // process handle. Keep the copy available for the window's lifetime.
            if (stage != null) Disposed += (_, _) => stage.Cleanup();
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            stage?.Cleanup();
            throw new OperationCanceledException();
        }
        catch
        {
            stage?.Cleanup();
            throw;
        }
    }
}
