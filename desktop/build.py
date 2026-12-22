"""Package QingLu on the target OS."""
from pathlib import Path
import os
import platform
import shutil
import subprocess
import sys
import tempfile
import zipfile

from prepare import ROOT, write_defaults

DESKTOP = ROOT / "desktop"
OUT = ROOT / "dist/desktop"

def run(*command):
    subprocess.run(command, cwd=ROOT, check=True)

def freeze(build, name, entry, data, *options):
    args = [sys.executable, "-m", "PyInstaller", "--noconfirm", "--clean", "--name", name, "--onedir",
            "--distpath", str(build / "binaries"), "--workpath", str(build / "work"),
            "--specpath", str(build), "--paths", str(ROOT)]
    for source, dest in data:
        args.extend(("--add-data", f"{source}:{dest}"))
    run(*args, *options, str(entry))

def package(build):
    defaults = build / "default-config"
    write_defaults(defaults)
    core_assets = ((ROOT / "i18n", "i18n"), (ROOT / "src/javascript", "src/javascript"))
    if sys.platform == "win32":
        name = "QingLu-Windows-x64"
        folder = build / name
        freeze(build, "DouyinLiveRecorder", ROOT / "main.py", core_assets)
        shutil.copytree(build / "binaries/DouyinLiveRecorder", folder)
        shutil.copytree(defaults, folder / "config")
        run("pwsh", "-NoProfile", "-File", str(DESKTOP / "windows/Build.ps1"), "-OutputDirectory", str(folder))
        for file in ("轻录直播助手.exe", "DouyinLiveRecorder.exe", "config/config.ini", "config/URL_config.ini"):
            if not (folder / file).is_file():
                raise RuntimeError(f"Windows package is missing {file}")
    elif sys.platform == "darwin":
        arch = os.environ.get("QINGLU_MACOS_TARGET", platform.machine())
        if arch not in ("arm64", "x86_64"):
            raise RuntimeError(f"Unsupported architecture: {arch}")
        name = f"QingLu-macOS-{arch}"
        folder = build / name
        folder.mkdir()
        freeze(build, "QingLu", DESKTOP / "macos/app.py", (*core_assets, (defaults, "desktop/defaults")),
               "--windowed", "--target-arch", arch, "--icon", str(DESKTOP / "windows/QingLu.ico"),
               "--osx-bundle-identifier", "io.github.diedidi.qinglu")
        app = folder / "QingLu.app"
        shutil.move(str(build / "binaries/QingLu.app"), app)
        executable = app / "Contents/MacOS/QingLu"
        architectures = subprocess.check_output(["lipo", "-archs", str(executable)], text=True).split()
        if architectures != [arch]:
            raise RuntimeError(f"Expected macOS architecture {arch}, got {architectures}")
        run("codesign", "--verify", "--deep", "--strict", str(app))
        if arch == platform.machine():
            run(str(executable), "--ui-smoke", str(build / "ui-fixture"))
        else:
            macho_magic = {b"\xcf\xfa\xed\xfe", b"\xfe\xed\xfa\xcf", b"\xce\xfa\xed\xfe",
                           b"\xfe\xed\xfa\xce", b"\xca\xfe\xba\xbe", b"\xbe\xba\xfe\xca",
                           b"\xca\xfe\xba\xbf", b"\xbf\xba\xfe\xca"}
            checked = 0
            for member in app.rglob("*"):
                if member.is_symlink() or not member.is_file():
                    continue
                with member.open("rb") as binary:
                    if binary.read(4) not in macho_magic:
                        continue
                actual = subprocess.check_output(["lipo", "-archs", str(member)], text=True).split()
                if arch not in actual:
                    raise RuntimeError(f"{member.relative_to(app)} is missing {arch}: {actual}")
                checked += 1
            if checked < 2:
                raise RuntimeError("Expected bundled Mach-O libraries.")
            print(f"Verified {checked} Mach-O files for {arch}.")
    else:
        raise RuntimeError("Run the build on Windows or macOS.")
    shutil.copyfile(ROOT / "LICENSE", folder / "LICENSE")
    shutil.copyfile(DESKTOP / "GETTING-STARTED.txt", folder / "README.txt")
    archive = OUT / (name + ".zip")
    if sys.platform == "darwin":
        run("ditto", "-c", "-k", "--sequesterRsrc", "--keepParent", str(folder), str(archive))
    else:
        with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as output:
            for item in sorted(folder.rglob("*")):
                if item.is_file():
                    output.write(item, item.relative_to(folder.parent))

if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="qinglu-build-") as directory:
        package(Path(directory))
