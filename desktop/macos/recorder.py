"""Configuration and process control for the macOS desktop client."""
from __future__ import annotations

import configparser
import os
from pathlib import Path
import queue
import re
import shutil
import signal
import subprocess
import sys
import tempfile
import threading
from dataclasses import dataclass
from urllib.parse import urlsplit

ENCODING = "utf-8-sig"
RECORD = "录制设置"
FORMAT = "视频保存格式ts|mkv|flv|mp4|mp3音频|m4a音频"
QUALITY = "原画|超清|高清|标清|流畅"
LOCATION = "直播保存路径(不填则默认)"
SEGMENT = "分段录制是否开启"
DURATION = "视频分段时间(秒)"
INTERVAL = "循环时间(秒)"
CONVERT = "录制完成后自动转为mp4格式"
QUALITIES = ("原画", "蓝光", "超清", "高清", "标清", "流畅")
FORMATS = ("TS", "MKV", "MP4", "FLV", "MP3音频", "M4A音频")
ROOT = Path(__file__).resolve().parents[2]
RESOURCES = Path(getattr(sys, "_MEIPASS", ROOT))


def data_directory():
    return Path.home() / "Library/Application Support/QingLu"


def dependency_env():
    env = dict(os.environ)
    dirs = ("/opt/homebrew/bin", "/usr/local/bin", "/opt/local/bin", "/usr/bin", "/bin")
    env["PATH"] = os.pathsep.join((*dirs, env.get("PATH", "")))
    env["PYTHONUNBUFFERED"] = "1"
    env["PYTHONIOENCODING"] = "utf-8"
    return env


def initialize(root):
    root.mkdir(parents=True, exist_ok=True)
    (root / "config").mkdir(exist_ok=True)
    (root / "downloads").mkdir(exist_ok=True)
    for name in ("config.ini", "URL_config.ini"):
        target = root / "config" / name
        if not target.exists():
            data = (RESOURCES / "desktop/defaults" / name).read_bytes()
            try:
                with target.open("xb") as handle:
                    handle.write(data)
            except FileExistsError:
                pass


def atomic_save(path, original, desired):
    if path.read_bytes() != original:
        raise OSError("配置已被其他进程更新，请刷新后重试。")
    if desired == original:
        return
    previous = path.with_suffix(".bak")
    with tempfile.NamedTemporaryFile(dir=path.parent, prefix=".qinglu-", delete=False) as temp:
        pending = Path(temp.name)
        try:
            temp.write(desired)
            temp.flush()
            os.fsync(temp.fileno())
            if path.read_bytes() != original:
                raise OSError("配置已被其他进程更新，请刷新后重试。")
            previous.write_bytes(original)
            temp.close()
            os.replace(pending, path)
        finally:
            pending.unlink(missing_ok=True)


def config(path):
    prefs = configparser.RawConfigParser()
    prefs.read(path, encoding=ENCODING)
    return prefs


@dataclass(frozen=True)
class Room:
    address: str
    name: str = ""
    quality: str = ""
    enabled: bool = True

    @property
    def key(self):
        url = urlsplit(self.address)
        return (url.netloc.lower(), url.path.rstrip("/"), url.query)

    @property
    def subtitle(self):
        url = urlsplit(self.address)
        return url.hostname + ("/…/" + url.path.rsplit(".", 1)[-1].upper()
                               if url.path.lower().endswith((".flv", ".m3u8"))
                               else url.path)

    def line(self):
        return ("#" if not self.enabled else "") + (self.quality + "," if self.quality else "") + self.address + (
            ",主播: " + self.name if self.name else "")


def parse_room(line, shared=False):
    value = line.strip()
    enabled = not value.startswith("#")
    value = value.lstrip("#").strip()
    if not value or value.startswith(";"):
        raise ValueError("直播间地址为空。")
    if shared and not value.startswith(("http://", "https://", *QUALITIES)):
        match = re.search(r'https?://[^\s,，。！？《》<>“”"]+', value)
        if match:
            value = match.group().rstrip(")）")
    fields = re.split("[,，]", value)
    quality = fields.pop(0).strip() if fields[0].strip() in QUALITIES else ""
    if len(fields) not in (1, 2):
        raise ValueError("每行只能有一个链接，名称不能包含逗号。")
    address = fields[0].strip()
    if "://" not in address:
        address = "https://" + address
    url = urlsplit(address)
    if (url.scheme not in ("http", "https") or not url.hostname or url.username is not None
            or not (url.path.strip("/") or url.query) or re.search(r'[\s"<>\\|]', address)
            or "." not in url.hostname and ":" not in url.hostname and url.hostname != "localhost"):
        raise ValueError("请输入有效的直播间链接。")
    if url.hostname == "www.douyin.com":
        match = re.fullmatch(r"/(?:follow/)?live/([a-zA-Z0-9_-]+)/?", url.path)
        if match:
            address = "https://live.douyin.com/" + match[1]
    if url.hostname == "live.douyin.com":
        address = "https://live.douyin.com" + url.path.rstrip("/")
    name = re.sub(r"^主播\s*[:：]\s*", "", fields[1].strip()) if len(fields) == 2 else ""
    if re.search(r"[,，|\r\n]", name):
        raise ValueError("名称不能有逗号、竖线或换行。")
    return Room(address, name, quality, enabled)


def room_list(raw):
    lines = raw.decode(ENCODING).splitlines()
    rooms = {}
    for index, line in enumerate(lines):
        try:
            rooms[index] = parse_room(line)
        except ValueError:
            continue
    return lines, rooms


class Engine:
    def __init__(self, root):
        self.root = root
        self.process = None
        self.events = queue.SimpleQueue()
        self.stopping = False

    def start(self):
        if self.process is not None:
            return
        env = dependency_env()
        missing = [name for name in ("ffmpeg", "node") if not shutil.which(name, path=env["PATH"])]
        if missing:
            raise RuntimeError("缺少 " + "、".join(missing) + "。请在终端执行 brew install ffmpeg node。")
        if hasattr(sys, "frozen"):
            command = [sys.executable, "--engine", str(self.root)]
        else:
            command = [sys.executable, "-u", str(Path(__file__).with_name("app.py")), "--engine", str(self.root)]
        self.stopping = False
        process = subprocess.Popen(command, cwd=self.root, env=env, start_new_session=True,
                                   stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                                   stderr=subprocess.STDOUT, encoding="utf-8", errors="replace", bufsize=1)
        self.process = process
        threading.Thread(target=self._read, args=(process,), daemon=True).start()

    def _read(self, process):
        with process.stdout:
            for line in process.stdout:
                self.events.put(("line", re.sub(r"\x1b\[[0-9;?]*[A-Za-z]", "", line).strip()))
        self.events.put(("exit", process.wait()))

    def stop(self):
        if self.process is not None:
            try:
                os.killpg(self.process.pid, signal.SIGINT)
            except ProcessLookupError:
                pass
            self.stopping = True


def run_engine(root):
    # The upstream engine uses argv[0] for mutable files. Resources are in the .app.
    if not getattr(sys, "frozen", False):
        sys.path.insert(0, str(ROOT))
    sys.argv[:] = [str(root / "recorder.py")]
    os.chdir(root)
    os.environ.update(dependency_env())
    if sys.stdout is None:
        sys.stdout = os.fdopen(1, "w", encoding="utf-8", buffering=1, closefd=False)
    if sys.stderr is None:
        sys.stderr = os.fdopen(2, "w", encoding="utf-8", buffering=1, closefd=False)
    if any(not shutil.which(name) for name in ("ffmpeg", "node")):
        print("录制引擎需要 FFmpeg 和 Node.js。", file=sys.stderr)
        return 2
    stream = sys.stdout
    if stream is not None and hasattr(stream, "reconfigure"):
        stream.reconfigure(line_buffering=True)
    try:
        import main  # Starts the upstream recorder.
    except KeyboardInterrupt:
        return 0
    return 0
