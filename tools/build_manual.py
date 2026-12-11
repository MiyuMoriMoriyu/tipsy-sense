import hashlib
import shutil
import sys
import zipfile

from build_release import dist, payload, private_hits, root, version

STEPS = {"loader/": "Step 1 - UE4SS/", "mod/": "Step 2 - Mod/TipsySense/"}


def main():
    v = version()
    name = f"TipsySense-{v}-manual"
    folder = dist / name
    pack = dist / f"{name}.zip"
    dist.mkdir(exist_ok=True)
    if folder.exists():
        shutil.rmtree(folder)
    pack.unlink(missing_ok=True)
    res = dist / "manual-payload.zip"
    official = payload(res)
    problems = []
    count = 0
    with zipfile.ZipFile(res) as z, zipfile.ZipFile(pack, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as out:
        for n in z.namelist():
            prefix = next(p for p in STEPS if n.startswith(p))
            rel = STEPS[prefix] + n[len(prefix):]
            data = z.read(n)
            if official.get(n) != hashlib.sha256(data).hexdigest():
                hits = private_hits(data)
                if hits:
                    problems.append(f"{rel}: {', '.join(hits)}")
            target = folder / rel
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(data)
            out.writestr(f"{name}/{rel}", data)
            count += 1
        readme = (root / "release" / "README-manual.txt").read_text(encoding="utf-8").replace("\r\n", "\n").replace("\n", "\r\n")
        hits = private_hits(readme.encode("utf-8").replace(b"._miyu._", b""))
        if hits:
            problems.append(f"README.txt: {', '.join(hits)}")
        (folder / "README.txt").write_bytes(readme.encode("utf-8"))
        out.writestr(f"{name}/README.txt", readme.encode("utf-8"))
    res.unlink()
    print(f"version {v}: {count} files + README, zip {pack.stat().st_size // 1024} KB")
    print("private info: " + ("; ".join(problems) if problems else "none found"))
    sys.exit(1 if problems else 0)


if __name__ == "__main__":
    main()
