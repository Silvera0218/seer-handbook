"""Transfer verified pet asset shards in small, parallel Git packs.

Each temporary transport branch contains only content destined for pet-originals.
Its tip becomes a parent of the archival merge before the transport ref is removed.
The final index and normal downloads refer only to immutable archive commits.
Requires Git HTTPS credentials and GH_TOKEN for the Git Data API.
"""

import argparse
import concurrent.futures
import hashlib
import os
from pathlib import Path
import subprocess
import tempfile
import threading
import time
import urllib.error

import sync_pet_originals as pet


LIMIT = 72 * 1024 * 1024
merge_lock = threading.Lock()


def git_output(repo, *args, **kwargs):
    return pet.git(repo, *args, capture_output=True, **kwargs).stdout.decode().strip()


def optional_ref(branch):
    try:
        return pet.git_api("git/ref/heads/" + branch)["object"]["sha"]
    except urllib.error.HTTPError as err:
        if err.code != 404:
            raise
        return None


def tree_items(sha):
    if not sha:
        return {}
    result = pet.git_api("git/trees/" + sha)
    if result["truncated"]:
        raise ValueError("Incomplete Git tree")
    return {entry["path"]: entry for entry in result["tree"]}


def subtree(sha, *parts):
    for part in parts:
        sha = tree_items(sha).get(part, {}).get("sha")
    return sha


def merge_paths(base, changes):
    entries = [{k: v for k, v in row.items() if k in ("path", "sha", "type", "mode")} for row in changes]
    if not entries:
        return base
    return pet.git_api("git/trees", {"base_tree": base, "tree": entries})["sha"]


def archive_transfer(part, branch, stage_tip, expected):
    """Union immutable image files while preserving receipts completed by other workers."""
    prefix = f"parts/{part:02d}"
    with merge_lock:
        if optional_ref(branch) != stage_tip:
            raise ValueError("Temporary branch changed during transfer")
        stage_root = pet.git_api("git/commits/" + stage_tip)["tree"]["sha"]
        stage_part = subtree(stage_root, *prefix.split("/"))
        staged = tree_items(stage_part)
        if not all(k in staged for k in expected):
            raise ValueError("Unfinished upload: " + prefix)
        staged_objects = tree_items(staged["originals"]["sha"])
        for attempt in range(16):
            head = optional_ref(pet.BRANCH)
            head_root = pet.git_api("git/commits/" + head)["tree"]["sha"]
            head_part = subtree(head_root, *prefix.split("/"))
            current = tree_items(head_part)
            current_objects = tree_items(current.get("originals", {}).get("sha"))
            extras = [v for k, v in current_objects.items() if k not in staged_objects]
            if any(
                staged_objects[k]["sha"] != v["sha"]
                for k, v in current_objects.items()
                if k in staged_objects
            ):
                raise ValueError("Published content-addressed paths disagree")
            objects = merge_paths(staged["originals"]["sha"], extras)
            additions = [
                v
                for k, v in current.items()
                if k not in expected and k != "originals" and staged.get(k, {}).get("sha") != v["sha"]
            ]
            if objects != staged["originals"]["sha"]:
                additions.append(dict(staged["originals"], sha=objects))
            final_part = merge_paths(stage_part, additions)
            tree = merge_paths(
                head_root, [{"path": prefix, "mode": "040000", "type": "tree", "sha": final_part}]
            )
            commit = pet.git_api(
                "git/commits",
                {
                    "message": f"Archive verified original pet artwork shard {part:02d}",
                    "parents": [head, stage_tip],
                    "tree": tree,
                },
            )["sha"]
            try:
                pet.git_api("git/refs/heads/" + pet.BRANCH, {"sha": commit, "force": False}, "PATCH")
                break
            except urllib.error.HTTPError as exc:
                if exc.code not in (409, 422) or attempt == 15:
                    raise
                time.sleep(2 + attempt)
        parents = pet.git_api("git/commits/" + commit)["parents"]
        if stage_tip not in [p["sha"] for p in parents] or optional_ref(branch) != stage_tip:
            raise ValueError("The transfer branch has not been preserved in the archive")
        try:
            pet.git_api("git/refs/heads/" + branch, method="DELETE")
        except ValueError:
            if optional_ref(branch) is not None:
                raise
        print("Archived shard", part, commit, flush=True)


def publish(part, stage, plan_hash):
    prefix = f"parts/{part:02d}"
    folder = stage / prefix
    expected = ["core.json.gz", "cards.json.gz", "game.json.gz", "web.json.gz"]
    for _ in range(90):
        if all((folder / f).is_file() for f in expected):
            break
        time.sleep(3)
    else:
        raise ValueError("Missing staged receipt in " + prefix)
    names = sorted(p for p in folder.rglob("*") if p.is_file())
    if any(p.name not in expected and p.parent.name != "originals" for p in names):
        raise ValueError("Unexpected staging file")
    branch = f"pet-art-transfer-{plan_hash[:10]}-{part:02d}"
    temporary = stage.parent / "git-transfer"
    temporary.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=temporary) as temp:
        repo = Path(temp)
        pet.git(repo, "init", "-q")
        pet.git(repo, "remote", "add", "origin", pet.repository_url(pet.REPO))
        pet.git(repo, "config", "remote.origin.promisor", "true")
        pet.git(repo, "config", "remote.origin.partialclonefilter", "blob:none")
        pet.git(repo, "config", "user.name", "SeerHandbook artwork sync")
        pet.git(repo, "config", "user.email", "Silvera0218@users.noreply.github.com")
        stage_tip = optional_ref(branch)
        base = stage_tip or optional_ref(pet.BRANCH)
        pet.git(repo, "fetch", "-q", "--filter=blob:none", "--depth=1", "--no-tags", "origin", base)
        pet.git(repo, "read-tree", base)
        present = {}
        for line in git_output(repo, "ls-tree", "-r", base, "--", prefix).splitlines():
            attr, path = line.split("\t", 1)
            present[path] = attr.split()[-1]
        # Existing content-addressed objects are already pinned by the remote tree.
        # Only new objects and the four small metadata files need local Git objects.
        names = [
            p
            for p in names
            if p.parent.name != "originals" or present.get(p.relative_to(stage).as_posix()) != p.stem
        ]
        paths = ("\n".join(p.resolve().as_posix() for p in names) + "\n").encode()
        hashes = git_output(
            repo, "hash-object", "-w", "--no-filters", "--stdin-paths", input=paths
        ).splitlines()
        if len(names) != len(hashes):
            raise ValueError("Git did not return every staged SHA")
        queue = []
        size = 0
        chunks = []
        for p, sha in zip(names, hashes):
            path = p.relative_to(stage).as_posix()
            if p.parent.name == "originals" and p.stem != sha:
                raise ValueError("A staged original no longer matches its file name")
            if present.get(path) == sha:
                continue
            if queue and size + p.stat().st_size > LIMIT:
                chunks.append(queue)
                queue = []
                size = 0
            queue.append("100644 " + sha + "\t" + path)
            size += p.stat().st_size
        if queue:
            chunks.append(queue)
        if chunks and stage_tip is None:
            # Advertise this exact base before packing. A shallow client otherwise tries
            # to materialize unrelated historical blobs when another worker advances the archive.
            try:
                pet.git_api("git/refs", {"ref": "refs/heads/" + branch, "sha": base})
            except urllib.error.HTTPError as err:
                if err.code != 422 or optional_ref(branch) != base:
                    raise
        for n, chunk in enumerate(chunks, 1):
            pet.git(repo, "update-index", "--index-info", input=("\n".join(chunk) + "\n").encode())
            tree = git_output(repo, "write-tree", "--missing-ok")
            commit = git_output(
                repo, "commit-tree", tree, "-p", base, "-m", f"Transfer pet art {part:02d} packet {n}"
            )
            for attempt in range(4):
                r = subprocess.run(
                    [
                        "git",
                        "-C",
                        str(repo),
                        "-c",
                        "pack.window=0",
                        "-c",
                        "pack.threads=2",
                        "push",
                        "origin",
                        commit + ":refs/heads/" + branch,
                    ],
                    capture_output=True,
                )
                if r.returncode == 0 or optional_ref(branch) == commit:
                    break
                if attempt == 3:
                    raise RuntimeError(r.stderr.decode(errors="replace")[-900:])
                time.sleep(3 + 3 * attempt)
            base = stage_tip = commit
            print("Part", part, "packet", n, "/", len(chunks), flush=True)
        if stage_tip is None:
            print("Part", part, "already archived", flush=True)
            return
    archive_transfer(part, branch, stage_tip, expected)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--work", type=Path, default=pet.WORK)
    parser.add_argument("--jobs", type=int, default=3)
    parser.add_argument("--parts", type=int, nargs="+")
    args = parser.parse_args()
    plan = args.work / "plan.json.gz"
    total = pet.read(plan)["parts"]
    numbers = args.parts if args.parts is not None else list(range(total))
    if any(p < 0 or p >= total for p in numbers) or len(set(numbers)) != len(numbers):
        raise ValueError("Invalid part list")
    fingerprint = hashlib.sha256(plan.read_bytes()).hexdigest()
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.jobs) as pool:
        jobs = [pool.submit(publish, p, args.work / "verified-core", fingerprint) for p in numbers]
        for job in concurrent.futures.as_completed(jobs):
            job.result()
