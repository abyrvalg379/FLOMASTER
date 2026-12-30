#!/usr/bin/env python3
"""Build the FLOMASTER installer and release zip for a staged bundle folder.

Since 2.9.5 install_flomaster.ps1 is release-specific: it embeds a SHA-256 manifest of
every bundled file and verifies the staged copy before switching Program Files over.
This script regenerates it, so the installer is never edited by hand.

Usage (from anywhere):
    py tools\\make_installer.py <bundle_dir> [--zip]

<bundle_dir> holds FLOMASTER.exe, ocio/, LICENSE.txt, NOTICE.md and the icons (out\\vX.Y).
The version is read from FLOMASTER_CS\\FLOMASTER.csproj.
    --zip   also writes FLOMASTER_v<X.Y>.zip next to the bundle (every bundle file except
            zips; the freshly generated installer is included).
"""
import hashlib
import json
import re
import sys
import zipfile
from pathlib import Path

INSTALLER = "install_flomaster.ps1"

TEMPLATE = """\ufeff#Requires -RunAsAdministrator
# FLOMASTER @@LABEL@@ - Maksim Kovalev
param([int]$CloseLauncherId = 0)
$ErrorActionPreference = 'Stop'
$root = [Environment]::GetFolderPath('ProgramFiles')
if (![Environment]::Is64BitProcess) { throw 'Use 64-bit PowerShell' }
$target = Join-Path $root 'FLOMASTER'
$id = [guid]::NewGuid().ToString('N')
$next = Join-Path $root "FLOMASTER.stage-$id"
$backup = Join-Path $root "FLOMASTER.backup-$id"
$manifest = @'
@@MANIFEST@@
'@ | ConvertFrom-Json
function Test-ReleaseFiles($folder) {
    foreach ($item in $manifest) {
        if ((Get-FileHash -LiteralPath (Join-Path $folder $item.path)).Hash -ne $item.hash) { throw $item.path }
    }
}
$previous = Test-Path -LiteralPath $target
if ($previous) {
    if ((Get-Item $target).Attributes -band [IO.FileAttributes]::ReparsePoint) {throw 'Unexpected installation link'}
    if (!(Test-Path "$target\\FLOMASTER.exe")) {throw 'Unexpected installation folder'}
    if ([version](Get-Item "$target\\FLOMASTER.exe").VersionInfo.FileVersion -gt [version]'@@VERSION@@') {throw 'Downgrade blocked'}
    $extra = Get-ChildItem $target -Force | Where-Object Name -NotIn 'FLOMASTER.exe','flomaster.ico','flomaster_logo.png','ocio','dashboard','launcher_config.json','LICENSE.txt','NOTICE.md'
    if ($extra) {throw 'Unrecognized installation contents. Review before replacing.'}
}
[void][IO.Directory]::CreateDirectory($next)
foreach ($item in $manifest) {
    $file = Join-Path $next $item.path
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
    [IO.File]::Copy((Join-Path $PSScriptRoot $item.path),$file)
}
Test-ReleaseFiles $next
if ($CloseLauncherId -gt 0) {
    $app = Get-Process -Id $CloseLauncherId -ErrorAction SilentlyContinue
    if ($app) {
        if ($app.Path -ne "$target\\FLOMASTER.exe" -or $app.MainWindowHandle -ne 0) {throw 'Exit FLOMASTER first'}
        $app.Kill()
        if (!$app.WaitForExit(10000)) {throw 'Launcher still running'}
    }
}
if (Get-Process FLOMASTER -ErrorAction SilentlyContinue | Where-Object Path -eq "$target\\FLOMASTER.exe") {throw 'Exit FLOMASTER first'}
if (Test-Path "$target\\launcher_config.json") {
    [IO.File]::Copy("$target\\launcher_config.json","$next\\launcher_config.json")
}
if ($previous) { [IO.Directory]::Move($target,$backup) }
$moved = $false
try {
    [IO.Directory]::Move($next,$target)
    $moved = $true
    Test-ReleaseFiles $target
} catch {
    if ($moved) { [IO.Directory]::Move($target,$next) }
    if ($previous) { [IO.Directory]::Move($backup,$target) }
    throw
}
if ($previous) { Write-Output "Backup: $backup" }
Write-Output 'Installed FLOMASTER @@LABEL@@'
"""


def main(argv):
    if len(argv) < 2:
        raise SystemExit(__doc__)
    bundle = Path(argv[1]).resolve()
    make_zip = "--zip" in argv[2:]
    if not (bundle / "FLOMASTER.exe").is_file():
        raise SystemExit(f"no FLOMASTER.exe in {bundle}")
    csproj = Path(__file__).resolve().parents[1] / "FLOMASTER_CS" / "FLOMASTER.csproj"
    version = re.search(r"<AssemblyVersion>([\d.]+)</AssemblyVersion>", csproj.read_text(encoding="utf-8")).group(1)
    label = version.rsplit(".", 1)[0]

    files = [p for p in bundle.rglob("*") if p.is_file() and p.suffix.lower() != ".zip" and p.name != INSTALLER]
    # top-level files first, then ocio/; case-insensitive by path inside each group
    files.sort(key=lambda p: (len(p.relative_to(bundle).parts) > 1, str(p.relative_to(bundle)).lower()))
    manifest = [
        {"path": str(p.relative_to(bundle)), "hash": hashlib.sha256(p.read_bytes()).hexdigest().upper()}
        for p in files
    ]
    script = (TEMPLATE.replace("@@MANIFEST@@", json.dumps(manifest, separators=(",", ":")))
              .replace("@@VERSION@@", version).replace("@@LABEL@@", label))
    (bundle / INSTALLER).write_bytes(script.encode("utf-8"))
    print(f"{INSTALLER}: {len(manifest)} files, FLOMASTER {label}")

    if make_zip:
        target = bundle / f"FLOMASTER_v{label}.zip"
        members = [p for p in bundle.rglob("*") if p.is_file() and p.suffix.lower() != ".zip"]
        with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as z:
            for p in sorted(members, key=lambda p: str(p.relative_to(bundle)).lower()):
                z.write(p, p.relative_to(bundle).as_posix())
        print(f"{target.name}: {len(members)} members, {target.stat().st_size / 2**20:.0f} MB")


if __name__ == "__main__":
    main(sys.argv)
