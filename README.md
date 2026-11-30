# PMGate Dossier

Create, verify, and publish BagIt evidence packages from local files. Dossier reports integrity, the expected SHA-256 pin, and checklist completeness separately.

## Windows desktop

Build from the repository root with the .NET 10 SDK:

```powershell
dotnet publish desktop/EvidencePack.Desktop.csproj -c Release --self-contained false
.\desktop\bin\Release\net10.0-windows\publish\EvidencePack.Desktop.exe
```

Keep the published folder together. The target machine needs the .NET 10
Desktop Runtime and Python 3.11 or later. Set `EVIDENCEPACK_PYTHON` if you need
to select a specific Python executable.

Set `EVIDENCEPACK_BAGIT_SCRIPT` to a local BagIt verifier script, or choose it in the desktop app. Open `examples/spec.json` in **Create bag**, enter a new destination, and choose **Create**. Choose **Review created bag** to load the bag and its original pin. After publishing, choose **Review published copy** to verify the copy.

## Command line

```powershell
python -B evidencepack.py create examples/spec.json sample-bag --bagit-script $env:EVIDENCEPACK_BAGIT_SCRIPT
python -B evidencepack.py inspect sample-bag
python -B evidencepack.py verify sample-bag --bagit-script $env:EVIDENCEPACK_BAGIT_SCRIPT
```

The smoke test requires Windows and a local BagIt verifier. Keep expected pins supplied by the sender separately from the bag. A bag with missing required evidence can still pass integrity verification.

## Tests

Run the tests that use synthetic inputs from a fresh checkout:

```powershell
python -B -m unittest discover -s tests -p test_smoke.py -v
```

The public repository includes synthetic examples. The optional archive
parity checks require separately supplied research fixtures.

## License

[MIT](LICENSE)
