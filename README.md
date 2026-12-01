# PMGate Dossier

![PMGate Dossier. Evidence you can verify. Create, verify and publish local evidence packages.](assets/branding/dossier/promotion/dossier-readme-1280x320.png)

Create, verify, and publish BagIt evidence packages from local files. Dossier reports payload integrity, the expected SHA-256 pin, and checklist completeness separately.

## Application overview

Dossier is an open-source desktop application for preparing
reviewable evidence packages and verified local handoffs.

**Windows | Python 3.11+ | .NET 10 | MIT License**

![Dossier verifying a synthetic evidence package with successful integrity, pin, profile and requirements checks. Local paths redacted.](assets/branding/dossier/screenshots/02-verify-evidence-package.png)

## Core capabilities

- Create structured BagIt evidence packages from local files.
- Verify payload integrity using SHA-256 checksums.
- Compare the tag-manifest against an expected SHA-256 pin.
- Assess evidence requirements and identify missing items.
- Detect modified evidence and distinguish validation failures
  from unavailable verification dependencies.
- Publish and independently verify local evidence package copies.

## Application workflow

1. **Create:** Assemble files and evidence requirements.
2. **Verify:** Review integrity, expected pin and completeness.
3. **Publish:** Prepare a verified local evidence handoff.
4. **Review:** Verify the published copy.

### Application screenshots

- [Create an evidence package](assets/branding/dossier/screenshots/01-create-evidence-package.png)
- [Verify an evidence package](assets/branding/dossier/screenshots/02-verify-evidence-package.png)
- [Review a published copy](assets/branding/dossier/screenshots/03-verify-published-copy.png)
- [Detect modified evidence](assets/branding/dossier/screenshots/04-detect-modified-evidence.png)

Integrity verification does not establish factual truth,
source authenticity or legal admissibility.

## Run from a Windows ZIP

If you received a Windows ZIP, choose **Extract All** and keep the files
together. Open the extracted folder and launch **EvidencePack.Desktop.exe**.
Follow `Start here.txt` for setup. The app uses Python 3.11 or later.
ZIPs that omit the .NET runtime require the .NET 10 Desktop Runtime.

## Build from source

Use the .NET 10 SDK to build. The folder produced by these commands uses
the .NET 10 Desktop Runtime and Python 3.11 or later.

Run these commands from the repository root.

```powershell
dotnet publish desktop/EvidencePack.Desktop.csproj -c Release --self-contained false
.\desktop\bin\Release\net10.0-windows\publish\EvidencePack.Desktop.exe
```

Keep the files in the published folder together.

## Help and examples

Press **F1** to open Help. **Load example** opens the bundled sample.
Use **Check setup** to check Python or **Choose Python…** to select an
installed interpreter. Press **F6** to focus the latest status message.

[Setup and troubleshooting](https://github.com/jeremylongworth-source/Dossier/wiki/Getting-Started) ·
[Common use cases](https://github.com/jeremylongworth-source/Dossier/wiki/Common-Use-Cases) ·
[Keyboard and accessibility](https://github.com/jeremylongworth-source/Dossier/wiki/Keyboard-and-Accessibility)

## Try the included example

Set `EVIDENCEPACK_BAGIT_SCRIPT` to the full path of a local BagIt verifier, or use **Pick verifier script** in the app. Use **bagit.py** from the extracted source ZIP. [BagIt 1.9.0 release](https://github.com/LibraryOfCongress/bagit-python/releases/tag/v1.9.0)

1. In **Help (F1)**, choose **Load example** to open the bundled draft. To browse manually, open [the sample draft](examples/spec.json) in **Create bag** with [its CSV](examples/input.csv) beside it.
2. Enter a new bag folder and choose **Create**.
3. Choose **Review created bag**, then **Verify**. The sample passes BagIt and profile checks, matches the original pin, and has complete requirements.
4. To prepare a handoff, enter a new publication folder and choose **Publish**. Use **Review published copy** to switch verification to that copy.

## Run from the command line

```powershell
$env:EVIDENCEPACK_BAGIT_SCRIPT = Read-Host "Full path to bagit.py"
$created = python -B evidencepack.py create examples/spec.json sample-bag --bagit-script $env:EVIDENCEPACK_BAGIT_SCRIPT | ConvertFrom-Json
python -B evidencepack.py verify sample-bag --bagit-script $env:EVIDENCEPACK_BAGIT_SCRIPT --expected-tag-sha256 $created.tagmanifest_sha256
```

When verifying a bag from someone else, obtain the expected pin separately from the bag. Integrity checks can pass even when the checklist has missing evidence.

## Run the tests

Run on Windows with `EVIDENCEPACK_BAGIT_SCRIPT` set as above.

```powershell
python -B -m unittest discover -s tests -p test_smoke.py -v
```

The commands above use the included source or synthetic data. Archive-backed test fixtures are maintained separately.

## License

[MIT](LICENSE)

## Project and community

PMGate Dossier is part of the [PMGate ecosystem](https://pmgate.ai/). The documented desktop workflow targets Windows; other platform support is not claimed here. See the installation and testing instructions above for prerequisites and verification.

- [Contributing](CONTRIBUTING.md)
- [Security policy](SECURITY.md)
- [Code of conduct](CODE_OF_CONDUCT.md)
- [Changelog](CHANGELOG.md)
- [Report an issue](https://github.com/jeremylongworth-source/Dossier/issues)

## Support development

If PMGate Dossier is useful to you, consider [sponsoring development on GitHub](https://github.com/sponsors/jeremylongworth-source).
