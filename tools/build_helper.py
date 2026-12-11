import shutil
import subprocess
import sys
from pathlib import Path

root = Path(__file__).resolve().parent.parent
src = root / "src" / "TipsySense"
bin_dir = root / "src" / "Mods" / "TipsySense" / "bin"
test_dir = root / "test_bin"
engine = root / "downloads" / "engine-5.0.4" / "intiface-engine.exe"
webview = root / "downloads" / "webview2-1.0.4370.26" / "x"
webview_dlls = ["Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll", "WebView2Loader.dll"]
fw = Path(r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319")
refs = ["System.dll", "System.Core.dll", "System.Drawing.dll", "System.Windows.Forms.dll", str(fw / "System.Web.Extensions.dll")]
refs += [str(webview / n) for n in webview_dlls[:2]]


def compile_to(folder, test):
    folder.mkdir(parents=True, exist_ok=True)
    out = folder / "TipsySense.exe"
    cmd = [str(fw / "csc.exe"), "-nologo", "-optimize+", "-platform:x64", "-target:winexe", "-warnaserror+", f"-out:{out}"]
    cmd += ["-define:TEST"] if test else []
    cmd += [f"-reference:{r}" for r in refs]
    cmd += [str(p) for p in sorted(src.glob("*.cs"))]
    r = subprocess.run(cmd, capture_output=True, text=True)
    lines = [l for l in r.stdout.splitlines() if l.strip()]
    if r.returncode != 0:
        print("\n".join(lines))
        sys.exit(r.returncode)
    for f in [engine] + [webview / n for n in webview_dlls]:
        if not (folder / f.name).exists() or (folder / f.name).stat().st_size != f.stat().st_size:
            shutil.copy2(f, folder / f.name)
    shutil.rmtree(folder / "ui", ignore_errors=True)
    shutil.copytree(src / "ui", folder / "ui")
    return out


release = compile_to(bin_dir, False)
test = compile_to(test_dir, True)
print(f"built release {release.stat().st_size} bytes, test {test.stat().st_size} bytes")
