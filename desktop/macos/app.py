"""Desktop control surface for the macOS recording engine."""
import io
from pathlib import Path
import queue
import re
import subprocess
import sys
import tkinter as tk
from dataclasses import replace
from tkinter import filedialog, messagebox, simpledialog, ttk

from recorder import (
    CONVERT, DURATION, ENCODING, FORMAT, FORMATS, INTERVAL, LOCATION, QUALITIES, QUALITY,
    RECORD, SEGMENT, Engine, atomic_save, config, data_directory, initialize, parse_room, room_list, run_engine,
)

BG = "#f3f5fb"
INK = "#1b2744"
ACCENT = "#455ceb"
MEDIA = {".mp4", ".ts", ".mkv", ".flv", ".mp3", ".m4a", ".mov", ".webm"}


class App:
    def __init__(self, window, directory):
        self.window = window
        self.directory = directory
        self.urls = directory / "config/URL_config.ini"
        self.ini = directory / "config/config.ini"
        self.engine = Engine(directory)
        initialize(directory)
        self.status_by_room = {}
        self.engine_order = []
        self.exiting = False
        window.title("轻录直播助手")
        window.geometry("1030x680")
        window.minsize(800, 560)
        window.configure(background=BG)
        window.protocol("WM_DELETE_WINDOW", self.close)
        self.style()
        self.layout()
        self.refresh()
        self.poll()

    def style(self):
        style = ttk.Style()
        style.theme_use("clam")
        style.configure(".", background=BG, foreground=INK, font=("Helvetica Neue", 13))
        style.configure("TButton", padding=(12, 7), background="white", relief="flat")
        style.map("TButton", background=[("active", "#e4ebfa")])
        style.configure("Accent.TButton", background=ACCENT, foreground="white")
        style.map("Accent.TButton", background=[("active", "#3249c9")])
        style.configure("TEntry", padding=6, fieldbackground="white")
        style.configure("Treeview", rowheight=40, background="white", fieldbackground="white", borderwidth=0)
        style.configure("Treeview.Heading", padding=(10, 10), background="#e6ecfb")
        style.configure("TNotebook.Tab", padding=(16, 9))
        style.map("TNotebook.Tab", background=[("selected", "#e0e8ff")], foreground=[("selected", "#2842cb")])

    def layout(self):
        root = ttk.Frame(self.window, padding=(24, 19))
        root.pack(fill="both", expand=True)
        tk.Label(root, text="轻录  ·  直播录制助手", fg=INK, bg=BG, font=("Helvetica Neue", 24, "bold")).pack(anchor="w", pady=(0, 15))
        self.tabs = ttk.Notebook(root)
        self.tabs.pack(fill="both", expand=True)
        watch, media, settings, log = (ttk.Frame(self.tabs, padding=10) for _ in range(4))
        for pane, label in zip((watch, media, settings, log), ("直播监控", "录制文件", "录制设置", "运行日志")):
            self.tabs.add(pane, text=label)
        hero = tk.Frame(watch, background="#e4ebff", padx=18, pady=13)
        hero.pack(fill="x", pady=(0, 10))
        self.banner = tk.StringVar(value="监控未启动")
        tk.Label(hero, textvariable=self.banner, foreground=INK, background="#e4ebff",
                 font=("Helvetica Neue", 19, "bold")).pack(side="left")
        self.start = ttk.Button(hero, text="开始监控", style="Accent.TButton", command=self.toggle_engine)
        self.start.pack(side="right")
        bar = ttk.Frame(watch)
        bar.pack(fill="x", pady=(0, 9))
        self.address = ttk.Entry(bar)
        self.address.pack(side="left", fill="x", expand=True)
        self.address.bind("<Return>", lambda _: self.add_line())
        ttk.Label(bar, text="直播间链接").pack(side="left", before=self.address, padx=(0, 7))
        ttk.Button(bar, text="添加链接", command=self.add_line).pack(side="left", padx=6)
        ttk.Button(bar, text="导入 TXT / INI", command=self.import_file).pack(side="left")
        self.room_tree = self.table(watch, (("room", "直播间", 430), ("state", "状态", 110),
                                            ("quality", "画质", 80), ("enabled", "启用", 70)))
        self.room_tree.bind("<Double-1>", lambda _: self.edit())
        footer = ttk.Frame(watch)
        footer.pack(fill="x", pady=(10, 0))
        for label, action in (("启用 / 停用", self.toggle_room), ("编辑", self.edit), ("移除", self.remove), ("刷新", self.refresh)):
            ttk.Button(footer, text=label, command=action).pack(side="left", padx=(0, 6))
        self.media = self.table(media, (("file", "文件", 540), ("format", "格式", 85), ("size", "大小", 105)))
        self.media.bind("<Double-1>", lambda _: self.open_file())
        media_footer = ttk.Frame(media)
        media_footer.pack(fill="x", pady=8)
        for label, action in (("播放", self.open_file), ("在 Finder 中定位", lambda: self.open_file(True)),
                              ("打开录制目录", self.open_destination), ("刷新", self.scan_files)):
            ttk.Button(media_footer, text=label, command=action).pack(side="left", padx=(0, 8))
        self.tabs.bind("<<NotebookTabChanged>>", lambda _: self.scan_files() if self.tabs.index("current") == 1 else None)
        self.settings(settings)
        self.log_text = tk.Text(log, padx=12, pady=10, relief="flat", wrap="word", state="disabled",
                                background="white", foreground=INK, font=("Menlo", 12))
        self.log_text.pack(fill="both", expand=True)
        ttk.Button(log, text="打开日志目录", command=self.open_logs).pack(anchor="w", pady=8)

    def table(self, parent, columns):
        panel = ttk.Frame(parent)
        panel.pack(fill="both", expand=True)
        tree = ttk.Treeview(panel, columns=[col for col, _, _ in columns], show="headings", selectmode="browse")
        for i, (col, name, width) in enumerate(columns):
            tree.heading(col, text=name, anchor="w")
            tree.column(col, width=width, minwidth=62, stretch=i == 0)
        scroll = ttk.Scrollbar(panel, orient="vertical", command=tree.yview)
        tree.configure(yscrollcommand=scroll.set)
        scroll.pack(side="right", fill="y")
        tree.pack(side="left", fill="both", expand=True)
        return tree

    def refresh(self):
        try:
            self.raw = self.urls.read_bytes()
            self.lines, self.rooms = room_list(self.raw)
            self.prefs = config(self.ini)
            self.update_table()
        except (OSError, ValueError) as error:
            self.error(error)

    def update_table(self):
        old = self.room_tree.selection()
        self.room_tree.delete(*self.room_tree.get_children())
        for index, item in self.rooms.items():
            state = ("已停用" if not item.enabled else "待启动" if self.engine.process is None
                     else self.status_by_room.get(item.key, "等待检测"))
            self.room_tree.insert("", "end", iid=str(index), values=(item.name or item.subtitle, state,
                item.quality or self.prefs.get(RECORD, QUALITY, fallback="原画"), "是" if item.enabled else "否"))
        if old and self.room_tree.exists(old[0]):
            self.room_tree.selection_set(old[0])

    def selected(self):
        selection = self.room_tree.selection()
        return int(selection[0]) if selection else None

    def save_rooms(self, lines):
        atomic_save(self.urls, self.raw, ("\n".join(lines) + ("\n" if lines else "")).encode(ENCODING))
        self.refresh()

    def import_lines(self, content):
        lines = self.lines.copy()
        seen = {room.key for room in self.rooms.values()}
        added = duplicate = invalid = 0
        for line in content.splitlines():
            if not line.strip():
                continue
            try:
                room = parse_room(line.lstrip("\ufeff"), shared=True)
            except ValueError:
                invalid += 1
                continue
            if room.key in seen:
                duplicate += 1
                continue
            seen.add(room.key)
            lines.append(room.line())
            added += 1
        if added:
            self.save_rooms(lines)
        self.note(f"导入结果  ·  新增 {added}，重复 {duplicate}，无效 {invalid}")
        return added, duplicate, invalid

    def add_line(self):
        value = self.address.get().strip() or simpledialog.askstring("添加直播间", "粘贴直播间链接或分享文字", parent=self.window)
        if not value:
            return
        try:
            count, dupe, invalid = self.import_lines(value)
            if not count:
                raise ValueError("该直播间已存在。" if dupe else "未识别到直播间链接。")
            self.address.delete(0, "end")
        except (OSError, ValueError) as exc:
            self.error(exc)

    def import_file(self):
        selected = filedialog.askopenfilename(parent=self.window, filetypes=[("地址列表", "*.txt *.ini")])
        if not selected:
            return
        try:
            with open(selected, encoding=ENCODING) as source:
                content = source.read(2_000_001)
            if len(content) > 2_000_000 or "[Cookie]" in content or "[录制设置]" in content:
                raise ValueError("请选择 2 MB 以内的直播间地址列表。")
            added, repeated, invalid = self.import_lines(content)
            messagebox.showinfo("导入结果", f"新增 {added} 个，重复 {repeated} 个，无效 {invalid} 行。", parent=self.window)
        except (OSError, ValueError) as exc:
            self.error(exc)

    def toggle_room(self):
        index = self.selected()
        if index is None:
            return
        old = self.rooms[index]
        if old.enabled and self.engine.process is not None:
            if not messagebox.askokcancel("停用", "如正在录制，此操作会结束该路录制。", parent=self.window):
                return
        lines = self.lines.copy()
        lines[index] = replace(old, enabled=not old.enabled).line()
        try:
            self.save_rooms(lines)
        except OSError as exc:
            self.error(exc)

    def edit(self):
        index = self.selected()
        if index is None:
            return
        old = self.rooms[index]
        text = simpledialog.askstring("编辑直播间", "格式为 画质,直播间地址,主播: 名称",
                                      initialvalue=old.line().lstrip("#"), parent=self.window)
        if not text:
            return
        try:
            room = parse_room(text)
            if self.engine.process is not None and room.address != old.address:
                raise ValueError("请停止监控后再修改地址。")
            if any(room.key == entry.key for row, entry in self.rooms.items() if row != index):
                raise ValueError("该地址已在列表中。")
            lines = self.lines.copy()
            lines[index] = replace(room, enabled=old.enabled).line()
            self.save_rooms(lines)
        except (OSError, ValueError) as exc:
            self.error(exc)

    def remove(self):
        index = self.selected()
        if index is None:
            return
        if self.engine.process is not None:
            self.error("请停止监控后再移除直播间。")
            return
        if messagebox.askokcancel("移除直播间", "将从监控列表移除选中的地址。", parent=self.window):
            try:
                self.save_rooms([entry for n, entry in enumerate(self.lines) if n != index])
            except OSError as exc:
                self.error(exc)

    def toggle_engine(self):
        if self.engine.process is not None:
            if not self.engine.stopping:
                self.engine.stop()
                self.banner.set("正在停止…")
                self.start.state(["disabled"])
            return
        try:
            self.refresh()
            if not any(room.enabled for room in self.rooms.values()):
                raise ValueError("请先启用至少一个直播间。")
            self.destination().mkdir(parents=True, exist_ok=True)
            self.engine.start()
            self.banner.set("正在启动…")
            self.start.configure(text="停止监控")
            self.engine_order.clear()
            self.status_by_room.clear()
            self.update_table()
        except (OSError, RuntimeError, ValueError) as exc:
            self.error(exc)

    def poll(self):
        dirty = False
        try:
            while True:
                kind, value = self.engine.events.get_nowait()
                if kind == "exit":
                    self.note("监控已停止。" if self.engine.stopping else f"引擎已退出（{value}）。")
                    self.engine.process = None
                    self.engine.stopping = False
                    self.start.configure(text="开始监控")
                    self.start.state(["!disabled"])
                    self.banner.set("监控未启动")
                    if self.exiting:
                        self.window.destroy()
                        return
                    dirty = True
                else:
                    dirty |= self.recording_line(value)
        except queue.Empty:
            pass
        if dirty:
            self.update_table()
        self.window.after(350, self.poll)

    def recording_line(self, line):
        address = re.match(r"^(?:新增|传入)地址[:：]\s*(https?://\S+)", line)
        if address:
            try:
                key = parse_room(address[1]).key
            except ValueError:
                return False
            if key not in self.engine_order:
                self.engine_order.append(key)
            if not self.engine.stopping:
                self.banner.set("监控运行中")
            return True
        event = re.match(r"^序号(\d+)\s+(.+?)(?:\[[^]]*\])?\s+(等待直播|正在直播中|正在录制中|直播录制完成|直播录制出错|网址内容获取失败)", line)
        if event:
            direct = next((room.key for room in self.rooms.values() if room.name and room.name == event[2]), None)
            number = int(event[1]) - 1
            key = direct or (self.engine_order[number] if 0 <= number < len(self.engine_order) else None)
            if key:
                labels = dict(等待直播="未开播", 正在直播中="直播中", 正在录制中="录制中", 直播录制完成="等待检测",
                              直播录制出错="录制出错", 网址内容获取失败="重试中")
                status = labels[event[3]]
                if status != self.status_by_room.get(key):
                    self.status_by_room[key] = status
                    self.note(status + ("  ·  " + event[2] if event[3] != "网址内容获取失败" else ""))
                    return True
        if "未知链接" in line:
            self.note("引擎跳过了无法识别的直播间链接。")
        return False

    def settings(self, panel):
        prefs = config(self.ini)
        self.ini_snapshot = self.ini.read_bytes()
        self.fields = {}
        settings = (
            ("默认画质", QUALITY, "原画", QUALITIES), ("格式", FORMAT, "ts", ()),
            ("检测间隔（秒）", INTERVAL, "120", ()), ("分段录制", SEGMENT, "是", ("是", "否")),
            ("分段时长（秒）", DURATION, "1800", ()), ("自动转 MP4", CONVERT, "是", ("是", "否")),
            ("录制目录", LOCATION, "", ()),
        )
        for row, (label, key, fallback, values) in enumerate(settings):
            var = tk.StringVar(value=prefs.get(RECORD, key, fallback=fallback))
            if key == FORMAT:
                var.set(var.get().upper())
                values = FORMATS
            self.fields[key] = var
            ttk.Label(panel, text=label).grid(row=row, column=0, sticky="w", padx=(0, 17), pady=6)
            field = (ttk.Combobox(panel, textvariable=var, values=values, state="readonly") if values else
                     ttk.Entry(panel, textvariable=var))
            field.grid(row=row, column=1, sticky="ew", pady=5)
        panel.columnconfigure(1, weight=1)
        self.cookie = ttk.Entry(panel, show="●")
        ttk.Label(panel, text="抖音 Cookie（可替换）").grid(row=7, column=0, sticky="w", pady=7)
        self.cookie.grid(row=7, column=1, sticky="ew")
        ttk.Button(panel, text="打开配置目录", command=lambda: self.open_path(self.ini.parent)).grid(row=8, column=0, sticky="w", pady=9)
        ttk.Button(panel, text="保存设置", command=self.save_settings, style="Accent.TButton").grid(row=8, column=1, sticky="e", pady=9)

    def save_settings(self):
        try:
            prefs = config(self.ini)
            for key in (DURATION, INTERVAL):
                value = self.fields[key].get().strip()
                if not value.isdecimal() or not 1 <= int(value) <= 864000:
                    raise ValueError("检测间隔和分段时长应在 1 至 864000 秒之间。")
            for key, field in self.fields.items():
                prefs.set(RECORD, key, field.get().strip())
            if self.cookie.get().strip():
                prefs.set("Cookie", "抖音cookie", self.cookie.get().strip())
            buffer = io.StringIO()
            prefs.write(buffer)
            atomic_save(self.ini, self.ini_snapshot, buffer.getvalue().encode(ENCODING))
            self.ini_snapshot = self.ini.read_bytes()
            self.cookie.delete(0, "end")
            self.refresh()
            messagebox.showinfo("录制设置", "已保存。重启监控后生效。", parent=self.window)
        except (OSError, ValueError) as exc:
            self.error(exc)

    def destination(self):
        value = self.prefs.get(RECORD, LOCATION, fallback="").strip()
        return self.directory / Path(value).expanduser() if value else self.directory / "downloads"

    def scan_files(self):
        self.media.delete(*self.media.get_children())
        self.media_paths = {}
        records = []
        for path in self.destination().rglob("*"):
            if path.suffix.lower() in MEDIA and path.is_file():
                try:
                    stat = path.stat()
                except OSError:
                    continue
                records.append((stat.st_mtime, path, stat.st_size))
        for index, (_, path, length) in enumerate(sorted(records, reverse=True)[:1000]):
            self.media_paths[str(index)] = path
            self.media.insert("", "end", iid=str(index), values=(path.name, path.suffix[1:].upper(),
                                                                f"{length / 1048576:.1f} MB"))

    def open_path(self, path, reveal=False):
        command = ["/usr/bin/open", "-R"] if reveal else ["/usr/bin/open"]
        subprocess.Popen([*command, str(path)])

    def open_destination(self):
        folder = self.destination()
        folder.mkdir(parents=True, exist_ok=True)
        self.open_path(folder)

    def open_logs(self):
        logs = self.directory / "logs"
        logs.mkdir(exist_ok=True)
        self.open_path(logs)

    def open_file(self, reveal=False):
        selection = self.media.selection()
        if selection:
            self.open_path(self.media_paths[selection[0]], reveal)

    def note(self, line):
        self.log_text.configure(state="normal")
        self.log_text.insert("end", line + "\n")
        if int(self.log_text.index("end-1c").split(".")[0]) > 600:
            self.log_text.delete("1.0", "2.0")
        self.log_text.see("end")
        self.log_text.configure(state="disabled")

    def error(self, error):
        messagebox.showerror("操作未完成", str(error), parent=self.window)

    def close(self):
        if self.engine.process is None:
            self.window.destroy()
        elif self.engine.stopping:
            self.exiting = True
        elif messagebox.askokcancel("停止并退出", "退出会停止本次监控和录制。", parent=self.window):
            self.exiting = True
            self.toggle_engine()


def main():
    if len(sys.argv) == 3 and sys.argv[1] == "--engine":
        return run_engine(Path(sys.argv[2]))
    window = tk.Tk()
    if len(sys.argv) == 3 and sys.argv[1] == "--ui-smoke":
        window.withdraw()
        app = App(window, Path(sys.argv[2]))
        window.update_idletasks()
        assert app.tabs.index("end") == 4
        assert not app.room_tree.get_children()
        window.destroy()
        return 0
    App(window, data_directory())
    window.mainloop()
    return 0


if __name__ == "__main__":
    sys.exit(main())
