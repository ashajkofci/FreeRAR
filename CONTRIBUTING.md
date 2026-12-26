# Contributing to FreeRAR

Submit only work you have the right to contribute under the project's [MIT license](LICENSE). For third-party work, identify the source, exact version, license and required notices in the pull request. Preserve the conditions of each upstream license.

Do not submit proprietary RARLAB or WinRAR code, binaries, resources, keys, icons, screenshots or copied manual text. Do not use license-restricted UnRAR source to develop a compatible compressor. Use original artwork, documented formats, authorized test data and appropriately licensed libraries. Describe interoperability accurately and avoid implying endorsement. Review the [project notice](NOTICE.md) before distributing a build.

## Translations

Edit the UTF-8 tab-separated catalogs in `languages`. The first column is the English lookup key. Each other column is a locale. Keep entries on one line, preserve names such as FreeRAR and RARLAB, and keep file extensions, shortcuts and units meaningful. Short labels are particularly useful for buttons and column headers. The installer and standalone extractor embed only the strings they need. The main application embeds all three catalogs.

## Verification

Run the Windows build and tests described in [README.md](README.md). Include tests for changed archive behavior and verify that installer changes preserve existing Windows choices. Use generated, non-sensitive archive fixtures. Never attach user files or passwords to public test reports.
