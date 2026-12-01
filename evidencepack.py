"""APP-001 local directory handoff."""

import argparse
from contextlib import contextmanager
from datetime import datetime
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import stat
import subprocess
import sys
import tempfile

UUID = r"[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}"
SHA256 = r"[a-f0-9]{64}"


def check_tree(root):
    for path in (*root.parents, root):
        check_entry(path)
    if not root.is_dir():
        raise ValueError("Expected a local directory bag")
    for parent, dirs, files in os.walk(root, onerror=lambda error: (_ for _ in ()).throw(error)):
        for name in dirs + files:
            check_entry(Path(parent) / name)
    if (root / "fetch.txt").exists():
        raise ValueError("Remote fetch lists are outside the directory handoff scope")


def check_entry(path):
    info = path.lstat()
    if (getattr(info, "st_file_attributes", 0) & 0x400
            or not (stat.S_ISREG(info.st_mode) or stat.S_ISDIR(info.st_mode))):
        raise ValueError("Linked or special filesystem entries are unsupported")


def unique_keys(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"Duplicate metadata key: {key}")
        result[key] = value
    return result


def reject_constant(value):
    raise ValueError(f"Invalid JSON constant: {value}")


def load_metadata(path):
    with path.open("rb") as stream:
        raw = stream.read(1024 * 1024 + 1)
    if len(raw) > 1024 * 1024:
        raise ValueError("Metadata exceeds 1 MiB")
    document = json.loads(raw.decode("utf-8"), object_pairs_hook=unique_keys,
                          parse_constant=reject_constant)
    if not isinstance(document, dict) or document.get("version") != "0.2.0":
        raise ValueError("Expected APP-001 metadata version 0.2.0")
    return document


def fields(record, required, optional=""):
    required, optional = set(required.split()), set(optional.split())
    if not isinstance(record, dict) or not required <= record.keys() <= required | optional:
        raise ValueError("Missing or unknown metadata fields")


def text_fields(record, names):
    for name in names.split():
        if name in record and not (isinstance(record[name], str) and 1 <= len(record[name]) <= 2048):
            raise ValueError(f"Expected nonempty text for {name}")


def pattern_fields(record, names, pattern):
    for name in names.split():
        if name in record and not (isinstance(record[name], str) and re.fullmatch(pattern, record[name])):
            raise ValueError(f"Invalid {name}")


def indexed(records):
    if not isinstance(records, list):
        raise ValueError("Expected a record array")
    result = {}
    for record in records:
        key = record["id"]
        if not isinstance(key, str) or not key or key in result:
            raise ValueError("Invalid or duplicate record ID")
        result[key] = record
    return result


def manifest_paths(path, expected):
    seen = []
    with path.open("rb") as stream:
        for _ in expected:
            line = stream.readline(1024)
            match = re.fullmatch(rb"([0-9a-f]{64})  ([!-~]+)\n", line)
            if match is None:
                raise ValueError(f"Invalid SHA-256 manifest line in {path.name}")
            seen.append(match[2].decode("ascii"))
        if stream.read(1) or seen != sorted(expected):
            raise ValueError(f"Unexpected manifest inventory or ordering in {path.name}")


def check_profile(root, items):
    if not items:
        raise ValueError("At least one item is required")
    tags = {"bag-info.txt", "bagit.txt", "manifest-sha256.txt",
            "metadata/evidencepack.json", "metadata/requirements.json"}
    payloads = {item["path"] for item in items.values()}
    files = {path.relative_to(root).as_posix() for path in root.rglob("*") if path.is_file()}
    if files != tags | payloads | {"tagmanifest-sha256.txt"}:
        raise ValueError("Unexpected or missing profile files")
    manifest_paths(root / "manifest-sha256.txt", payloads)
    manifest_paths(root / "tagmanifest-sha256.txt", tags)
    remaining = {}
    children = {key: [] for key in items}
    for key, item in items.items():
        role, parents = item["role"], item["parents"]
        if (not isinstance(parents, list) or not all(isinstance(p, str) and p in items for p in parents)
                or len(parents) != len(set(parents))):
            raise ValueError("Invalid derivative parents")
        if role == "original":
            valid = not parents and "transformation" not in item
        elif role == "derivative":
            valid = parents and isinstance(item.get("transformation"), str) and item["transformation"].strip()
        else:
            valid = False
        if not valid:
            raise ValueError("Invalid item role or transformation")
        remaining[key] = len(parents)
        for parent in parents:
            children[parent].append(key)
        with (root / item["path"]).open("rb") as stream:
            if (type(item["size"]) is not int or item["size"] != os.fstat(stream.fileno()).st_size
                    or item["sha256"] != hashlib.file_digest(stream, "sha256").hexdigest()):
                raise ValueError(f"Item metadata disagrees with payload: {key}")
    roots = [key for key, count in remaining.items() if count == 0]
    visited = 0
    while roots:
        visited += 1
        for child in children[roots.pop()]:
            remaining[child] -= 1
            if not remaining[child]:
                roots.append(child)
    if visited != len(items):
        raise ValueError("Derivative relationships contain a cycle")


def requirements(root):
    package = load_metadata(root / "metadata/evidencepack.json")
    fields(package, "format version package_id export_id created_at items", "prior_export_id")
    pattern_fields(package, "package_id export_id prior_export_id", UUID)
    if package["format"] != "evidencepack" or not isinstance(package["created_at"], str):
        raise ValueError("Invalid format or created_at")
    stamp = package["created_at"]
    if (not re.fullmatch(r"[0-9]{4}-[0-9]{2}-[0-9]{2}[Tt][0-9]{2}:[0-9]{2}:[0-9]{2}(?:\.[0-9]+)?(?:[Zz]|[+-][0-9]{2}:[0-9]{2})", stamp)
            or datetime.fromisoformat(stamp.upper()).utcoffset() is None):
        raise ValueError("created_at must be a date-time with an offset")
    checklist = load_metadata(root / "metadata/requirements.json")
    fields(checklist, "version template_id template_version requirements")
    text_fields(checklist, "template_id template_version")
    items = indexed(package["items"])
    records = indexed(checklist["requirements"])
    available = set()
    for key, item in items.items():
        name = item["path"]
        fields(item, "id role path original_filename size sha256 source_note parents", "transformation")
        text_fields(item, "original_filename source_note transformation")
        if (not re.fullmatch(UUID, key)
                or name != f"data/items/{key}/content.bin"):
            raise ValueError("Invalid evidence path")
        if (root / name).is_file():
            available.add(key)
    gaps = []
    for key, record in records.items():
        fields(record, "id label importance status evidence_ids", "reason actor")
        text_fields(record, "id label reason actor")
        status, links = record["status"], record["evidence_ids"]
        importance = record["importance"]
        if (status not in ("present", "missing", "waived", "not_applicable", "unresolved")
                or importance not in ("required", "recommended")
                or not isinstance(links, list)
                or not all(isinstance(link, str) and re.fullmatch(UUID, link) for link in links)
                or len(set(links)) != len(links)):
            raise ValueError("Invalid requirement status, importance, or evidence links")
        if status != "present" and (links or not record.get("reason")):
            raise ValueError("Non-present requirements need a reason and no evidence links")
        if status == "present" and (not links or set(links) - available):
            gaps.append({"id": key, "status": "unresolved", "importance": importance})
        elif status in ("missing", "unresolved"):
            gaps.append({"id": key, "status": status, "importance": importance})
        elif status in ("waived", "not_applicable"):
            if status == "waived" and not record.get("actor"):
                raise ValueError("Invalid waiver or applicability record")
            if status == "waived":
                gaps.append({"id": key, "status": "waived", "importance": importance})
    result = {"status": "incomplete" if any(gap["importance"] == "required" for gap in gaps)
              else "complete", "gaps": gaps}
    return result, package, checklist


def inspect(root):
    check_tree(root)
    result, package, checklist = requirements(root)
    return {"package": package, "checklist": checklist, "requirements": result,
            "bagit": "not_checked", "pin": "not_checked", "profile": "not_checked"}


def verify(root, verifier, expected):
    check_tree(root)
    # Keep an unavailable verifier distinct from a failed integrity check.
    result = {"bagit": "unavailable", "requirements": None, "pin": "not_checked"}
    try:
        if not verifier.is_file():
            raise FileNotFoundError("BagIt script is unavailable")
        run = subprocess.run([sys.executable, "-B", str(verifier), "--validate", str(root)],
                             capture_output=True, timeout=60,
                             env={**os.environ, "PYTHONIOENCODING": "utf-8"})
        invalid_marker = str(root).encode("utf-8") + b" is invalid: "
        invalid_reported = any(
            line.partition(b" - ERROR - ")[2].startswith(invalid_marker)
            for line in run.stderr.splitlines()
        )
        if run.returncode == 0:
            result["bagit"] = "passed"
        elif run.returncode == 1 and invalid_reported:
            result["bagit"] = "failed"
        else:
            result["verifier_error"] = f"BagIt exited {run.returncode}"
    except (OSError, subprocess.TimeoutExpired) as error:
        result["verifier_error"] = str(error)
    if expected is not None:
        tag = root / "tagmanifest-sha256.txt"
        if tag.is_file():
            with tag.open("rb") as stream:
                actual = hashlib.file_digest(stream, "sha256").hexdigest()
            result["pin"] = "match" if actual == expected else "mismatch"
        else:
            result["pin"] = "missing_tag_manifest"
    try:
        result["requirements"], package, _ = requirements(root)
    except (OSError, ValueError, TypeError, KeyError, RecursionError) as error:
        result["requirements"] = {"status": "invalid", "error": str(error)}
        result["profile"] = "not_checked"
    else:
        try:
            check_profile(root, indexed(package["items"]))
        except (OSError, ValueError, TypeError, KeyError) as error:
            result["profile"] = "invalid"
            result["profile_error"] = str(error)
        else:
            result["profile"] = "checks_passed"
    return result


def exit_code(result):
    if result["bagit"] == "unavailable":
        return 3
    if (result["bagit"] != "passed" or result["pin"] not in ("match", "not_checked")
            or result["requirements"]["status"] == "invalid"
            or result["profile"] != "checks_passed"):
        return 2
    return 0 if result["requirements"]["status"] == "complete" else 1


@contextmanager
def staging_directory(destination, source=None):
    if os.name != "nt":
        raise ValueError("Directory publication currently requires Windows rename semantics")
    destination_ancestors = (*destination.parent.parents, destination.parent)
    for path in destination_ancestors:
        check_entry(path)
    if os.path.lexists(destination) or (
        source is not None and any(path.samefile(source) for path in destination_ancestors)
    ):
        raise ValueError("Destination must be new and outside the source bag")
    stage = Path(tempfile.mkdtemp(prefix=".evidencepack-stage-", dir=destination.parent))
    try:
        yield stage
    finally:
        if stage.exists():
            check_entry(stage)
            if stage.resolve().parent != destination.parent.resolve():
                raise ValueError("Staging directory moved outside its expected parent")
            shutil.rmtree(stage)


def publish(source, destination, verifier, expected):
    check_tree(source)
    with staging_directory(destination, source) as stage:
        shutil.copytree(source, stage, dirs_exist_ok=True)
        result = verify(stage, verifier, expected)
        result["published"] = exit_code(result) in (0, 1)
        if result["published"]:
            stage.rename(destination)
        return result


def create(spec_path, destination, verifier):
    for path in (*spec_path.parents, spec_path):
        check_entry(path)
    spec = load_metadata(spec_path)
    fields(spec, "version package_id export_id created_at items requirements", "prior_export_id")
    checklist = spec.pop("requirements")
    items = indexed(spec["items"])
    with staging_directory(destination) as stage:
        payload_manifest = {}
        total = 0
        for key, item in items.items():
            fields(item, "id role source original_filename source_note parents", "transformation")
            pattern_fields(item, "id", UUID)
            text_fields(item, "source")
            source = (spec_path.parent / item.pop("source")).absolute()
            for path in (*source.parents, source):
                check_entry(path)
            if not source.is_file():
                raise ValueError("Item source must be a regular file")
            relative = f"data/items/{key}/content.bin"
            payload = stage / relative
            payload.parent.mkdir(parents=True)
            shutil.copyfile(source, payload)
            with payload.open("rb") as stream:
                size = os.fstat(stream.fileno()).st_size
                digest = hashlib.file_digest(stream, "sha256").hexdigest()
            item.update(path=relative, size=size, sha256=digest)
            payload_manifest[relative] = digest
            total += size

        (stage / "metadata").mkdir()
        spec["format"] = "evidencepack"
        tags = {
            "bagit.txt": b"BagIt-Version: 1.0\nTag-File-Character-Encoding: UTF-8\n",
            "bag-info.txt": f"Payload-Oxum: {total}.{len(items)}\n".encode("ascii"),
            "manifest-sha256.txt": manifest_bytes(payload_manifest),
            "metadata/evidencepack.json": (json.dumps(spec, sort_keys=True) + "\n").encode("utf-8"),
            "metadata/requirements.json": (json.dumps(checklist, sort_keys=True) + "\n").encode("utf-8"),
        }
        for path, data in tags.items():
            (stage / path).write_bytes(data)
        tag_manifest = manifest_bytes({path: hashlib.sha256(data).hexdigest() for path, data in tags.items()})
        (stage / "tagmanifest-sha256.txt").write_bytes(tag_manifest)
        result = verify(stage, verifier, None)
        result["created"] = exit_code(result) in (0, 1)
        if result["created"]:
            stage.rename(destination)
            result["tagmanifest_sha256"] = hashlib.sha256(tag_manifest).hexdigest()
        return result


def manifest_bytes(digests):
    return "".join(f"{digest}  {path}\n" for path, digest in sorted(digests.items())).encode("ascii")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    inspector = commands.add_parser("inspect", help="Read package metadata and requirement gaps")
    inspector.add_argument("bag", type=Path)
    for command in ("verify", "publish"):
        sub = commands.add_parser(command)
        sub.add_argument("bag", type=Path)
        if command == "publish":
            sub.add_argument("destination", type=Path)
        sub.add_argument("--bagit-script", required=True, type=Path)
        sub.add_argument("--expected-tag-sha256")
    author = commands.add_parser("create")
    author.add_argument("spec", type=Path)
    author.add_argument("destination", type=Path)
    author.add_argument("--bagit-script", required=True, type=Path)
    args = parser.parse_args()
    digest = getattr(args, "expected_tag_sha256", None)
    if digest is not None and not re.fullmatch("[0-9a-f]{64}", digest):
        parser.error("Expected a lowercase SHA-256 digest")
    try:
        if args.command == "inspect":
            result = inspect(args.bag.absolute())
        elif args.command == "create":
            result = create(args.spec.absolute(), args.destination.absolute(), args.bagit_script.absolute())
        elif args.command == "verify":
            result = verify(args.bag.absolute(), args.bagit_script.absolute(), digest)
        else:
            result = publish(args.bag.absolute(), args.destination.absolute(),
                             args.bagit_script.absolute(), digest)
    except (OSError, ValueError, KeyError, TypeError, RecursionError) as error:
        print(json.dumps({"error": str(error)}))
        return 3
    print(json.dumps(result))
    if args.command == "inspect":
        return 1 if result["requirements"]["status"] == "incomplete" else 0
    return exit_code(result)


if __name__ == "__main__":
    sys.exit(main())
