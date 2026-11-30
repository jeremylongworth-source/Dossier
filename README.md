# PMGate Dossier

Create, verify, and publish BagIt evidence packages from local files. Dossier reports payload integrity, the expected SHA-256 pin, and checklist completeness separately.

## Build and launch on Windows

Use the .NET 10 SDK to build. To run the desktop app, install the .NET 10
Desktop Runtime and Python 3.11 or later. Set `EVIDENCEPACK_PYTHON` to the full path
of the Python executable if it is outside your PATH.

From the repository root, run:

```powershell
dotnet publish desktop/EvidencePack.Desktop.csproj -c Release --self-contained false
.\desktop\bin\Release\net10.0-windows\publish\EvidencePack.Desktop.exe
```

Keep the files in the published folder together.

Use **Help (F1)** for an offline quick start. Select **Load example** to open
the bundled files. Use **Check setup** to diagnose Python or **Choose Python…**
to select an installed interpreter. The
[Dossier wiki](https://github.com/jeremylongworth-source/Dossier/wiki) covers
additional workflows and command-line examples.

## Try the included example

Set `EVIDENCEPACK_BAGIT_SCRIPT` to the full path of a local BagIt verifier, or use **Pick verifier script** in the app. Use **bagit.py** from the extracted source ZIP. [BagIt 1.9.0 release](https://github.com/LibraryOfCongress/bagit-python/releases/tag/v1.9.0)

1. In **Create bag**, choose **Open draft** and select [the sample draft](examples/spec.json). Keep [the sample CSV](examples/input.csv) beside it.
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
