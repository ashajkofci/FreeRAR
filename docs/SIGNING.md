# Verify a FreeRAR download

Starting with version 0.3.7, FreeRAR signs its own Windows programs with a self-signed certificate. **Windows may still show “Unknown publisher.”** The certificate alone cannot establish that a file came from this project. Do not install it as a trusted root or turn off Windows security checks.

## Check the GitHub build

Download the installer or portable ZIP from [FreeRAR releases](https://github.com/ashajkofci/FreeRAR/releases). GitHub signs a record of the files produced by the release workflow. To check your download, install the [GitHub CLI](https://cli.github.com/), sign in with `gh auth login` if prompted, and open PowerShell in the download folder.

Run the command for the file you downloaded. Change the version in the filename for newer releases.

```powershell
gh attestation verify .\FreeRAR-0.3.10-setup.exe --repo ashajkofci/FreeRAR --signer-workflow ashajkofci/FreeRAR/.github/workflows/windows.yml
```

```powershell
gh attestation verify .\FreeRAR-0.3.10-windows.zip --repo ashajkofci/FreeRAR --signer-workflow ashajkofci/FreeRAR/.github/workflows/windows.yml
```

Check that verification succeeds for **ashajkofci/FreeRAR**. If verification fails, stop and check the filename, version and download source. GitHub's [attestation guide](https://docs.github.com/en/actions/how-tos/secure-your-work/use-artifact-attestations/use-artifact-attestations) explains what this check proves.

## How FreeRAR verifies an update

Starting with 0.3.8, each release includes `SHA256SUMS.txt.sig`, a detached RSA-3072 signature of the exact bytes of `SHA256SUMS.txt`. FreeRAR uses SHA-256 and PKCS#1 v1.5 verification with the [update public key](../src/UpdateKey.xml) built into the running application. The private update key is stored as an encrypted GitHub Actions environment secret and used only in the release signing step.

The updater accepts a newer stable release only. It verifies the signature, finds exactly one checksum for the expected versioned installer name, then checks the downloaded installer against that checksum. It verifies the saved file again while holding it open against changes through launch. A missing signature, a mismatched version or a changed installer stops the update.

The update key is separate from the temporary Windows certificate. A self-signed Windows certificate alone cannot authorize an update. You do not need GitHub CLI or a GitHub account to update inside FreeRAR.

## What the signatures cover

- Each signed build uses a fresh non-exportable Authenticode key on the Windows runner. The build removes the certificate and its private key from the personal store when packaging ends.
- The Windows installer, uninstaller, setup helper, FreeRAR app, archive engine and Explorer extension carry SHA-256 Authenticode signatures. Their certificate is valid for one year. These embedded signatures do not include a separate timestamp. The GitHub record provides an independent way to check the release files.
- The workflow checks the signed files and both installation scopes. The public GitHub attestation covers those six binaries, the portable ZIP, `SHA256SUMS.txt` and, from 0.3.8, the detached update signature. You can use the same verification command on an extracted FreeRAR binary.
- Third-party libraries retain their original signatures, if any. The package verification covers them as part of the installer and ZIP. Self-extracting archives you create contain your own data and do not inherit FreeRAR's signature.

Earlier releases, including v0.3.6, remain unsigned. [Microsoft's Windows signing guide](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options) describes the difference between self-signed and publicly trusted certificates.
