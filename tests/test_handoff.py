"""Run with an unpacked BagIt distribution and prepared A/B/C specimens."""

import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[1]
CLI = ROOT / "evidencepack.py"
FIXTURES = os.environ.get("EVIDENCEPACK_SPECIMENS")
VERIFIER = os.environ.get("EVIDENCEPACK_BAGIT_SCRIPT")

# Insert abrupt exits only in the test subprocess. It calls the real CLI main.
INTERRUPT = """
import os, sys
from pathlib import Path
import evidencepack

point = sys.argv.pop(1)
if point == 'during_copy':
    def partial_copy(source, stage, **kwargs):
        evidencepack.shutil.copyfile(source / 'bagit.txt', stage / 'bagit.txt')
        os._exit(91)
    evidencepack.shutil.copytree = partial_copy
else:
    rename = Path.rename
    def interrupted_rename(stage, destination):
        if point == 'after_rename':
            rename(stage, destination)
        os._exit(91)
    Path.rename = interrupted_rename
sys.exit(evidencepack.main())
"""


def contents(folder):
    return {p.relative_to(folder): hashlib.sha256(p.read_bytes()).hexdigest()
            for p in folder.rglob("*") if p.is_file()}


class HandoffTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        if not VERIFIER or not Path(VERIFIER).is_file():
            raise RuntimeError("Set EVIDENCEPACK_BAGIT_SCRIPT to the local BagIt verifier")
        if FIXTURES:
            cls.fixture_dir = Path(FIXTURES)
            return
        scratch = tempfile.TemporaryDirectory()
        cls.addClassCleanup(scratch.cleanup)
        cls.fixture_dir = Path(scratch.name) / "specimens"
        archive = ROOT / "PMGateAI_EvidencePack_GapClosure_v0_2.zip"
        subprocess.run([sys.executable, "-B", str(ROOT / "tests/prepare_specimens.py"),
                        str(archive), str(cls.fixture_dir)], check=True, stdout=subprocess.DEVNULL)

    def setUp(self):
        self.specimens = self.fixture_dir
        self.pin = (self.specimens / "external-pin.txt").read_text().strip()

    def run_cli(self, *args, point=None):
        entry = ["-c", INTERRUPT, point] if point else [str(CLI)]
        return subprocess.run([sys.executable, "-B", *entry, *map(str, args),
                               "--bagit-script", VERIFIER, "--expected-tag-sha256", self.pin],
                              cwd=ROOT, capture_output=True, text=True, timeout=70)

    def rewrite_metadata(self, bag, relative, document):
        metadata = bag / relative
        metadata.write_bytes(json.dumps(document).encode())
        tag = bag / "tagmanifest-sha256.txt"
        digest = hashlib.sha256(metadata.read_bytes()).hexdigest()
        lines = tag.read_text().splitlines()
        self.assertEqual(sum(line.endswith(f"  {relative}") for line in lines), 1)
        tag.write_bytes(("\n".join(
            f"{digest}  {relative}" if line.endswith(f"  {relative}") else line
            for line in lines) + "\n").encode())
        self.pin = hashlib.sha256(tag.read_bytes()).hexdigest()

    def test_resolved_and_unresolved_checklists(self):
        for resolved in (True, False):
            with self.subTest(resolved=resolved), tempfile.TemporaryDirectory() as folder:
                bag = Path(folder) / "bag"
                shutil.copytree(self.specimens / "A", bag)
                relative = "metadata/requirements.json"
                document = json.loads((bag / relative).read_bytes())
                first, second = document["requirements"]
                second.pop("reason")
                second.update(status="present", evidence_ids=first["evidence_ids"] if resolved else
                              ["00000000-0000-0000-0000-000000000099"])
                self.rewrite_metadata(bag, relative, document)
                before = contents(bag)
                run = self.run_cli("verify", bag)
                result = json.loads(run.stdout)
                self.assertEqual((result["bagit"], result["pin"], result["profile"]),
                                 ("passed", "match", "checks_passed"))
                self.assertEqual(run.returncode, 0 if resolved else 1)
                self.assertEqual(result["requirements"]["gaps"], [] if resolved else
                                 [{"id": "r2", "status": "unresolved", "importance": "required"}])
                if os.name == "nt" and resolved:
                    target = Path(folder) / "published"
                    run = self.run_cli("publish", bag, target)
                    self.assertEqual(run.returncode, 0, run.stdout)
                    self.assertTrue(json.loads(run.stdout)["published"])
                    self.assertEqual(contents(target), before)
                self.assertEqual(contents(bag), before)

    def test_integrity_completeness_and_pin_are_independent(self):
        for label, code, integrity, pin in (
            ("A", 1, "passed", "match"), ("B", 2, "failed", "match"),
            ("C", 2, "passed", "mismatch"),
        ):
            with self.subTest(label=label):
                run = self.run_cli("verify", self.specimens / label)
                result = json.loads(run.stdout)
                self.assertEqual((run.returncode, result["bagit"], result["pin"]),
                                 (code, integrity, pin))
                self.assertEqual(result["requirements"]["gaps"],
                                 [{"id": "r2", "status": "missing", "importance": "required"}])

    def test_profile_checks_fail_even_when_bagit_passes(self):
        for reason in ("size", "digest", "cycle", "unknown-parent", "missing-field", "date", "unknown-field"):
            with self.subTest(reason=reason), tempfile.TemporaryDirectory() as folder:
                bag = Path(folder) / "bag"
                shutil.copytree(self.specimens / "A", bag)
                relative = "metadata/evidencepack.json"
                metadata = bag / relative
                document = json.loads(metadata.read_bytes())
                original, derivative = document["items"]
                if reason == "size":
                    original["size"] += 1
                elif reason == "digest":
                    original["sha256"] = "0" * 64
                elif reason == "cycle":
                    derivative["parents"] = [derivative["id"]]
                elif reason == "unknown-parent":
                    derivative["parents"] = ["00000000-0000-0000-0000-000000000099"]
                elif reason == "missing-field":
                    del original["source_note"]
                elif reason == "date":
                    document["created_at"] = "2026-11-27T00:00:00"
                else:
                    document["unexpected"] = True
                self.rewrite_metadata(bag, relative, document)
                run = self.run_cli("verify", bag)
                result = json.loads(run.stdout)
                self.assertEqual((run.returncode, result["bagit"], result["pin"]),
                                 (2, "passed", "match"))
                if reason in ("missing-field", "date", "unknown-field"):
                    self.assertEqual(result["requirements"]["status"], "invalid")
                    self.assertEqual(result["profile"], "not_checked")
                else:
                    self.assertEqual(result["profile"], "invalid")

    def test_profile_requires_complete_tag_manifest_inventory(self):
        with tempfile.TemporaryDirectory() as folder:
            bag = Path(folder) / "bag"
            shutil.copytree(self.specimens / "A", bag)
            tag = bag / "tagmanifest-sha256.txt"
            tag.write_bytes(b"".join(line for line in tag.read_bytes().splitlines(keepends=True)
                                     if not line.rstrip().endswith(b"  metadata/requirements.json")))
            self.pin = hashlib.sha256(tag.read_bytes()).hexdigest()
            run = self.run_cli("verify", bag)
            result = json.loads(run.stdout)
            self.assertEqual((run.returncode, result["bagit"], result["profile"]),
                             (2, "passed", "invalid"))

    @unittest.skipUnless(os.name == "nt", "Windows publication")
    def test_publish_recovers_from_abrupt_process_exit(self):
        source = self.specimens / "A"
        baseline = contents(source)
        for point in ("during_copy", "before_rename", "after_rename"):
            with self.subTest(point=point), tempfile.TemporaryDirectory() as folder:
                final = Path(folder) / "published"
                run = self.run_cli("publish", source, final, point=point)
                self.assertEqual(run.returncode, 91, run.stderr)
                self.assertEqual(final.exists(), point == "after_rename")
                retry = self.run_cli("publish", source, final)
                self.assertEqual(retry.returncode, 3 if point == "after_rename" else 1, retry.stdout)
                self.assertEqual(contents(final), baseline)
                self.assertEqual(contents(source), baseline)
                self.assertEqual(self.run_cli("verify", final).returncode, 1)

    @unittest.skipUnless(os.name == "nt", "Windows publication")
    @unittest.skipUnless(os.name == "nt", "Windows directory publication")
    def test_publish_rejects_destination_inside_source_with_parent_segments(self):
        with tempfile.TemporaryDirectory() as folder:
            source = Path(folder) / "source"
            shutil.copytree(self.specimens / "A", source)
            before = contents(source)
            sibling = Path(folder) / "sibling"
            sibling.mkdir()
            destination = sibling / ".." / source.name / "published"
            result = self.run_cli("publish", source, destination)
            self.assertEqual(result.returncode, 3, result.stdout + result.stderr)
            self.assertIn("outside the source bag", json.loads(result.stdout)["error"])
            self.assertFalse(destination.exists())
            self.assertEqual(contents(source), before)
            self.assertFalse(list(source.glob(".evidencepack-stage-*")))

    def test_failed_verification_never_publishes(self):
        for label in ("B", "C"):
            with self.subTest(label=label), tempfile.TemporaryDirectory() as folder:
                final = Path(folder) / "published"
                result = self.run_cli("publish", self.specimens / label, final)
                self.assertEqual(result.returncode, 2, result.stdout)
                self.assertFalse(json.loads(result.stdout)["published"])
                self.assertEqual(list(final.parent.iterdir()), [])

    @unittest.skipUnless(os.name == "nt", "Windows directory authoring")
    def test_create_round_trip_preserves_sources_and_refuses_overwrite(self):
        source = self.specimens / "A"
        before = contents(source)
        spec = json.loads((source / "metadata/evidencepack.json").read_bytes())
        spec.pop("format")
        spec["requirements"] = json.loads((source / "metadata/requirements.json").read_bytes())
        for item in spec["items"]:
            item["source"] = str(source / item.pop("path"))
            del item["size"], item["sha256"]

        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            spec_path, output = root / "spec.json", root / "new-bag"
            spec_path.write_text(json.dumps(spec), encoding="utf-8")
            command = [sys.executable, "-B", str(CLI), "create", str(spec_path), str(output),
                       "--bagit-script", VERIFIER]
            run = subprocess.run(command, capture_output=True, timeout=70)
            self.assertEqual(run.returncode, 1, run.stdout + run.stderr)
            created = json.loads(run.stdout)
            self.assertTrue(created["created"])
            self.assertEqual(created["requirements"]["gaps"][0]["id"], "r2")
            self.pin = created["tagmanifest_sha256"]
            result = self.run_cli("verify", output)
            self.assertEqual(result.returncode, 1, result.stdout + result.stderr)
            self.assertEqual(json.loads(result.stdout)["pin"], "match")
            subprocess.run([sys.executable, "-B", VERIFIER, "--validate", str(output)],
                           check=True, capture_output=True, timeout=70)
            authored = contents(output)
            for relative, digest in before.items():
                if relative.parts[0] == "data":
                    self.assertEqual(authored[relative], digest)
            again = subprocess.run(command, capture_output=True, timeout=70)
            self.assertEqual(again.returncode, 3, again.stdout + again.stderr)
            self.assertEqual(contents(output), authored)
            self.assertEqual(contents(source), before)
            spec["items"][1]["parents"] = []
            spec_path.write_text(json.dumps(spec), encoding="utf-8")
            rejected = root / "rejected"
            command[5] = str(rejected)
            invalid = subprocess.run(command, capture_output=True, timeout=70)
            self.assertEqual(invalid.returncode, 2, invalid.stdout + invalid.stderr)
            self.assertFalse(json.loads(invalid.stdout)["created"])
            self.assertFalse(rejected.exists())
            self.assertFalse(list(root.glob(".evidencepack-stage-*")))
