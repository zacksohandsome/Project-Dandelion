"""Offline, value-redacting checks. Requires Python 3.12 and Git 2.36 for Git scans."""
import argparse
import collections
import hashlib
import json
import os
from pathlib import Path
import re
import struct
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
MAX_BYTES = 32 * 1024 * 1024
LFS_HEADER = b"version https://git-lfs.github.com/spec/v1"
LFS_POINTER = re.compile(re.escape(LFS_HEADER) + rb"\r?\noid sha256:([a-f0-9]{64})\r?\nsize (0|[1-9][0-9]{0,19})\r?\n?")
RULES = {
    "private-key": r"-----BEGIN (?:RSA |EC |OPENSSH |DSA |ENCRYPTED )?PRIVATE KEY-----",
    "github-token": r"\b(?:gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{40,})\b",
    "provider-token": r"\b(?:sk-(?:proj-|svcacct-)?[A-Za-z0-9_-]{24,}|xox[baprs]-[A-Za-z0-9-]{20,}|AIza[A-Za-z0-9_-]{30,}|AKIA[A-Z0-9]{16})\b",
    "jwt": r"\beyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\b",
    "credential-url": r"\b[a-z][a-z0-9+.-]{0,31}://[^\s/:@]{1,256}:[^\s/@]{1,1024}@",
    "assigned-secret": r'''(?i)["']?\b(?:api[_-]?key|access[_-]?token|refresh[_-]?token|client[_-]?secret|password|passwd|authorization|cookie|private[_-]?key)\b["']?\s*[:=]\s*["']([^"'\r\n]{8,})["']''',
    "query-secret": r"(?i)[?&](?:api[_-]?key|token|access_token|sig|password|secret)=[A-Za-z0-9%_+./=-]{8,}",
    "email-review": r"\b[A-Za-z0-9._%+-]{1,64}@[A-Za-z0-9.-]{1,253}\.[A-Za-z]{2,63}\b",
    "user-path-review": r"(?i)(?:[A-Z]:[\\/]+(?:Users|Documents and Settings)[\\/]+|/Users/|/home/)[^\s\\/<>\"'\[\]()|]+",
}
PATTERNS = {k: re.compile(v) for k, v in RULES.items()}
REQUIRED_TEXT = {
    "private-key": ("-----BEGIN ",),
    "github-token": ("ghp_", "gho_", "ghu_", "ghs_", "ghr_", "github_pat_"),
    "provider-token": ("sk-", "xox", "AIza", "AKIA"),
    "jwt": ("eyJ",),
    "credential-url": ("://",),
    "assigned-secret": ("'", '"'),
    "query-secret": ("?", "&"),
    "email-review": ("@",),
    "user-path-review": ("/", "\\"),
}
SKIP = {".git", "Library", "Temp", "obj", ".vs"}
SENSITIVE = re.compile(r"(?i)(?:^|/)(?:\.env(?:\..+)?|\.npmrc|\.pypirc|credentials(?:\..+)?|id_(?:rsa|ed25519|ecdsa)|[^/]+\.(?:p12|pfx|jks|keystore|key|pem))$")
PLACEHOLDER = re.compile(r"(?i)^(?:<[A-Z][A-Z0-9_ -]+>|\$\{[A-Z_][A-Z0-9_]*\}|\$env:[A-Z_][A-Z0-9_]*|YOUR_[A-Z_]+|REPLACE_ME|PLACEHOLDER|EXAMPLE|REDACTED|\*+)$")


UNITY_ANIMATION_FILENAME = re.compile(
    r"(?i)[a-z0-9_-]+@[a-z0-9_-]+\.(?:(?:fbx|controller)(?:\.meta)?|tak)"
)
FBX_SIGNATURE = b"Kaydara FBX Binary  \x00\x1a\x00"
FBX_REFERENCE_NODES = {
    (b"FBXHeaderExtension", b"SceneInfo", b"Properties70", b"P"): "fbx-document-url",
    (b"Takes", b"Take", b"FileName"): "fbx-take-filename",
}
ASSET_ORIGIN = re.compile(r"(?m)^AssetOrigin:[ \t]*\r?\n((?:[ \t]+[^\r\n]*\r?\n?)*)")
ORIGIN_ASSET_PATH = re.compile(r"(?m)^  assetPath: (Assets/[^:\r\n]*)(?:\r?\n    ([^:\r\n]+))?")


def is_animation_filename(match, end):
    return match.end() == end and UNITY_ANIMATION_FILENAME.fullmatch(match[0]) is not None


def unity_asset_origin_spans(text, filename):
    if not filename.lower().endswith(".meta"):
        return set()
    filename = filename[:-5]
    spans = set()
    for origin in ASSET_ORIGIN.finditer(text):
        for asset_path in ORIGIN_ASSET_PATH.finditer(text, origin.start(1), origin.end(1)):
            line = 2 if asset_path[2] else 1
            path = " ".join(value for value in asset_path.groups() if value)
            if path.rsplit("/", 1)[-1] == filename:
                spans.add((asset_path.end(line) - len(filename), asset_path.end(line)))
    return spans


def fbx_strings(data, start, end, count):
    strings = []
    for _ in range(count):
        if start + 5 > end or data[start:start + 1] != b"S":
            return ()
        size, = struct.unpack_from("<I", data, start + 1)
        start += 5
        if start + size > end:
            return ()
        strings.append((start, data[start:start + size]))
        start += size
    return strings if start == end else ()


def fbx_reference_regions(data, filename):
    if not data.startswith(FBX_SIGNATURE) or len(data) < 27 or not filename.lower().endswith(".fbx"):
        return []
    version, = struct.unpack_from("<I", data, len(FBX_SIGNATURE))
    node = struct.Struct("<QQQB" if version >= 7500 else "<IIIB")
    filename = filename.encode("utf-8", errors="surrogateescape")
    take_filename = filename[:-4] + b".tak"
    regions = []

    def visit(start, limit, parents):
        while start + node.size <= limit:
            end, count, size, name_size = node.unpack_from(data, start)
            if not end:
                return True
            name_start = start + node.size
            body = name_start + name_size
            body_end = body + size
            if not start < body <= body_end <= end <= limit:
                return False
            chain = parents + (data[name_start:body],)
            section = FBX_REFERENCE_NODES.get(chain)
            if section == "fbx-document-url" and count == 5:
                fields = fbx_strings(data, body, body_end, count)
                if fields and fields[0][1] in (b"DocumentUrl", b"SrcDocumentUrl"):
                    offset, value = fields[-1]
                    basename = value.replace(b"\\", b"/").rsplit(b"/", 1)[-1]
                    if basename == filename:
                        regions.append((offset + len(value) - len(filename), offset + len(value), section))
            elif section == "fbx-take-filename" and count == 1:
                fields = fbx_strings(data, body, body_end, count)
                if fields and fields[0][1] == take_filename:
                    offset, value = fields[0]
                    regions.append((offset, offset + len(value), section))
            elif any(key[:len(chain)] == chain for key in FBX_REFERENCE_NODES):
                if body_end < end and not visit(body_end, end, chain):
                    return False
            start = end
        return start == limit

    return regions if visit(27, len(data), ()) else []


def git(*args, stdin=None):
    result = subprocess.run(["git", "-c", f"safe.directory={ROOT.as_posix()}", *args],
                            cwd=ROOT, input=stdin, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if result.returncode:
        raise RuntimeError("Git operation failed; raw diagnostics suppressed")
    return result.stdout


def repository_matches_target():
    result = subprocess.run(["git", "-c", f"safe.directory={ROOT.as_posix()}",
                             "rev-parse", "--show-toplevel"], cwd=ROOT,
                            stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    return result.returncode == 0 and Path(os.fsdecode(result.stdout).strip()).resolve() == ROOT


class Scan:
    def __init__(self):
        self.findings = []
        self.gaps = []
        self.manual_reviews = []
        self.reviewed_findings = []
        self.counts = collections.Counter()
        self.blobs = None
        self.lfs_store = None

    def close(self):
        if self.blobs is not None:
            self.blobs.stdin.close()
            self.blobs.stdout.close()
            if self.blobs.wait():
                raise RuntimeError("Git blob reader failed")

    def blob(self, oid, path, scope):
        if self.blobs is None:
            self.blobs = subprocess.Popen(
                ["git", "-c", f"safe.directory={ROOT.as_posix()}", "cat-file", "--batch-command"],
                cwd=ROOT, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
            )
        self.blobs.stdin.write(b"info " + oid + b"\n")
        self.blobs.stdin.flush()
        fields = self.blobs.stdout.readline().split()
        if len(fields) != 3 or fields[0] != oid or fields[1] != b"blob":
            raise RuntimeError("Expected an available Git blob")
        size = int(fields[2])
        if size > MAX_BYTES:
            self.counts[scope] += 1
            self.gaps.append(dict(path=path, scope=scope, type="file-over-32MiB"))
            return
        self.blobs.stdin.write(b"contents " + oid + b"\n")
        self.blobs.stdin.flush()
        if self.blobs.stdout.readline().split() != fields:
            raise RuntimeError("Unexpected Git blob header")
        data = self.blobs.stdout.read(size)
        if len(data) != size or self.blobs.stdout.read(1) != b"\n":
            raise RuntimeError("Incomplete Git blob")
        self.content(data, path, scope)

    def file_path(self, path, scope):
        for kind, pattern in PATTERNS.items():
            if kind == "email-review" and path.startswith("Assets/"):
                start = path.rfind("/") + 1
                for match in pattern.finditer(path):
                    finding = dict(path="<redacted-sensitive-path>", scope=scope, line=0, type="path-" + kind)
                    if match.start() >= start and not path.lower().endswith(".tak") and is_animation_filename(match, len(path)):
                        self.reviewed_findings.append(dict(finding, section="unity-animation-filename"))
                    else:
                        self.findings.append(finding)
            elif pattern.search(path):
                self.findings.append(dict(path="<redacted-sensitive-path>", scope=scope, line=0, type="path-" + kind))
        if SENSITIVE.search(path):
            self.findings.append(dict(path=path, scope=scope, line=0, type="credential-file-review"))
            return False
        return True

    def content(self, data, path, scope):
        self.counts[scope] += 1
        if not self.file_path(path, scope):
            return
        if data.startswith(LFS_HEADER):
            match = LFS_POINTER.fullmatch(data)
            if not match:
                self.gaps.append(dict(path=path, scope=scope, type="invalid-lfs-pointer"))
                return
            oid = match[1].decode()
            if self.lfs_store is None:
                store = Path(os.fsdecode(git("rev-parse", "--git-path", "lfs/objects")).strip())
                self.lfs_store = store if store.is_absolute() else ROOT / store
            target = self.lfs_store / oid[:2] / oid[2:4] / oid
            if not target.is_file():
                self.gaps.append(dict(path=path, scope=scope, type="missing-local-lfs-object"))
                return
            if target.stat().st_size > MAX_BYTES:
                self.gaps.append(dict(path=path, scope=scope, type="lfs-payload-over-32MiB"))
                return
            data = target.read_bytes()
            if len(data) != int(match[2]) or hashlib.sha256(data).hexdigest() != oid:
                self.gaps.append(dict(path=path, scope=scope, type="lfs-integrity-failure"))
                return
            self.counts["lfs-payloads"] += 1
        if len(data) > MAX_BYTES:
            self.gaps.append(dict(path=path, scope=scope, type="file-over-32MiB"))
            return
        try:
            text = data.decode("utf-16") if data.startswith((b"\xff\xfe", b"\xfe\xff")) else data.decode("utf-8-sig")
            binary = "\0" in text
        except UnicodeError:
            # Inspect readable strings in every payload; content review is reported separately.
            # Replacement preserves byte boundaries instead of joining fragments across bad bytes.
            text = data.decode("utf-8", errors="replace")
            binary = True
        if binary:
            self.manual_reviews.append(dict(path=path, scope=scope, type="binary-content-manual-review"))
            self.counts["binary-text-scans"] += 1
        asset_filename = path.rsplit("/", 1)[-1] if path.startswith("Assets/") else ""
        fbx_regions = fbx_reference_regions(data, asset_filename) if data.startswith(FBX_SIGNATURE) and "@" in text else []
        origin_spans = unity_asset_origin_spans(text, asset_filename) if not binary and "@" in text else set()
        offset_text = data.decode("utf-8", errors="surrogateescape") if fbx_regions else None
        # Text is scanned regardless of extension, including Shader Graph and future formats.
        for kind, pattern in PATTERNS.items():
            # Each rule requires at least one of these literal strings.
            if not any(marker in text for marker in REQUIRED_TEXT[kind]):
                continue
            searchable = offset_text if kind == "email-review" and offset_text is not None else text
            previous_end = 0
            byte_end = 0
            for match in pattern.finditer(searchable):
                if kind == "assigned-secret" and PLACEHOLDER.fullmatch(match[1]):
                    continue
                finding = dict(path=path, scope=scope, line=0 if binary else text.count("\n", 0, match.start()) + 1, type=kind)
                if kind == "email-review" and offset_text is not None:
                    offset = byte_end + len(offset_text[previous_end:match.start()].encode("utf-8", errors="surrogateescape"))
                    previous_end = match.end()
                    byte_end = offset + len(match[0])
                    fbx_section = next((label for start, stop, label in fbx_regions
                                        if start <= offset and byte_end == stop), None)
                    if fbx_section and is_animation_filename(match, match.end()):
                        self.reviewed_findings.append(dict(finding, offset=offset, section=fbx_section))
                        continue
                if kind == "email-review" and any(start <= match.start() and is_animation_filename(match, end)
                                                  for start, end in origin_spans):
                    self.reviewed_findings.append(dict(finding, section="unity-asset-origin-path"))
                    continue
                self.findings.append(finding)

    def worktree(self):
        def record_walk_error(error):
            path = Path(error.filename).relative_to(ROOT).as_posix()
            self.gaps.append(dict(path=path, scope="worktree", type="unreadable-directory"))

        for folder, dirs, files in os.walk(ROOT, onerror=record_walk_error, followlinks=False):
            for name in list(dirs):
                p = Path(folder) / name
                if p.is_symlink() or p.is_junction():
                    dirs.remove(name)
                    self.gaps.append(dict(path=p.relative_to(ROOT).as_posix(), scope="worktree", type="link-not-followed"))
                elif name in SKIP:
                    dirs.remove(name)
                    self.gaps.append(dict(path=p.relative_to(ROOT).as_posix(), scope="worktree", type="excluded-generated-or-git-directory"))
            for name in files:
                p = Path(folder) / name
                path = p.relative_to(ROOT).as_posix()
                if p.is_symlink():
                    self.gaps.append(dict(path=path, scope="worktree", type="link-not-followed"))
                    continue
                try:
                    if p.stat().st_size > MAX_BYTES:
                        self.gaps.append(dict(path=path, scope="worktree", type="file-over-32MiB"))
                    else:
                        self.content(p.read_bytes(), path, "worktree")
                except OSError:
                    self.gaps.append(dict(path=path, scope="worktree", type="unreadable-file"))

    def index(self):
        entries = git("ls-files", "--stage", "-z").split(b"\0")
        for entry in filter(None, entries):
            meta, path = entry.split(b"\t", 1)
            mode, oid, stage = meta.split()
            path = path.decode("utf-8", "surrogateescape")
            if stage != b"0" or mode in (b"120000", b"160000"):
                self.gaps.append(dict(path=path, scope="index", type="unmerged-link-or-submodule"))
            else:
                self.blob(oid, path, "index")

    def staged(self):
        changes = git("diff", "--cached", "--raw", "--no-abbrev", "--no-renames",
                      "--no-ext-diff", "--ignore-submodules=none", "--ita-invisible-in-index",
                      "-z", "--").split(b"\0")
        if changes[-1] or len(changes) % 2 != 1:
            raise RuntimeError("Malformed staged changes")
        for meta, raw_path in zip(changes[0:-1:2], changes[1:-1:2], strict=True):
            _, mode, _, oid, status = meta.split()
            path = raw_path.decode("utf-8", "surrogateescape")
            if status == b"D":
                self.counts["staged-deletions"] += 1
                self.file_path(path, "staged")
            elif status in (b"A", b"M", b"T") and mode in (b"100644", b"100755"):
                self.blob(oid, path, "staged")
            else:
                self.gaps.append(dict(path=path, scope="staged", type="unmerged-link-or-submodule"))

    def connection_settings(self):
        # Restrict fields before reading; never print remote URLs or header values.
        result = subprocess.run(["git", "-c", f"safe.directory={ROOT.as_posix()}",
                                 "config", "--local", "--get-regexp",
                                 r"^(remote\..*\.(url|pushurl)|http\..*extraheader)$"],
                                cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        if result.returncode not in (0, 1):
            raise RuntimeError("Could not check local Git connection settings")
        for number, row in enumerate(result.stdout.splitlines(), 1):
            key, _, value = row.partition(b" ")
            location = f"git-connection-field-{number}.txt"
            self.content(value, location, "git-connection-settings")
            if b"extraheader" in key.lower() and value.strip():
                self.findings.append(dict(path=location, scope="git-connection-settings", line=1, type="authorization-header-review"))

    def tree_entries(self, treeish):
        for entry in filter(None, git("ls-tree", "-r", "-z", treeish).split(b"\0")):
            meta, path = entry.split(b"\t", 1)
            mode, kind, oid = meta.split()
            yield mode, kind, oid, path

    def tree(self, treeish, scope, seen):
        for mode, kind, oid, path in self.tree_entries(treeish):
            key = (mode, kind, oid, path)
            if key in seen:
                continue
            seen.add(key)
            path = path.decode("utf-8", "surrogateescape")
            if kind != b"blob" or mode == b"120000":
                self.gaps.append(dict(path=path, scope=scope, type="link-or-submodule"))
            else:
                self.blob(oid, path, scope)

    def history(self, revisions):
        seen = set()
        if "--all" in revisions:
            for row in git("for-each-ref", "--format=%(objecttype) %(objectname)").splitlines():
                kind, oid = row.split()
                if kind == b"tree":
                    self.tree(oid.decode(), "ref-tree/" + oid.decode(), seen)
                    self.counts["ref-trees"] += 1
                elif kind != b"commit":
                    self.gaps.append(dict(path="<non-commit-ref>", scope="history/" + oid.decode(), type="non-commit-ref-needs-review"))
        for revision in revisions:
            if revision.startswith("--") or revision.startswith("^"):
                continue
            # The fallback scanner does not claim coverage of tag messages or non-commit refs.
            kind = git("cat-file", "-t", revision).strip()
            if kind != b"commit":
                self.gaps.append(dict(path="<outgoing-ref>", scope="push", type="non-commit-ref-needs-review"))
                return
        commits = git("rev-list", *revisions).decode().splitlines()
        for commit in commits:
            # Commit messages are scanned locally; only the commit ID is a location.
            self.content(git("show", "-s", "--format=%B", commit), f"commit/{commit}.txt", "messages")
            self.tree(commit, f"history/{commit}", seen)
        self.counts["commits"] += len(commits)

    def push(self, updates):
        for line in updates:
            if not line.strip():
                continue
            fields = line.split()
            if len(fields) != 4 or not all(re.fullmatch(r"(?:[0-9a-f]{40}|[0-9a-f]{64})", fields[i]) for i in (1, 3)):
                raise RuntimeError("Invalid pre-push input")
            _, local, _, remote = fields
            if len(local) != len(remote):
                raise RuntimeError("Mixed object ID formats")
            if set(local) == {"0"}:
                continue
            if set(remote) == {"0"} or git("rev-parse", "--is-shallow-repository").strip() != b"false":
                self.gaps.append(dict(path="<outgoing-ref>", scope="push", type="unverified-remote-baseline"))
                continue
            try:
                remote_kind = git("cat-file", "-t", remote).strip()
            except RuntimeError:
                self.gaps.append(dict(path="<outgoing-ref>", scope="push", type="unverified-remote-baseline"))
                continue
            if remote_kind != b"commit" or git("cat-file", "-t", local).strip() != b"commit":
                self.gaps.append(dict(path="<outgoing-ref>", scope="push", type="non-commit-ref-needs-review"))
                continue
            # Only entries identical at this advertised tip are already in the destination tree.
            seen = set(self.tree_entries(remote))
            for commit in git("rev-list", local, "^" + remote).decode().splitlines():
                self.counts["commits"] += 1
                self.content(git("show", "-s", "--format=%B", commit), f"commit/{commit}.txt", "messages")
                self.tree(commit, "outgoing/" + commit, seen)


def main():
    global ROOT
    if sys.version_info < (3, 12):
        raise RuntimeError("Python 3.12 is required")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", help="Explicit Unity project root; defaults to deployed Tools/Security location")
    parser.add_argument("--mode", choices=["worktree", "staged", "history", "all", "push", "message"], default="all")
    parser.add_argument("--message-file")
    args = parser.parse_args()
    if args.root:
        ROOT = Path(args.root).resolve()
    elif Path(__file__).parent.name != "Security" or Path(__file__).parent.parent.name != "Tools":
        raise RuntimeError("Bundled scanner requires explicit --root; implicit root is only for deployed Tools/Security")
    if not ROOT.is_dir():
        raise RuntimeError("Target does not exist")
    os.environ["GIT_NO_REPLACE_OBJECTS"] = "1"
    # A partial clone must report missing objects without fetching them.
    os.environ["GIT_ALLOW_PROTOCOL"] = ""
    repository = repository_matches_target()
    if args.mode in ("all", "staged", "history", "push") and not repository:
        raise RuntimeError("Git root must exactly match target; use worktree mode for non-repositories")
    scan = Scan()
    try:
        scan_requested_scope(scan, args, repository)
    finally:
        scan.close()
    blocking_gaps = [g for g in scan.gaps if g["type"] != "excluded-generated-or-git-directory"]
    for item in scan.findings + scan.gaps + scan.manual_reviews + scan.reviewed_findings:
        if any(pattern.search(item["path"]) for pattern in PATTERNS.values()):
            item["path"] = "<redacted-sensitive-path>"
    print(json.dumps(dict(mode=args.mode, counts=scan.counts, findings=scan.findings,
                          gaps=scan.gaps, manual_reviews=scan.manual_reviews,
                          reviewed_findings=scan.reviewed_findings,
                          passed=not scan.findings and not blocking_gaps), ensure_ascii=True, indent=2))
    return 1 if scan.findings or blocking_gaps else 0


def scan_requested_scope(scan, args, repository):
    if args.mode in ("worktree", "all"):
        scan.worktree()
        if repository:
            scan.connection_settings()
        else:
            scan.counts["git-not-applicable"] += 1
    if args.mode == "staged":
        scan.staged()
    if args.mode == "all":
        scan.index()
    if args.mode in ("history", "all"):
        scan.history(["--all"])
    if args.mode == "message":
        scan.content(Path(args.message_file).read_bytes(), "proposed-commit-message.txt", "message")
    if args.mode == "push":
        scan.push(sys.stdin)


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception:
        print('{"passed":false,"error":"Scan incomplete; raw exception suppressed"}')
        sys.exit(2)
