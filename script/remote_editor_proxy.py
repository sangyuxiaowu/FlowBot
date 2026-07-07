from __future__ import annotations

import argparse
import json
import mimetypes
import posixpath
import socketserver
import sys
from dataclasses import dataclass
from http import HTTPStatus
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from typing import Iterable
from urllib.error import HTTPError, URLError
from urllib.parse import urljoin, urlsplit
from urllib.request import Request, urlopen


REPO_ROOT = Path(__file__).resolve().parents[1]
DEFAULT_EDITOR_ROOT = REPO_ROOT / "src" / "FlowBot.App" / "Resources" / "Raw"
HOP_BY_HOP_HEADERS = {
    "connection",
    "keep-alive",
    "proxy-authenticate",
    "proxy-authorization",
    "te",
    "trailer",
    "transfer-encoding",
    "upgrade",
    "host",
    "content-length",
}


@dataclass(frozen=True)
class ProxyConfig:
    upstream_base: str
    editor_root: Path
    listen_host: str
    listen_port: int


def normalize_upstream(url: str) -> str:
    value = url.strip()
    if not value:
        raise ValueError("--upstream 不能为空。")
    if not value.startswith(("http://", "https://")):
        value = f"http://{value}"
    parsed = urlsplit(value)
    if not parsed.scheme or not parsed.netloc:
        raise ValueError(f"无效的上游地址: {url}")
    return value.rstrip("/") + "/"


def sanitize_asset_path(raw_path: str) -> Path | None:
    if not raw_path.startswith("/assets/"):
        return None
    relative = raw_path[len("/assets/") :]
    if not relative:
        return None
    normalized = Path(posixpath.normpath(relative))
    if normalized.is_absolute() or any(part == ".." for part in normalized.parts):
        return None
    return normalized


def resolve_local_file(editor_root: Path, request_path: str) -> Path | None:
    path_only = request_path.split("?", 1)[0]
    if path_only in {"/", "/index.html"}:
        return editor_root / "remote-editor.html"
    if path_only in {"/logs", "/logs.html"}:
        return editor_root / "execution-logs.html"
    asset = sanitize_asset_path(path_only)
    if asset is None:
        return None
    candidate = (editor_root / asset).resolve()
    try:
        candidate.relative_to(editor_root.resolve())
    except ValueError:
        return None
    return candidate


def guess_content_type(file_path: Path) -> str:
    content_type, _ = mimetypes.guess_type(str(file_path))
    if file_path.suffix == ".js":
        return "text/javascript; charset=utf-8"
    if file_path.suffix == ".css":
        return "text/css; charset=utf-8"
    if file_path.suffix in {".html", ".htm"}:
        return "text/html; charset=utf-8"
    if file_path.suffix == ".json":
        return "application/json; charset=utf-8"
    return content_type or "application/octet-stream"


def should_proxy(path: str) -> bool:
    path_only = path.split("?", 1)[0]
    return path_only.startswith("/api/") or path_only == "/api" or path_only in {"/logs", "/logs.html"}


class ProxyHandler(BaseHTTPRequestHandler):
    server_version = "FlowBotRemoteEditorProxy/1.0"

    @property
    def config(self) -> ProxyConfig:
        return self.server.config  # type: ignore[attr-defined]

    def do_GET(self) -> None:
        self.handle_request(with_body=False)

    def do_HEAD(self) -> None:
        self.handle_request(with_body=False, send_body=False)

    def do_POST(self) -> None:
        self.handle_request(with_body=True)

    def do_PUT(self) -> None:
        self.handle_request(with_body=True)

    def do_PATCH(self) -> None:
        self.handle_request(with_body=True)

    def do_DELETE(self) -> None:
        self.handle_request(with_body=True)

    def do_OPTIONS(self) -> None:
        if should_proxy(self.path):
            self.handle_proxy(with_body=False)
            return
        self.send_response(HTTPStatus.NO_CONTENT)
        self.send_header("Access-Control-Allow-Origin", "*")
        self.send_header("Access-Control-Allow-Headers", "Content-Type")
        self.send_header("Access-Control-Allow-Methods", "GET, HEAD, POST, PUT, PATCH, DELETE, OPTIONS")
        self.end_headers()

    def handle_request(self, with_body: bool, send_body: bool = True) -> None:
        if should_proxy(self.path):
            self.handle_proxy(with_body=with_body, send_body=send_body)
            return

        local_file = resolve_local_file(self.config.editor_root, self.path)
        if local_file is None or not local_file.is_file():
            self.send_error_json(HTTPStatus.NOT_FOUND, "页面或资源不存在。")
            return

        if self.command not in {"GET", "HEAD"}:
            self.send_error_json(HTTPStatus.METHOD_NOT_ALLOWED, "本地静态资源只支持 GET/HEAD。")
            return

        content = local_file.read_bytes()
        self.send_response(HTTPStatus.OK)
        self.send_header("Content-Type", guess_content_type(local_file))
        self.send_header("Content-Length", str(len(content)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        if send_body:
            self.wfile.write(content)

    def handle_proxy(self, with_body: bool, send_body: bool = True) -> None:
        body = self.read_body() if with_body else None
        upstream_url = urljoin(self.config.upstream_base, self.path.lstrip("/"))
        headers = {
            key: value
            for key, value in self.headers.items()
            if key.lower() not in HOP_BY_HOP_HEADERS
        }
        headers.setdefault("Accept", "*/*")
        if body is not None:
            headers["Content-Length"] = str(len(body))

        request = Request(upstream_url, data=body, method=self.command, headers=headers)
        try:
            with urlopen(request, timeout=30) as response:
                payload = response.read()
                self.write_upstream_response(response.status, response.headers.items(), payload, send_body)
        except HTTPError as error:
            payload = error.read()
            self.write_upstream_response(error.code, error.headers.items(), payload, send_body)
        except URLError as error:
            self.send_error_json(HTTPStatus.BAD_GATEWAY, f"转发到上游失败: {error.reason}")
        except Exception as error:  # pragma: no cover - defensive path
            self.send_error_json(HTTPStatus.BAD_GATEWAY, f"转发到上游失败: {error}")

    def read_body(self) -> bytes:
        length = int(self.headers.get("Content-Length", "0") or "0")
        return self.rfile.read(length) if length > 0 else b""

    def write_upstream_response(
        self,
        status_code: int,
        headers: Iterable[tuple[str, str]],
        payload: bytes,
        send_body: bool,
    ) -> None:
        self.send_response(status_code)
        has_content_type = False
        for key, value in headers:
            lower = key.lower()
            if lower in HOP_BY_HOP_HEADERS:
                continue
            if lower == "content-type":
                has_content_type = True
            self.send_header(key, value)
        if not has_content_type:
            self.send_header("Content-Type", "application/octet-stream")
        self.send_header("Content-Length", str(len(payload)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        if send_body and payload:
            self.wfile.write(payload)

    def send_error_json(self, status: HTTPStatus, message: str) -> None:
        payload = json.dumps({"message": message}, ensure_ascii=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(payload)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        if self.command != "HEAD":
            self.wfile.write(payload)

    def log_message(self, format: str, *args: object) -> None:
        sys.stdout.write("[%s] %s\n" % (self.log_date_time_string(), format % args))
        sys.stdout.flush()


class ProxyServer(ThreadingHTTPServer):
    def __init__(self, server_address: tuple[str, int], handler_cls: type[BaseHTTPRequestHandler], config: ProxyConfig):
        super().__init__(server_address, handler_cls)
        self.config = config


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="本地启动 FlowBot 外部远程编辑页，并把 /api 请求转发到手机端远程服务。",
    )
    parser.add_argument(
        "--upstream",
        required=True,
        help="手机端远程服务地址，例如 http://192.168.1.8:8787",
    )
    parser.add_argument(
        "--host",
        default="127.0.0.1",
        help="本地监听地址，默认 127.0.0.1",
    )
    parser.add_argument(
        "--port",
        type=int,
        default=8790,
        help="本地监听端口，默认 8790",
    )
    parser.add_argument(
        "--editor-root",
        default=str(DEFAULT_EDITOR_ROOT),
        help="本地外部编辑页面目录，默认指向 src/FlowBot.App/Resources/Raw",
    )
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    editor_root = Path(args.editor_root).resolve()
    if not editor_root.is_dir():
        print(f"编辑器目录不存在: {editor_root}", file=sys.stderr)
        return 1

    try:
        upstream_base = normalize_upstream(args.upstream)
    except ValueError as error:
        print(str(error), file=sys.stderr)
        return 1

    config = ProxyConfig(
        upstream_base=upstream_base,
        editor_root=editor_root,
        listen_host=args.host,
        listen_port=args.port,
    )

    with ProxyServer((config.listen_host, config.listen_port), ProxyHandler, config) as server:
        print(f"FlowBot 外部编辑代理已启动: http://{config.listen_host}:{config.listen_port}/")
        print(f"API 上游地址: {config.upstream_base}")
        print(f"本地页面目录: {config.editor_root}")
        print("按 Ctrl+C 停止服务。")
        try:
            server.serve_forever()
        except KeyboardInterrupt:
            print("\n正在停止服务...")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
