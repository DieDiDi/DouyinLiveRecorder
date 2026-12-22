using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace QingLu
{
    internal sealed partial class StudioWindow
    {
        private void CreateTray()
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("打开轻录", null, delegate { RestoreWindow(); });
            trayToggle = new Forms.ToolStripMenuItem("开始监控");
            trayToggle.Click += delegate { RestoreWindow(); if (!modalLayer.IsVisible && loadFailure == null) ToggleEngine(); };
            menu.Items.Add(trayToggle);
            menu.Items.Add("打开录制目录", null, delegate { try { OpenDestination(); } catch (Exception ex) { RestoreWindow(); Report(ex); } });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出轻录", null, delegate { RestoreWindow(); Close(); });
            using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("QingLu.ico"))
                trayIcon = new Drawing.Icon(source, new Drawing.Size(32, 32));
            tray = new Forms.NotifyIcon { Icon = trayIcon, Text = "轻录直播助手", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e) { if (e.Button == Forms.MouseButtons.Left) RestoreWindow(); };
        }
        public void RestoreWindow()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Focus();
            if (loadFailure == null && page == 0) RefreshDashboard(true);
        }
        private void HideToTray()
        {
            if (tray == null) { WindowState = WindowState.Minimized; return; }
            Hide();
        }
        private void HandleClosing(object sender, CancelEventArgs e)
        {
            if (converting)
            {
                e.Cancel = true;
                Toast("正在另存 MP4，请等待转换完成再退出。", true);
                return;
            }
            if (exitConfirmed || checking) return;
            if (modalLayer.IsVisible) { CloseModal(); e.Cancel = true; return; }
            if (dirty) { e.Cancel = true; DiscardIfNeeded(delegate { Dispatcher.BeginInvoke(new Action(Close)); }); return; }
            if (!engine.Running) return;
            e.Cancel = true;
            if (engine.Stopping)
            {
                closeWhenDone = true;
                Toast("正在等待录制程序退出，完成后将自动关闭。");
                return;
            }
            var options = V.Note("当前仍在监控直播间。收起到托盘后会继续运行，退出则会停止所有由轻录启动的录制。");
            Modal("监控仍在运行", options, V.Row(
                V.Button("取消", null, CloseModal, "ghost").Space(0, 0, 8),
                V.Button("停止并退出", null, delegate { CloseModal(); StopEngine(true); }, "outline").Space(0, 0, 10),
                V.Button("收起到托盘", "tray", delegate { CloseModal(); HideToTray(); }, "primary")), 486);
        }

        private string Stamp()
        {
            string stamp = "";
            foreach (string file in new[] { urlPath, iniPath })
            {
                var info = new FileInfo(file);
                stamp += info.Exists ? info.Length + ":" + info.LastWriteTimeUtc.Ticks + "|" : "-";
            }
            return stamp;
        }
        private void LoadFiles()
        {
            try
            {
                var file = new TextConfig(urlPath);
                var prefs = new Ini(iniPath);
                var libraryPath = prefs.Destination(root);
                var list = Room.Load(file);
                string stamp = Stamp();
                if (!file.IsCurrent() || !prefs.File.IsCurrent()) throw new IOException("引擎正在更新配置，请稍后刷新。");
                settings = prefs;
                roomFile = file;
                rooms = list;
                destination = libraryPath;
                lastFileStamp = stamp;
                loadFailure = null;
            }
            catch (Exception ex)
            {
                loadFailure = "无法读取本地配置。" + ex.Message;
                if (destination == null) destination = Path.Combine(root, "downloads");
            }
        }
        private void Reload()
        {
            DiscardIfNeeded(delegate
            {
                LoadFiles();
                UpdateVolume();
                RenderPage();
                if (loadFailure == null) Toast("已刷新本地数据。");
            });
        }
        private void UpdateVolume()
        {
            freeSpace = -1;
            diskFraction = 0;
            driveLabel.Text = "录制空间";
            volumeText.Text = "暂时无法获取";
            try
            {
                string disk = Path.GetPathRoot(destination);
                if (!disk.StartsWith(@"\\"))
                {
                    var drive = new DriveInfo(disk);
                    long size = drive.TotalSize;
                    freeSpace = drive.AvailableFreeSpace;
                    diskFraction = size == 0 ? 0 : 1.0 - (double)freeSpace / size;
                    driveLabel.Text = drive.Name.Substring(0, 1) + " 盘空间";
                    volumeText.Text = "可用 " + Units.Bytes(freeSpace);
                }
                else volumeText.Text = "网络位置";
            }
            catch (Exception) { }
            volumeBar.Background = V.B(diskFraction > .96 ? "red" : "button");
            var track = volumeBar.Parent as Border;
            if (track != null) volumeBar.Width = Math.Max(0, track.ActualWidth * diskFraction);
        }
        private static void Explore(string path, bool select = false)
        {
            if (select && !File.Exists(path)) throw new FileNotFoundException("文件已被移动，请刷新列表。");
            if (!select && !Directory.Exists(path)) throw new DirectoryNotFoundException("未找到该文件夹，请检查保存路径。");
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            Process.Start(new ProcessStartInfo(explorer, (select ? "/select," : "") + "\"" + Path.GetFullPath(path) + "\"") { UseShellExecute = false });
        }
        private void OpenDestination()
        {
            if (!Directory.Exists(destination) && settings != null && settings.Get(Ini.Location).Length == 0) Directory.CreateDirectory(destination);
            Explore(destination);
        }
        private void ToggleEngine()
        {
            if (engine.Running)
            {
                if (engine.Stopping && (DateTime.Now - engine.StopRequested).TotalSeconds < 10) return;
                if (feed.Active > 0)
                    Confirm("停止监控并结束当前录制？", "有 " + feed.Active + " 个直播间正在录制。将发送 Ctrl+C 并等待文件写入完成。手动停止可能保留 TS 文件。", "停止监控", delegate { StopEngine(false); }, true);
                else StopEngine(false);
                return;
            }
            DiscardIfNeeded(StartChecks);
        }
        private void StartChecks()
        {
            LoadFiles();
            if (loadFailure != null) { RenderPage(); return; }
            if (Engine.AlreadyRunning(root)) { Toast("已检测到独立运行的录制程序。请在原窗口按 Ctrl+C 结束后再试。", true); return; }
            var enabled = rooms.Where(r => r.Enabled).ToList();
            if (rooms.Count == 0) { EditRoom(null); return; }
            if (enabled.Count == 0) { Toast("请先启用至少一个直播间。", true); return; }
            if (enabled.Any(r => r.Platform == "其他平台")) { Toast("存在引擎无法识别的地址，请编辑或停用后再启动。", true); return; }
            if (rooms.GroupBy(r => r.Key).Any(g => g.Count() > 1)) { Toast("列表中有重复的直播间，请移除重复项后再启动。", true); return; }
            try
            {
                settings.Validate();
                UpdateVolume();
                if (freeSpace >= 0 && freeSpace < Ini.DiskLimit(settings.Get(Ini.Reserve, "1")) * 1073741824d)
                    throw new IOException("可用空间低于录制预留值，请清理空间或调整保存路径。");
            }
            catch (Exception ex) { Report(ex); return; }
            var replacements = enabled.Where(r => r.Url != r.Effective).ToArray();
            var notes = new List<string>();
            if (replacements.Length > 0) notes.Add("有 " + replacements.Length + " 条抖音地址需要转换为 live.douyin.com 标准直播间链接。确认后将备份原列表，再更新这些地址。");
            if (settings.Yes(Ini.Script)) notes.Add("现有配置已开启录制后执行自定义脚本。请确认你信任配置中的命令。");
            if (settings.Yes(Ini.NotifyOnly, false, Ini.Push)) notes.Add("仅推送模式已开启，监控时不会保存录像。");
            if (notes.Count > 0)
                Confirm("启动前确认", String.Join("\n\n", notes), "确认并启动", delegate { StartEngine(replacements); }, false);
            else StartEngine(replacements);
        }
        private void StartEngine(Room[] replace)
        {
            if (!roomFile.IsCurrent() || !settings.File.IsCurrent()) { Toast("配置已更新，请刷新后再启动。", true); return; }
            Directory.CreateDirectory(destination);
            if (replace.Length > 0)
            {
                var changed = new TextConfig(urlPath);
                foreach (var room in replace)
                {
                    if (changed.Lines[room.Line] != room.Original) throw new IOException("地址列表已更新，请刷新后再试。");
                    changed.Lines[room.Line] = room.Original.Replace(room.Url, room.Effective);
                }
                changed.Save();
                LoadFiles();
                if (loadFailure != null) { RenderPage(); return; }
            }
            feed.Reset();
            closeWhenDone = false;
            engine.Start(root);
            feed.Log("已启动独立录制引擎，正在读取本地配置。");
            page = 0;
            roomFilter = 0;
            RenderPage();
            UpdateTray();
        }
        private void StopEngine(bool quit)
        {
            try
            {
                engine.Stop();
                closeWhenDone = quit;
                feed.Log("已发送停止指令，正在等待录制引擎安全退出。");
                if (page == 0) RefreshDashboard(true);
                UpdateTray();
            }
            catch (Exception ex) { Report(ex); }
        }
        private void UpdateTray()
        {
            if (runningLabel != null)
            {
                V.Show(runningLabel, engine.Running && page != 0);
                runningLabelText.Text = engine.Stopping ? "正在停止监控" :
                    !feed.Loaded ? "正在启动监控" : feed.Active > 0 ? "监控中  ·  " + feed.Active + " 个直播间正在录制" : "监控中";
            }
            if (tray == null) return;
            string caption = !engine.Running ? "监控未启动" : engine.Stopping ? "正在停止" : "监控中 · " + feed.Active + " 个录制中";
            string text = "轻录  |  " + caption;
            if (tray.Text != text) tray.Text = text;
            trayToggle.Enabled = !engine.Running || !engine.Stopping;
            trayToggle.Text = engine.Running ? "停止监控" : "开始监控";
        }
        private void Tick()
        {
            ticks++;
            if (engine.Running)
            {
                if (!engine.Stopping)
                    foreach (var line in engine.ReadNew()) feed.Consume(line, rooms);
                int code;
                bool expected = engine.Stopping, low = feed.LowDisk;
                if (engine.Finished(out code))
                {
                    feed.Reset();
                    var message = expected ? "监控已停止。" : low ? "录制空间不足，引擎已退出。" : "引擎已退出，返回码 " + code + "。请检查配置和运行日志。";
                    feed.Log(message, expected ? Severity.Success : Severity.Error);
                    Toast(message, !expected);
                    if (closeWhenDone) { exitConfirmed = true; Close(); return; }
                }
            }
            if (ticks % 7 == 0 && !dirty && !modalLayer.IsVisible)
            {
                string next = Stamp();
                if (lastFileStamp != next)
                {
                    LoadFiles();
                    if (loadFailure == null) { UpdateVolume(); RenderPage(); }
                }
            }
            if (ticks % 22 == 0) UpdateVolume();
            if (ticks % 33 == 0 && page == 1 && IsVisible && engine.Running && !modalLayer.IsVisible && loadFailure == null)
                ScanMedia(true);
            bool changed = lastRevision != feed.Revision;
            if (changed || ticks % 7 == 0) UpdateTray();
            if (page == 0 && loadFailure == null && IsVisible && (changed || engine.Running)) RefreshDashboard(changed);
            if (page == 2 && loadFailure == null && lastLogRevision != feed.LogRevision)
            {
                FillJournal();
                lastLogRevision = feed.LogRevision;
            }
            lastRevision = feed.Revision;
        }
    }
}
