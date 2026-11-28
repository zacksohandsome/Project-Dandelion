"""Synthetic tests only; no real credentials or network access."""
import importlib.util
import json
import os
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

spec = importlib.util.spec_from_file_location("scanner", Path(__file__).with_name("check_secrets.py"))
scanner = importlib.util.module_from_spec(spec)
spec.loader.exec_module(scanner)


def synthetic_assignment():
    # Build synthetic matching content in memory rather than storing token-shaped fixtures.
    return b"pass" + b"word" + b' = "' + b"fake-pass-for-test" + b'"'


def synthetic_fbx(filename, take, extra=b"", version=7400):
    fmt = "<QQQB" if version >= 7500 else "<IIIB"
    header_size = struct.calcsize(fmt)
    null_record = bytes(header_size)

    def node(start, name, values=(), children=()):
        props = b"".join(b"S" + struct.pack("<I", len(value)) + value for value in values)
        end = start + header_size + len(name) + len(props)
        contents = bytearray()
        for child in children:
            data = node(end + len(contents), *child)
            contents.extend(data)
        if children:
            contents.extend(null_record)
        return struct.pack(fmt, end + len(contents), len(values), len(props), len(name)) + name + props + contents

    head = b"Kaydara FBX Binary  \x00\x1a\x00" + struct.pack("<I", version)
    document = (b"P", (b"DocumentUrl", b"KString", b"Url", b"", filename))
    header = node(len(head), b"FBXHeaderExtension", (), (
        (b"SceneInfo", (), ((b"Properties70", (), (document,)),)),
    ))
    takes = node(len(head) + len(header), b"Takes", (), (
        (b"Take", (b"Idle",), ((b"FileName", (take,)),)),
    ))
    return head + header + takes + null_record + extra


class SecurityTests(unittest.TestCase):
    def scan(self, data, path="synthetic.txt"):
        result = scanner.Scan()
        result.content(data, path, "test")
        return result

    def test_detects_token_without_returning_value(self):
        value = "ghp_" + "SYNTHETIC" * 5
        result = self.scan(value.encode())
        self.assertEqual(result.findings[0]["type"], "github-token")
        self.assertNotIn(value, str(result.findings))

    def test_placeholder_and_clean_text(self):
        self.assertFalse(self.scan(b'api_key = "<API_KEY_PLACEHOLDER>"').findings)
        self.assertFalse(self.scan(b"normal project text").findings)

    def test_assigned_password(self):
        self.assertEqual(self.scan(synthetic_assignment()).findings[0]["type"], "assigned-secret")

    def test_private_key(self):
        value = b"-----BEGIN " + b"PRIVATE KEY-----"
        self.assertEqual(self.scan(value).findings[0]["type"], "private-key")

    def test_binary_requires_manual_review_but_is_still_scanned(self):
        result = self.scan(b"\xff\x00binary", "synthetic.png")
        self.assertFalse(result.gaps)
        self.assertEqual(result.manual_reviews[0]["type"], "binary-content-manual-review")
        self.assertEqual(result.counts["binary-text-scans"], 1)
        result = self.scan(b"\xff\x00" + synthetic_assignment() + b"\xfe", "synthetic.png")
        self.assertEqual(result.findings[0]["type"], "assigned-secret")
        self.assertEqual(result.findings[0]["line"], 0)
        self.assertNotIn("fake-pass-for-test", str(result.findings))

    def test_null_containing_utf8_binary_is_scanned(self):
        result = self.scan(b"\x00" + synthetic_assignment() + b"\x00", "synthetic.ttf")
        self.assertTrue(result.manual_reviews)
        self.assertTrue(result.findings)

    def test_fbx_reviews_matching_filename_and_structured_references(self):
        filename = b"Dummy" + b"@" + b"Idle.fbx"
        take = filename.removesuffix(b".fbx") + b".tak"
        asset = "Assets/" + filename.decode()
        for version in (7400, 7500):
            with self.subTest(version=version):
                result = self.scan(synthetic_fbx(b"D:/Models/" + filename, take, version=version), asset)
                self.assertFalse(result.findings)
                self.assertEqual(len(result.reviewed_findings), 3)
                self.assertEqual(len(result.manual_reviews), 1)

    def test_fbx_does_not_review_unrelated_values_or_credentials(self):
        filename = b"Dummy" + b"@" + b"Idle.fbx"
        contact = b"person" + b"@" + b"example.invalid"
        data = synthetic_fbx(b"D:/Models/" + contact + b".fbx", contact + b".tak",
                             b"\0" + filename + b"\0" + synthetic_assignment())
        result = self.scan(data, "Assets/" + filename.decode())
        self.assertEqual([item["type"] for item in result.findings],
                         ["assigned-secret", "email-review", "email-review", "email-review"])
        fake = self.scan(b"unstructured\0" + filename, "Assets/" + filename.decode())
        self.assertEqual([item["type"] for item in fake.findings], ["email-review"])
        self.assertTrue(self.scan(b"", "Assets/" + contact.decode() + ".fbx").findings)

    def test_unity_meta_reviews_matching_asset_origin_path_only(self):
        filename = b"Dummy" + b"@" + b"Idle.controller"
        contact = b"person" + b"@" + b"example.invalid"
        path = "Assets/" + filename.decode() + ".meta"
        origin = b"fileFormatVersion: 2\nAssetOrigin:\n  assetPath: Assets/Demo\n    Controllers/" + filename + b"\n"
        plain = origin.replace(b"\n    Controllers/", b" Controllers/")
        self.assertFalse(self.scan(origin, path).findings)
        self.assertFalse(self.scan(plain, path).findings)
        result = self.scan(origin + b"userData: " + contact + b"\n", path)
        self.assertEqual([item["type"] for item in result.findings], ["email-review"])
        self.assertTrue(self.scan(origin.replace(b"AssetOrigin:", b"Other:"), path).findings)
        self.assertTrue(self.scan(origin, "Assets/Other.controller.meta").findings)

    def test_unknown_text_extensions_are_scanned_without_allowlist(self):
        self.assertFalse(self.scan(b"unknown", "synthetic.unknown").gaps)
        result = self.scan(synthetic_assignment(), "synthetic.shadergraph")
        self.assertEqual(result.findings[0]["type"], "assigned-secret")
        self.assertFalse(result.manual_reviews)

    def test_replacement_does_not_join_token_fragments(self):
        prefix = b"ghp_" + b"SYNTHETIC" * 2
        suffix = b"SYNTHETIC" * 3
        self.assertFalse(self.scan(prefix + b"\xff" + suffix, "synthetic.png").findings)

    def test_oversized_payload_still_blocks(self):
        self.assertEqual(self.scan(b"x" * (scanner.MAX_BYTES + 1)).gaps[0]["type"], "file-over-32MiB")

    def test_binary_above_previous_size_limit_is_scanned(self):
        data = b"\x00" * (16 * 1024 * 1024) + synthetic_assignment()
        result = self.scan(data, "large-texture.tga")
        self.assertFalse(result.gaps)
        self.assertEqual(result.findings[0]["type"], "assigned-secret")
        self.assertEqual(len(result.manual_reviews), 1)

    def test_binary_lfs_payload_is_verified_scanned_and_reported(self):
        import hashlib
        data = b"\xff\x00" + synthetic_assignment()
        oid = hashlib.sha256(data).hexdigest()
        pointer = ("version https://git-lfs.github.com/spec/v1\noid sha256:" + oid + "\nsize " + str(len(data)) + "\n").encode()
        with tempfile.TemporaryDirectory() as folder, patch.object(scanner, "ROOT", Path(folder)):
            target = Path(folder) / ".git/lfs/objects" / oid[:2] / oid[2:4] / oid
            target.parent.mkdir(parents=True)
            target.write_bytes(data)
            with patch.object(scanner, "git", return_value=b".git/lfs/objects\n"):
                result = self.scan(pointer, "synthetic.png")
                self.assertTrue(result.findings)
                self.assertTrue(result.manual_reviews)
                self.assertEqual(result.counts["lfs-payloads"], 1)
                wrong_size = pointer.replace(
                    b"size " + str(len(data)).encode(),
                    b"size " + str(len(data) + 1).encode(),
                )
                self.assertEqual(self.scan(wrong_size).gaps[0]["type"], "lfs-integrity-failure")
                self.assertEqual(
                    self.scan(pointer + b"extra data\n").gaps[0]["type"],
                    "invalid-lfs-pointer",
                )
                target.write_bytes(b"different synthetic data")
                self.assertEqual(self.scan(pointer).gaps[0]["type"], "lfs-integrity-failure")

    def test_utf16(self):
        self.assertTrue(self.scan(synthetic_assignment().decode().encode("utf-16")).findings)

    def test_sensitive_filename(self):
        self.assertEqual(self.scan(b"", ".env").findings[0]["type"], "credential-file-review")

    def test_sensitive_path_redacted(self):
        path = "ghp_" + "SYNTHETIC" * 5 + ".txt"
        result = self.scan(b"clean", path)
        self.assertEqual(result.findings[0]["path"], "<redacted-sensitive-path>")

    def test_missing_lfs_payload_blocks(self):
        with tempfile.TemporaryDirectory() as folder, patch.object(scanner, "ROOT", Path(folder)):
            pointer = b"version https://git-lfs.github.com/spec/v1\noid sha256:" + b"0" * 64 + b"\nsize 12\n"
            with patch.object(scanner, "git", return_value=b".git/lfs/objects\n"):
                self.assertEqual(self.scan(pointer).gaps[0]["type"], "missing-local-lfs-object")

    def test_history_scans_deleted_versions_and_messages(self):
        first, second = "1" * 40, "2" * 40
        blob = "3" * 40
        def fake_git(*args):
            if args[0] == "for-each-ref":
                return b""
            if args[0] == "rev-list":
                return (second + "\n" + first + "\n").encode()
            if args[0] == "show":
                return b"synthetic message"
            if args[0] == "ls-tree":
                return b"" if args[-1] == second else ("100644 blob " + blob + "\tdeleted.txt\0").encode()
            raise AssertionError("Unexpected operation")
        with patch.object(scanner, "git", fake_git):
            result = scanner.Scan()
            with patch.object(result, "blob", side_effect=lambda oid, path, scope:
                              result.content(synthetic_assignment(), path, scope)):
                result.history(["--all"])
            self.assertEqual(result.counts["messages"], 2)
            self.assertEqual(result.findings[0]["path"], "deleted.txt")

    def test_annotated_tags_are_not_silently_accepted(self):
        with patch.object(scanner, "git", return_value=b"tag\n"):
            result = scanner.Scan()
            result.history(["1" * 40])
            self.assertEqual(result.gaps[0]["type"], "non-commit-ref-needs-review")

    def test_tree_refs_are_scanned(self):
        oid = "4" * 40
        def fake_git(*args):
            if args[0] == "for-each-ref":
                return ("tree " + oid + "\n").encode()
            if args[0] == "rev-list":
                return b""
            if args[0] == "ls-tree":
                return ("100644 blob " + "5" * 40 + "\tsnapshot.txt\0").encode()
            raise AssertionError("Unexpected operation")
        with patch.object(scanner, "git", fake_git):
            result = scanner.Scan()
            with patch.object(result, "blob", side_effect=lambda oid, path, scope:
                              result.content(synthetic_assignment(), path, scope)):
                result.history(["--all"])
            self.assertEqual(result.findings[0]["path"], "snapshot.txt")


class GitScopeTests(unittest.TestCase):
    def setUp(self):
        location = self.enterContext(tempfile.TemporaryDirectory())
        self.root = Path(location)
        address = "fixture" + "@" + "example.invalid"
        self.env = os.environ | {
            "GIT_CONFIG_NOSYSTEM": "1",
            "GIT_CONFIG_GLOBAL": os.devnull,
            "GIT_AUTHOR_NAME": "Synthetic fixture",
            "GIT_AUTHOR_EMAIL": address,
            "GIT_COMMITTER_NAME": "Synthetic fixture",
            "GIT_COMMITTER_EMAIL": address,
        }
        self.git("-c", "init.templateDir=", "init", "-q")
        (self.root / "baseline.txt").write_bytes(synthetic_assignment())
        self.git("add", "baseline.txt")
        self.git("commit", "-qm", "Baseline")
        self.baseline = self.git("rev-parse", "HEAD").decode().strip()

    def git(self, *args):
        return subprocess.check_output(["git", *args], cwd=self.root, env=self.env, stderr=subprocess.PIPE)

    def report(self, mode, stdin=None):
        result = subprocess.run(
            [sys.executable, str(Path(scanner.__file__).resolve()), "--root", str(self.root), "--mode", mode],
            input=stdin, capture_output=True, env=self.env,
        )
        return result.returncode, json.loads(result.stdout)

    def update(self, old):
        tip = self.git("rev-parse", "HEAD").decode().strip()
        return f"refs/heads/main {tip} refs/heads/main {old}\n".encode()

    def test_staged_uses_index_and_skips_untouched_baseline(self):
        asset = self.root / "new.shadergraph"
        asset.write_bytes(b"clean indexed content")
        self.git("add", "new.shadergraph")
        asset.write_bytes(synthetic_assignment())
        code, report = self.report("staged")
        self.assertEqual(code, 0)
        self.assertEqual(report["counts"]["staged"], 1)
        self.assertEqual(self.report("all")[0], 1)
        self.git("add", "new.shadergraph")
        code, report = self.report("staged")
        self.assertEqual(code, 1)
        self.assertEqual({entry["path"] for entry in report["findings"]}, {"new.shadergraph"})

    def test_staged_checks_renamed_path_and_deleted_path(self):
        asset = self.root / "clean.txt"
        asset.write_bytes(b"ordinary text")
        self.git("add", "clean.txt")
        self.git("commit", "-qm", "Tracked fixture")
        self.git("mv", "clean.txt", ".env")
        code, report = self.report("staged")
        self.assertEqual(code, 1)
        self.assertEqual(report["findings"][0]["type"], "credential-file-review")
        self.assertEqual(report["counts"]["staged-deletions"], 1)

    def test_push_checks_intermediate_content_and_message(self):
        asset = self.root / "clean.txt"
        asset.write_bytes(b"ordinary text")
        self.git("add", "clean.txt")
        self.git("commit", "-qm", "Clean outgoing commit")
        code, report = self.report("push", self.update(self.baseline))
        self.assertEqual(code, 0)
        self.assertEqual(report["counts"]["commits"], 1)
        leak = self.root / "temporary.bin"
        leak.write_bytes(b"\0" + synthetic_assignment())
        self.git("add", "temporary.bin")
        self.git("commit", "-qm", synthetic_assignment().decode())
        self.git("rm", "-q", "temporary.bin")
        self.git("commit", "-qm", "Delete fixture")
        code, report = self.report("push", self.update(self.baseline))
        self.assertEqual(code, 1)
        self.assertEqual(report["counts"]["commits"], 3)
        self.assertEqual({entry["scope"].split("/")[0] for entry in report["findings"]}, {"outgoing", "messages"})

    def test_push_blocks_when_baseline_is_unavailable(self):
        for old in ("0" * len(self.baseline), "1" * len(self.baseline)):
            with self.subTest(old=old):
                code, report = self.report("push", self.update(old))
                self.assertEqual(code, 1)
                self.assertEqual(report["gaps"][0]["type"], "unverified-remote-baseline")


if __name__ == "__main__":
    unittest.main()
