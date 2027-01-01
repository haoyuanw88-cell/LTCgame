"""Serve the Unity Web test export locally, with byte ranges for Safari videos."""

import argparse
from functools import partial
from http import HTTPStatus
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
import re


class WebTestHandler(SimpleHTTPRequestHandler):
    extensions_map = {**SimpleHTTPRequestHandler.extensions_map, ".wasm": "application/wasm",
                      ".webmanifest": "application/manifest+json"}
    video_bytes_left = None
    unity_gzip = False

    def guess_type(self, path):
        if path.endswith((".wasm.unityweb", ".js.unityweb")):
            return super().guess_type(path.removesuffix(".unityweb"))
        return super().guess_type(path)

    def end_headers(self):
        if self.unity_gzip:
            self.send_header("Vary", "Accept-Encoding")
            if "gzip" in self.headers.get("Accept-Encoding", "").split(","):
                self.send_header("Content-Encoding", "gzip")
        super().end_headers()

    def send_head(self):
        self.video_bytes_left = None
        self.unity_gzip = False
        path = Path(self.translate_path(self.path))
        if path.suffix == ".unityweb" and path.is_file():
            with path.open("rb") as artifact:
                self.unity_gzip = artifact.read(2) == b"\x1f\x8b"

        requested_range = self.headers.get("Range", "")
        match = re.fullmatch(r"bytes=(\d*)-(\d*)", requested_range)
        if path.suffix.lower() != ".mp4" or not path.is_file() or not match:
            return super().send_head()

        first, last = match.groups()
        if not first and not last:
            return super().send_head()

        size = path.stat().st_size
        start = int(first) if first else max(0, size - int(last))
        end = min(size - 1, int(last)) if first and last else size - 1
        if start > end:
            self.send_response(HTTPStatus.REQUESTED_RANGE_NOT_SATISFIABLE)
            self.send_header("Content-Range", f"bytes */{size}")
            self.send_header("Content-Length", "0")
            self.end_headers()
            return None

        video = path.open("rb")
        video.seek(start)
        self.video_bytes_left = end - start + 1
        self.send_response(HTTPStatus.PARTIAL_CONTENT)
        self.send_header("Content-Type", "video/mp4")
        self.send_header("Content-Length", str(self.video_bytes_left))
        self.send_header("Content-Range", f"bytes {start}-{end}/{size}")
        self.send_header("Accept-Ranges", "bytes")
        self.end_headers()
        return video

    def copyfile(self, source, outputfile):
        if self.video_bytes_left is None:
            return super().copyfile(source, outputfile)

        remaining = self.video_bytes_left
        while remaining:
            chunk = source.read(min(remaining, 64 * 1024))
            if not chunk:
                break
            outputfile.write(chunk)
            remaining -= len(chunk)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--directory", type=Path, default=Path("Builds/Web/LTCgame"))
    parser.add_argument("--bind", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=8765)
    args = parser.parse_args()

    root = args.directory.resolve()
    if not (root / "index.html").is_file() or not (root / "Build").is_dir():
        parser.error(f"Unity Web export not found in {root}")

    handler = partial(WebTestHandler, directory=root)
    with ThreadingHTTPServer((args.bind, args.port), handler) as server:
        print(f"LTCgame Web test at http://{args.bind}:{server.server_port}/", flush=True)
        try:
            server.serve_forever()
        except KeyboardInterrupt:
            pass


if __name__ == "__main__":
    main()
