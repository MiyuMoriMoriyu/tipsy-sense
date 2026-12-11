import hashlib
import re
import shutil
import subprocess
import sys
import zipfile
from pathlib import Path

root = Path(__file__).resolve().parent.parent
tools = root / "tools"
mod = root / "src" / "Mods" / "TipsySense"
installer_src = root / "src" / "Installer"
downloads = root / "downloads"
ue4ss_zip = root / "downloads" / "UE4SS_v4.0.0.zip"
nupkg = downloads / "webview2-1.0.4370.26" / "microsoft.web.webview2.1.0.4370.26.nupkg"
engine_readme = downloads / "engine-5.0.4" / "README.md"
dist = root / "dist"
test_dir = root / "test_bin"
fw = Path(r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319")
PRIVATE = [w for w in (tools / "private.txt").read_text(encoding="utf-8").split("\n") if w] if (tools / "private.txt").exists() else []


def version():
    return re.search(r'Version = "([^"]+)"', (installer_src / "Setup.cs").read_text(encoding="utf-8")).group(1)


def licenses():
    readme = engine_readme.read_text(encoding="utf-8")
    block = readme.split("Buttplug and Intiface are BSD licensed.", 1)[1]
    text = "Intiface Engine 5.0.4 (bundled as intiface-engine.exe)\n\n" + "\n".join(l[4:] if l.startswith("    ") else l for l in block.strip().splitlines()) + "\n"
    with zipfile.ZipFile(nupkg) as z:
        webview = z.read("LICENSE.txt").decode("utf-8")
        notice = z.read("NOTICE.txt").decode("utf-8")
    with zipfile.ZipFile(ue4ss_zip) as z:
        ue4ss = z.read("ue4ss/LICENSE").decode("utf-8")
    return {
        "Intiface-Engine.txt": text,
        "WebView2-License.txt": "Microsoft Edge WebView2 SDK 1.0.4370.26 (bundled as the Microsoft.Web.WebView2 DLLs)\n\n" + webview,
        "WebView2-Notice.txt": notice,
        "UE4SS-License.txt": "RE-UE4SS 4.0.0 (installed only when the game has no UE4SS yet)\n\n" + ue4ss,
    }


def payload(path):
    official = {}
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as out:
        with zipfile.ZipFile(ue4ss_zip) as z:
            for i in z.infolist():
                if i.is_dir():
                    continue
                data = z.read(i)
                out.writestr("loader/" + i.filename, data)
                official["loader/" + i.filename] = hashlib.sha256(data).hexdigest()
        third = {"mod/bin/intiface-engine.exe": (downloads / "intiface-engine-v5.0.4-win-x64.zip", "intiface-engine.exe"),
                 "mod/bin/Microsoft.Web.WebView2.Core.dll": (nupkg, "lib/net462/Microsoft.Web.WebView2.Core.dll"),
                 "mod/bin/Microsoft.Web.WebView2.WinForms.dll": (nupkg, "lib/net462/Microsoft.Web.WebView2.WinForms.dll"),
                 "mod/bin/WebView2Loader.dll": (nupkg, "runtimes/win-x64/native/WebView2Loader.dll")}
        for name, (archive, member) in third.items():
            with zipfile.ZipFile(archive) as z:
                official[name] = hashlib.sha256(z.read(member)).hexdigest()
        for f in sorted(mod.rglob("*")):
            rel = f.relative_to(mod).as_posix()
            if f.is_file() and not rel.startswith(("events.log", "app.alive")):
                out.write(f, "mod/" + rel)
        for name, text in licenses().items():
            out.writestr("mod/licenses/" + name, text.replace("\r\n", "\n").replace("\n", "\r\n"))
    return official


def compile_installer(out, res, test):
    refs = ["System.dll", "System.Core.dll", "System.Drawing.dll", "System.Windows.Forms.dll", "Microsoft.CSharp.dll",
            str(fw / "System.IO.Compression.dll"), str(fw / "System.IO.Compression.FileSystem.dll")]
    cmd = [str(fw / "csc.exe"), "-nologo", "-optimize+", "-platform:x64", "-target:winexe", "-warnaserror+", f"-out:{out}", f"-resource:{res},payload.zip"]
    cmd += ["-define:TEST"] if test else []
    cmd += [f"-reference:{r}" for r in refs] + [str(p) for p in sorted(installer_src.glob("*.cs"))]
    r = subprocess.run(cmd, capture_output=True, text=True)
    if r.returncode != 0:
        print(r.stdout)
        sys.exit(1)


def private_hits(data):
    low = data.lower()
    return [w for w in PRIVATE if w.encode() in low or w.encode("utf-16-le") in low]


def main():
    r = subprocess.run([sys.executable, str(tools / "build_helper.py")], capture_output=True, text=True)
    if r.returncode != 0:
        print(r.stdout + r.stderr)
        sys.exit(1)
    v = version()
    if dist.exists():
        shutil.rmtree(dist)
    dist.mkdir()
    res = dist / "payload.zip"
    official = payload(res)
    problems = []
    with zipfile.ZipFile(res) as z:
        names = z.namelist()
        for n in names:
            data = z.read(n)
            if official.get(n) == hashlib.sha256(data).hexdigest():
                continue
            hits = private_hits(data)
            if hits:
                problems.append(f"{n}: {', '.join(hits)}")
    exe = dist / "Install Tipsy Sense.exe"
    compile_installer(exe, res, False)
    compile_installer(test_dir / "InstallerTest.exe", res, True)
    hits = private_hits(exe.read_bytes())
    if hits:
        problems.append(f"installer code: {', '.join(hits)}")
    res.unlink()
    readme = root / "release" / "README.txt"
    pack = dist / f"TipsySense-{v}.zip"
    with zipfile.ZipFile(pack, "w", zipfile.ZIP_DEFLATED) as z:
        z.write(exe, exe.name)
        if readme.exists():
            z.write(readme, "README.txt")
    digest = hashlib.sha256(exe.read_bytes()).hexdigest()
    print(f"version {v}: payload {len(names)} files, installer {exe.stat().st_size // 1024} KB, zip {pack.stat().st_size // 1024} KB")
    print(f"installer sha256 {digest}")
    print("private info: " + ("; ".join(problems) if problems else "none found"))
    if not problems:
        r = subprocess.run([sys.executable, str(tools / "build_manual.py")], capture_output=True, text=True)
        print("manual " + (r.stdout + r.stderr).strip())
        if r.returncode != 0:
            problems.append("manual package")
    sys.exit(1 if problems else 0)


if __name__ == "__main__":
    main()
