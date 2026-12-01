"""Exercise the Windows authoring workflow with original synthetic bytes."""

import json
import os
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory
import unittest


@unittest.skipUnless(os.name == "nt", "Windows directory authoring")
class SmokeTests(unittest.TestCase):
    def test_create_and_verify_without_research_archive(self):
        verifier = os.environ.get("EVIDENCEPACK_BAGIT_SCRIPT")
        self.assertTrue(verifier and Path(verifier).is_file(),
                        "Set EVIDENCEPACK_BAGIT_SCRIPT to the local BagIt verifier")
        cli = Path(__file__).resolve().parents[1] / "evidencepack.py"
        with TemporaryDirectory() as folder:
            root = Path(folder)
            source = root / "reading.txt"
            original = b"synthetic reading: 17\n"
            source.write_bytes(original)
            item_id = "00000000-0000-0000-0000-000000000101"
            spec = root / "spec.json"
            spec.write_text(json.dumps({
                "version": "0.2.0",
                "package_id": "00000000-0000-0000-0000-000000000102",
                "export_id": "00000000-0000-0000-0000-000000000103",
                "created_at": "2026-11-28T00:00:00Z",
                "items": [{"id": item_id, "role": "original", "source": source.name,
                           "original_filename": source.name, "source_note": "Synthetic smoke test",
                           "parents": []}],
                "requirements": {"version": "0.2.0", "template_id": "reading",
                                 "template_version": "1", "requirements": [
                                     {"id": "reading", "label": "Provide reading",
                                      "importance": "required", "status": "present",
                                      "evidence_ids": [item_id]},
                                 ]},
            }), encoding="utf-8")
            bag = root / "bag"
            command = [sys.executable, "-B", str(cli)]
            created = subprocess.run([*command, "create", str(spec), str(bag),
                                      "--bagit-script", verifier], capture_output=True, timeout=70)
            self.assertEqual(created.returncode, 0, created.stdout + created.stderr)
            result = json.loads(created.stdout)
            self.assertTrue(result["created"])
            verified = subprocess.run([*command, "verify", str(bag), "--bagit-script", verifier,
                                       "--expected-tag-sha256", result["tagmanifest_sha256"]],
                                      capture_output=True, timeout=70)
            self.assertEqual(verified.returncode, 0, verified.stdout + verified.stderr)
            status = json.loads(verified.stdout)
            self.assertEqual((status["bagit"], status["pin"], status["requirements"]["status"]),
                             ("passed", "match", "complete"))
            payload = bag / "data/items" / item_id / "content.bin"
            self.assertEqual(payload.read_bytes(), original)
            self.assertEqual(source.read_bytes(), original)

            payload.write_bytes(b"changed after verification\n")

            # Corrupted evidence must be distinguished from verifier failure.
            tampered = subprocess.run(
                [*command, "verify", str(bag),
                 "--bagit-script", verifier,
                 "--expected-tag-sha256", result["tagmanifest_sha256"]],
                capture_output=True, timeout=70)
            self.assertEqual(tampered.returncode, 2,
                             tampered.stdout + tampered.stderr)
            tampered_status = json.loads(tampered.stdout)
            self.assertEqual(tampered_status["bagit"], "failed")
            self.assertEqual(tampered_status["pin"], "match")
            self.assertEqual(tampered_status["profile"], "invalid")

            # Missing and crashing verifiers must remain unavailable.
            crashing_verifier = root / "crashing_verifier.py"
            crashing_verifier.write_text(
                "raise RuntimeError('Bag validation failed')\n",
                encoding="utf-8")

            for unavailable in (
                root / "missing_verifier.py",
                crashing_verifier,
            ):
                with self.subTest(verifier=unavailable.name):
                    failed = subprocess.run(
                        [*command, "verify", str(bag),
                         "--bagit-script", str(unavailable)],
                        capture_output=True, timeout=70)
                    self.assertEqual(failed.returncode, 3,
                                     failed.stdout + failed.stderr)
                    self.assertEqual(
                        json.loads(failed.stdout)["bagit"],
                        "unavailable")

            inspection = [*command, "inspect", str(bag)]
            inspected = subprocess.run(inspection, capture_output=True, timeout=15)
            self.assertEqual(inspected.returncode, 0, inspected.stdout + inspected.stderr)
            details = json.loads(inspected.stdout)
            self.assertEqual([details[key] for key in ("bagit", "pin", "profile")],
                             ["not_checked", "not_checked", "not_checked"])
            self.assertEqual(details["package"]["items"][0]["id"], item_id)
            self.assertEqual(details["requirements"]["status"], "complete")
            self.assertEqual(payload.read_bytes(), b"changed after verification\n")
            payload.unlink()
            missing = subprocess.run(inspection, capture_output=True, timeout=15)
            self.assertEqual(missing.returncode, 1, missing.stdout + missing.stderr)
            self.assertEqual(json.loads(missing.stdout)["requirements"]["gaps"],
                             [{"id": "reading", "status": "unresolved", "importance": "required"}])
