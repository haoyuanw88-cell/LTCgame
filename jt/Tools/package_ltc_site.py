"""Prepare a Unity Web export for Sites. Pass the export and an empty dist directory."""
import gzip
import hashlib
from pathlib import Path
import shutil
import sys

source, dist = map(Path, sys.argv[1:])
if any(dist.iterdir()):
    raise SystemExit("Use an empty dist directory")

data, = (source / "Build").glob("*.data.unityweb")
framework, = (source / "Build").glob("*.framework.js.unityweb")
shutil.copytree(source, dist, dirs_exist_ok=True,
                ignore=shutil.ignore_patterns(data.name, framework.name, "*.symbols.json*",
                                               "*_BurstDebugInformation_DoNotShip", "*_BackUpThisFolder_ButDontShipItWithYourGame",
                                               "*.symbols.json.unityweb", "*.map", "*.pdb"))
# Serve framework as JavaScript even when the host cannot set custom gzip headers.
script = framework.stem
(dist / "Build" / script).write_bytes(gzip.decompress(framework.read_bytes()))
with data.open("rb") as stream:
    digest = hashlib.file_digest(stream, "sha256").hexdigest()[:16]
    parts = dist / "Build" / ("data-" + digest)
    parts.mkdir()
    stream.seek(0)
    count = 0
    while chunk := stream.read(16 * 1024 * 1024):
        (parts / f"{count:02}.bin").write_bytes(chunk)
        count += 1
    stream.seek(-4, 2)
    decoded = int.from_bytes(stream.read(4), "little")

loader = Path(__file__).with_name("unity-data.js").read_text("utf-8")
for key, value in {"DATA_FILE": data.name, "HASH": digest, "PARTS": count,
                   "LENGTH": data.stat().st_size, "DECODED": decoded}.items():
    loader = loader.replace(f"__{key}__", str(value))
(dist / "unity-data.js").write_text(loader, "utf-8")
entry = dist / "index.html"
html = entry.read_text("utf-8")
assert framework.name in html and data.name in html and '<script src="pwa.js?' in html
html = html.replace(framework.name, script).replace('<script src="pwa.js?',
    f'<script src="unity-data.js?v={digest}"></script>\n  <script src="pwa.js?')
entry.write_text(html, "utf-8")
for asset in dist.rglob("*"):
    if asset.is_file() and asset.stat().st_size > 25 * 1024 * 1024:
        raise SystemExit(f"Asset needs splitting: {asset}")
print(f"{count} data parts, {decoded} bytes decoded")
