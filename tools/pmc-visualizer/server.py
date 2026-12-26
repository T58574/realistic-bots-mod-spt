#!/usr/bin/env python3
"""Local web visualizer & pool editor for RealisticBots PMC archetypes."""

from __future__ import annotations

import argparse
import json
import mimetypes
import os
import re
import shutil
import subprocess
import sys
import urllib.request
import webbrowser
from http import HTTPStatus
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import urlparse

SCRIPT_DIR = Path(__file__).resolve().parent
REPO_ROOT = SCRIPT_DIR.parent.parent
ARCHETYPES_PATH = REPO_ROOT / "src" / "RealisticBots.Server" / "pmc_archetypes.json"
CATALOG_PATH = REPO_ROOT / "docs" / "spt-catalog" / "catalog.json"
EXTRA_PATH = REPO_ROOT / "docs" / "spt-catalog" / "extra.json"
ICONS_DIR = SCRIPT_DIR / "icons"
CACHE_DIR = SCRIPT_DIR / ".cache"

MONGO_ID_RE = re.compile(r"^[a-f0-9]{24}$")
ALLOWED_VARIANTS = {"512", "grid-image", "icon"}
CURL_BIN = shutil.which("curl.exe") or shutil.which("curl")


def load_bundle() -> dict:
    with ARCHETYPES_PATH.open("r", encoding="utf-8") as f:
        archetypes = json.load(f)
    with CATALOG_PATH.open("r", encoding="utf-8") as f:
        catalog = json.load(f)
    with EXTRA_PATH.open("r", encoding="utf-8") as f:
        extra = json.load(f)
    return {
        "archetypes": archetypes,
        "catalog": catalog,
        "extra": extra,
    }


def fetch_and_cache_icon(item_id: str, variant: str) -> bytes | None:
    # Serve bundled icons first, then runtime cache, to avoid external CDN latency/blocks.
    fallback_order = [variant] + [v for v in ("grid-image", "512", "icon") if v != variant]
    for directory in (ICONS_DIR, CACHE_DIR):
        for v in fallback_order:
            cached = directory / f"{item_id}-{v}.webp"
            if cached.is_file() and cached.stat().st_size > 128:
                return cached.read_bytes()

    CACHE_DIR.mkdir(parents=True, exist_ok=True)
    cache_file = CACHE_DIR / f"{item_id}-{variant}.webp"
    url = f"https://assets.tarkov.dev/{item_id}-{variant}.webp"
    tmp_file = CACHE_DIR / f"{item_id}-{variant}.{os.getpid()}.tmp"

    try:
        if CURL_BIN:
            proc = subprocess.run(
                [CURL_BIN, "-sSL", "--fail", "--max-time", "3", "-o", str(tmp_file), url],
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
                check=False,
            )
            if proc.returncode == 0 and tmp_file.is_file() and tmp_file.stat().st_size > 128:
                data = tmp_file.read_bytes()
                os.replace(tmp_file, cache_file)
                return data
            if tmp_file.exists():
                tmp_file.unlink(missing_ok=True)
            return None

        req = urllib.request.Request(url, headers={"User-Agent": "RealisticBots-Visualizer/1.0"})
        with urllib.request.urlopen(req, timeout=8) as resp:
            if resp.status == 200:
                data = resp.read()
                if len(data) > 128:
                    cache_file.write_bytes(data)
                    return data
    except Exception:
        if tmp_file.exists():
            tmp_file.unlink(missing_ok=True)
    return None


class VisualizerHandler(BaseHTTPRequestHandler):
    def log_message(self, fmt: str, *args) -> None:
        sys.stderr.write(f"[pmc-visualizer] {self.address_string()} - {fmt % args}\n")

    def _send_json(self, payload: dict, status: int = HTTPStatus.OK) -> None:
        body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def _send_file(self, path: Path) -> None:
        if not path.is_file() or not str(path.resolve()).startswith(str(SCRIPT_DIR)):
            self.send_error(HTTPStatus.NOT_FOUND, "Not found")
            return
        mime, _ = mimetypes.guess_type(str(path))
        body = path.read_bytes()
        self.send_response(HTTPStatus.OK)
        self.send_header("Content-Type", f"{mime or 'application/octet-stream'}; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self) -> None:
        parsed = urlparse(self.path)
        if parsed.path == "/api/data":
            try:
                self._send_json(load_bundle())
            except Exception as exc:
                self._send_json({"error": str(exc)}, HTTPStatus.INTERNAL_SERVER_ERROR)
            return

        if parsed.path.startswith("/api/icon/"):
            parts = parsed.path[len("/api/icon/"):].split("/")
            if len(parts) == 2 and MONGO_ID_RE.match(parts[0]) and parts[1] in ALLOWED_VARIANTS:
                data = fetch_and_cache_icon(parts[0], parts[1])
                if data:
                    self.send_response(HTTPStatus.OK)
                    self.send_header("Content-Type", "image/webp")
                    self.send_header("Content-Length", str(len(data)))
                    self.send_header("Cache-Control", "public, max-age=604800")
                    self.end_headers()
                    self.wfile.write(data)
                    return
            self.send_error(HTTPStatus.NOT_FOUND, "Icon not found")
            return

        rel = "index.html" if parsed.path in ("/", "") else parsed.path.lstrip("/")
        self._send_file(SCRIPT_DIR / rel)

    def do_POST(self) -> None:
        parsed = urlparse(self.path)
        if parsed.path != "/api/save":
            self.send_error(HTTPStatus.NOT_FOUND, "Not found")
            return

        try:
            length = int(self.headers.get("Content-Length", "0"))
            raw = self.rfile.read(length)
            data = json.loads(raw.decode("utf-8"))
            if not isinstance(data, dict) or "Archetypes" not in data or "ArchetypeSpawnWeightsByMap" not in data:
                self._send_json({"error": "Invalid pmc_archetypes.json structure"}, HTTPStatus.BAD_REQUEST)
                return

            tmp_path = ARCHETYPES_PATH.with_suffix(".json.tmp")
            with tmp_path.open("w", encoding="utf-8") as f:
                json.dump(data, f, ensure_ascii=False, indent=2)
                f.write("\n")
            os.replace(tmp_path, ARCHETYPES_PATH)
            self._send_json({"ok": True, "path": str(ARCHETYPES_PATH.relative_to(REPO_ROOT))})
        except Exception as exc:
            self._send_json({"error": str(exc)}, HTTPStatus.INTERNAL_SERVER_ERROR)


def main() -> None:
    parser = argparse.ArgumentParser(description="RealisticBots PMC Archetype Visualizer")
    parser.add_argument("--host", default="127.0.0.1", help="Bind address (default: 127.0.0.1)")
    parser.add_argument("--port", type=int, default=8787, help="Port (default: 8787)")
    parser.add_argument("--open", action="store_true", help="Open browser automatically")
    args = parser.parse_args()

    server = ThreadingHTTPServer((args.host, args.port), VisualizerHandler)
    url = f"http://{args.host}:{args.port}"
    print(f"RealisticBots PMC Visualizer running at {url}", flush=True)
    if args.open:
        webbrowser.open(url)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        print("\nShutting down.", flush=True)
        server.server_close()


if __name__ == "__main__":
    main()
