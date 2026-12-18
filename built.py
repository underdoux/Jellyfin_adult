"""Build PhoenixAdult for Jellyfin, package it and update the repository manifest.

Usage:
    python3 built.py                      # build + zip + update manifest.json
    python3 built.py --changelog "..."    # custom changelog for this version
    python3 built.py --skip-build         # only re-package an existing build

The zip contains only the merged plugin DLL and meta.json: Jellyfin already ships
its own assemblies (MediaBrowser.*, Jellyfin.*, SkiaSharp, Microsoft.Extensions.*),
and bundling them makes the plugin fail to load.
"""

import argparse
import datetime
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import zipfile

ROOT = os.path.dirname(os.path.abspath(__file__))
SOURCE_DIR = os.path.join(ROOT, "Jellyfin.Plugin.PhoenixAdult")
CSPROJ = os.path.join(SOURCE_DIR, "PhoenixAdult.csproj")
DIST_DIR = os.path.join(ROOT, "dist")
MANIFEST_FILES = ["manifest.json", "manifest2.json", "manifest3.json"]

PLUGIN_NAME = "PhoenixAdult"
PLUGIN_GUID = "dc40637f-6ebd-4a34-b8a1-8799629120cf"  # must match Plugin.Id in Plugin.cs
PLUGIN_DLL = "Jellyfin.Plugin.PhoenixAdult.dll"
TARGET_ABI = "12.0.0.0"
REPOSITORY = "underdoux/Jellyfin_adult"
DESCRIPTION = "This metadata provider helps fill Jellyfin with information for your adult videos by pulling from the original site."
OVERVIEW = "Manage Your Adult Videos in Jellyfin"
OWNER = "underdoux"
CATEGORY = "Metadata"


def read_project():
    with open(CSPROJ, encoding="utf-8") as f:
        text = f.read()

    version = re.search(r"<AssemblyVersion>([^<]+)</AssemblyVersion>", text).group(1)
    framework = re.search(r"Condition=\"'\$\(Configuration\)'=='Debug' or '\$\(Configuration\)'=='Release'\">([^<]+)</TargetFramework>", text).group(1)

    return version, framework


def check_dotnet():
    try:
        out = subprocess.run(["dotnet", "--list-sdks"], check=True, capture_output=True, text=True).stdout
    except (OSError, subprocess.CalledProcessError):
        sys.exit("❌ .NET SDK tidak ditemukan. Install .NET 10 SDK: https://dotnet.microsoft.com/download")

    if not any(line.split(".")[0].isdigit() and int(line.split(".")[0]) >= 10 for line in out.splitlines()):
        sys.exit("❌ Dibutuhkan .NET SDK 10 atau lebih baru (Jellyfin 12 memakai net10.0).")

    print("✅ .NET SDK terdeteksi")


def validate_data():
    for name in ("SiteList.json", "Actors.json", "Genres.json"):
        path = os.path.join(ROOT, "data", name)
        if not os.path.isfile(path):
            sys.exit(f"❌ File database tidak ditemukan: {path}")

    print("✅ File database lengkap")


def build_plugin():
    result = subprocess.run(["dotnet", "build", CSPROJ, "--configuration", "Release"], cwd=ROOT)
    if result.returncode != 0:
        sys.exit("❌ Build gagal, periksa error di atas.")

    print("✅ Build selesai")


def write_meta(path, version, changelog, timestamp):
    meta = {
        "category": CATEGORY,
        "changelog": changelog,
        "description": DESCRIPTION,
        "guid": PLUGIN_GUID,
        "name": PLUGIN_NAME,
        "overview": OVERVIEW,
        "owner": OWNER,
        "targetAbi": TARGET_ABI,
        "timestamp": timestamp,
        "version": version,
        "status": "Active",
        "autoUpdate": True,
        "imagePath": "",
        "assemblies": [PLUGIN_DLL],
    }

    with open(path, "w", encoding="utf-8") as f:
        json.dump(meta, f, indent=2)


def package_plugin(version, framework, changelog, timestamp):
    build_dir = os.path.join(SOURCE_DIR, "bin", "Release", framework)
    built_dll = os.path.join(build_dir, "PhoenixAdult.dll")
    if not os.path.isfile(built_dll):
        sys.exit(f"❌ Hasil build tidak ditemukan: {built_dll}")

    staging = os.path.join(DIST_DIR, "staging")
    shutil.rmtree(staging, ignore_errors=True)
    os.makedirs(staging)

    shutil.copy2(built_dll, os.path.join(staging, PLUGIN_DLL))
    write_meta(os.path.join(staging, "meta.json"), version, changelog, timestamp)

    zip_path = os.path.join(DIST_DIR, f"Jellyfin.Plugin.PhoenixAdult_{version}.zip")
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as zf:
        for name in sorted(os.listdir(staging)):
            zf.write(os.path.join(staging, name), name)

    shutil.rmtree(staging, ignore_errors=True)

    with open(zip_path, "rb") as f:
        checksum = hashlib.md5(f.read()).hexdigest()

    print(f"✅ Plugin dikemas: {zip_path}")
    print(f"   MD5: {checksum}")

    return zip_path, checksum


def update_manifest(version, changelog, timestamp, checksum, source_url):
    entry = {
        "version": version,
        "changelog": changelog,
        "targetAbi": TARGET_ABI,
        "sourceUrl": source_url,
        "checksum": checksum,
        "timestamp": timestamp,
    }

    path = os.path.join(ROOT, "manifest.json")
    versions = []
    try:
        with open(path, encoding="utf-8") as f:
            current = json.load(f)
        if isinstance(current, list) and current and current[0].get("guid") == PLUGIN_GUID:
            versions = [v for v in current[0].get("versions", []) if v.get("version") != version]
    except (OSError, ValueError):
        pass

    manifest = [{
        "guid": PLUGIN_GUID,
        "name": PLUGIN_NAME,
        "description": DESCRIPTION,
        "overview": OVERVIEW,
        "owner": OWNER,
        "category": CATEGORY,
        "versions": [entry] + versions,
    }]

    content = json.dumps(manifest, indent=4) + "\n"
    for name in MANIFEST_FILES:
        target = os.path.join(ROOT, name)
        if name == "manifest.json" or os.path.isfile(target):
            with open(target, "w", encoding="utf-8") as f:
                f.write(content)
            print(f"✅ {name} diperbarui")


def main():
    version, framework = read_project()

    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--changelog", default=f"Jellyfin {TARGET_ABI.rsplit('.', 2)[0]} support; bug fixes")
    parser.add_argument("--source-url", default=f"https://github.com/{REPOSITORY}/releases/download/v{version}/Jellyfin.Plugin.PhoenixAdult_{version}.zip")
    parser.add_argument("--skip-build", action="store_true", help="re-package an existing build")
    parser.add_argument("--no-manifest", action="store_true", help="do not touch manifest files (CI builds)")
    args = parser.parse_args()

    timestamp = datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")

    validate_data()
    if not args.skip_build:
        check_dotnet()
        build_plugin()

    _, checksum = package_plugin(version, framework, args.changelog, timestamp)
    if args.no_manifest:
        return

    update_manifest(version, args.changelog, timestamp, checksum, args.source_url)

    print()
    print(f"Langkah berikutnya: buat GitHub Release dengan tag v{version} dan upload zip di folder dist/,")
    print("lalu commit & push manifest.json. URL repository untuk Jellyfin:")
    print(f"  https://raw.githubusercontent.com/{REPOSITORY}/main/manifest.json")


if __name__ == "__main__":
    main()
