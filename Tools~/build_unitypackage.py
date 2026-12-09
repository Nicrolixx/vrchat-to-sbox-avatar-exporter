"""Builds the .unitypackage of the exporter from the package's own files.

    python Tools~/build_unitypackage.py [output file]

A .unitypackage is a gzipped tar with one folder per asset, named by the asset's GUID, holding `asset` (the file),
`asset.meta` and `pathname` (where it goes in the project). Unity only reads an archive laid out as its own: GNU tar
headers and an entry for each GUID folder, without which the import silently brings in nothing. The GUIDs come from the .meta files of this repository, so
an asset keeps its identity whether the exporter is installed from the Package Manager or from the .unitypackage, and
a newer .unitypackage updates an older one in place. Folders and files whose name ends with ~ or starts with a dot are
left out, as Unity itself ignores them.
"""
import gzip
import io
import json
import os
import re
import sys
import tarfile
import time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
INSTALL_PATH = "Assets/VRChatToSboxAvatarExporter"
NOW = int(time.time())
ROOT_GUID = "5c1b0b7e6f0a4d3e9a2f7b8c4d1e6a90"
FOLDER_META = (
    "fileFormatVersion: 2\nguid: {guid}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n"
    "  userData: \n  assetBundleName: \n  assetBundleVariant: \n"
)


def hidden(name):
    return name.startswith(".") or name.endswith("~")


def assets():
    """(path relative to the package, is a folder) for everything Unity would import."""
    for folder, folders, files in os.walk(ROOT):
        folders[:] = sorted(f for f in folders if not hidden(f))
        relative = os.path.relpath(folder, ROOT).replace("\\", "/")
        if relative != ".":
            yield relative, True
        for name in sorted(files):
            if hidden(name) or name.endswith(".meta"):
                continue
            yield (name if relative == "." else relative + "/" + name), False


def add(tar, name, data):
    info = tarfile.TarInfo(name)
    info.size = len(data)
    info.mode = 0o777
    info.mtime = NOW
    tar.addfile(info, io.BytesIO(data))


def add_folder(tar, name):
    info = tarfile.TarInfo(name)
    info.type = tarfile.DIRTYPE
    info.mode = 0o777
    info.mtime = NOW
    tar.addfile(info)


def main():
    version = json.load(io.open(os.path.join(ROOT, "package.json"), encoding="utf-8"))["version"]
    output = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, "VRChatToSboxAvatarExporter-%s.unitypackage" % version)

    entries = [(INSTALL_PATH, FOLDER_META.format(guid=ROOT_GUID).encode("utf-8"), None)]
    for relative, is_folder in assets():
        meta_path = os.path.join(ROOT, relative + ".meta")
        if not os.path.exists(meta_path):
            sys.exit("No .meta file for %s: open the package once in Unity so it writes one." % relative)
        meta = io.open(meta_path, "rb").read()
        content = None if is_folder else io.open(os.path.join(ROOT, relative), "rb").read()
        entries.append((INSTALL_PATH + "/" + relative, meta, content))

    seen = set()
    raw = io.BytesIO()
    with tarfile.open(fileobj=raw, mode="w", format=tarfile.GNU_FORMAT) as tar:
        for path, meta, content in entries:
            guid = re.search(r"^guid: ([0-9a-f]{32})", meta.decode("utf-8"), re.M).group(1)
            if guid in seen:
                sys.exit("Two assets share the GUID %s (%s)." % (guid, path))
            seen.add(guid)
            add_folder(tar, guid)
            if content is not None:
                add(tar, guid + "/asset", content)
            add(tar, guid + "/asset.meta", meta)
            add(tar, guid + "/pathname", path.encode("utf-8"))

    with io.open(output, "wb") as out:
        with gzip.GzipFile(filename="archtemp.tar", fileobj=out, mode="wb", mtime=NOW) as packed:
            packed.write(raw.getvalue())

    print("%s: %d assets, %d bytes" % (output, len(entries), os.path.getsize(output)))


if __name__ == "__main__":
    main()
