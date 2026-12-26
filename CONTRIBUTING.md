# Contributing to FreeRAR

Submit only work you have the right to contribute under the project's [MIT license](LICENSE). For third-party work, identify the source, exact version, license and required notices in the pull request. Preserve the conditions of each upstream license.

Do not submit proprietary RARLAB or WinRAR code, binaries, resources, keys, icons, screenshots or copied manual text. Do not use license-restricted UnRAR source to develop a compatible compressor. Use original artwork, documented formats, authorized test data and appropriately licensed libraries. Describe interoperability accurately and avoid implying endorsement. Review the [project notice](NOTICE.md) before distributing a build.

## Translations

Edit the UTF-8 tab-separated catalogs in `languages`. The first column is the English lookup key. Each other column is a locale. Keep entries on one line, preserve names such as FreeRAR and RARLAB, and keep file extensions, shortcuts and units meaningful. Short labels are particularly useful for buttons and column headers. The installer and standalone extractor embed only the strings they need. The main application embeds all three catalogs.

## Verification

Run the Windows build and tests described in [README.md](README.md). Include tests for changed archive behavior and verify that installer changes preserve existing Windows choices. Use generated, non-sensitive archive fixtures. Never attach user files or passwords to public test reports.

## Publishing a Windows release

Update `Version` in `Directory.Build.props` and the version shown in About and the documentation. After the reviewed commit reaches `master`, create and push an annotated tag named `vX.Y.Z` matching the project version. The following PowerShell commands use the version in the current checkout.

```powershell
$version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
git tag -a "v$version" -m "FreeRAR $version" && git push origin "refs/tags/v$version"
```

The [Windows installers workflow](https://github.com/ashajkofci/FreeRAR/actions/workflows/windows.yml) publishes the installer, portable ZIP and SHA-256 checksums after the build and installation tests pass. Branch pushes and pull requests only build and test.

To publish an older tag or retry a failed release, choose **Run workflow** on `master` and enter the existing tag in **release_tag**. Leave it blank for a build only. Published releases are left unchanged. If a draft exists, inspect its assets before publishing or retrying.
