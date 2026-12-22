using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QingLu
{
    internal sealed class Media
    {
        public string PathName, Name, Group, Format;
        public long Size;
        public DateTime Updated;
        public bool Audio;
        public static bool Eligible(string path)
        {
            return new[] { ".mp4", ".flv", ".ts", ".mkv", ".webm", ".mov", ".mp3", ".m4a", ".aac", ".wav" }
                .Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
        }
        public static List<Media> Scan(string root, CancellationToken cancel, out int inaccessible)
        {
            inaccessible = 0;
            var items = new List<Media>();
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                string folder = stack.Pop();
                cancel.ThrowIfCancellationRequested();
                try
                {
                    foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                    {
                        cancel.ThrowIfCancellationRequested();
                        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        if (entry is DirectoryInfo) stack.Push(entry.FullName);
                        else if (Eligible(entry.Name))
                        {
                            var info = (FileInfo)entry;
                            string ext = info.Extension.Substring(1).ToUpperInvariant();
                            string group = folder.Substring(Math.Min(root.Length, folder.Length)).Trim('\\', '/');
                            items.Add(new Media { Name = info.Name, Format = ext, PathName = info.FullName, Size = info.Length,
                                Audio = ext == "MP3" || ext == "M4A" || ext == "AAC" || ext == "WAV",
                                Updated = info.LastWriteTime, Group = group.Length == 0 ? "根目录" : group.Replace("\\", "  /  ") });
                        }
                    }
                }
                catch (UnauthorizedAccessException) { inaccessible++; }
                catch (IOException) { inaccessible++; }
            }
            return items.OrderByDescending(m => m.Updated).ToList();
        }

        public string Probe(string root)
        {
            var probeExe = Dependencies.Find(root, "ffprobe");
            if (probeExe == null) return "缺少 ffprobe，请安装完整版 FFmpeg。";
            var start = new ProcessStartInfo(probeExe,
                "-v error -protocol_whitelist file -show_entries stream=codec_name,width,height:format=duration -of default=noprint_wrappers=1 \"" + PathName + "\"")
            { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            using (var probe = Process.Start(start))
            {
                var read = probe.StandardOutput.ReadToEndAsync();
                if (!probe.WaitForExit(6000)) { probe.Kill(); return "读取超时"; }
                if (probe.ExitCode != 0) return "文件尚未就绪或暂时无法识别";
                var lines = read.Result.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var codecs = lines.Where(l => l.StartsWith("codec_name=")).Select(l => l.Substring(11).ToUpperInvariant()).Distinct().Take(4);
                var parts = new List<string>();
                Func<string,string> get = k => (lines.FirstOrDefault(l => l.StartsWith(k + "=")) ?? "").Split('=').Last();
                double duration;
                if (Double.TryParse(get("duration"), NumberStyles.Float, CultureInfo.InvariantCulture, out duration) && duration >= 0 && duration < 86400000)
                    parts.Add(Units.Elapsed(TimeSpan.FromSeconds(duration)));
                if (get("width") != "" && get("height") != "") parts.Add(get("width") + " × " + get("height"));
                parts.AddRange(codecs);
                return parts.Count == 0 ? "无法读取媒体信息" : String.Join("    ·    ", parts);
            }
        }
    }

    internal sealed partial class StudioWindow
    {
        private const string FileColumns = "3.2* .64* .94* 1.34* 112";
        private const int FilesPerPage = 40;
        private List<Media> recordings = new List<Media>();
        private CancellationTokenSource pendingScan;
        private StackPanel mediaBody;
        private ScrollViewer libraryScroll;
        private TextBlock mediaCount, mediaSummary;
        private Button prevMedia, nextMedia;
        private string mediaTerm = "";
        private int mediaKind, mediaPeriod, mediaPage, unavailable;
        private bool busy;

        private void Library()
        {
            var holder = V.Put(view, V.Grid("*", "a a *"));
            conversionState = V.T("正在转为 MP4…", 13, "blue");
            V.Show(conversionState, converting);
            var tools = V.Row(conversionState.Space(0, 0, 14), V.IconButton("cycle", "刷新文件列表", ScanMedia, 36).Space(0, 0, 10), V.Button("打开录制目录", "files", OpenDestination, "primary"));
            V.Put(holder, Header("录制文件", tools));
            var path = V.Grid("a * a");
            V.Put(path, V.Icon("files", 19, "blue").Space(0, 0, 10));
            var location = V.T(destination, 13, "body").Hint(destination);
            location.TextTrimming = TextTrimming.CharacterEllipsis;
            V.Put(path, location, 1);
            V.Put(path, V.Button("更改位置", "arrow", delegate { subPages[3] = 1; Go(3); }, "link", 32), 2);
            var address = V.Box(path, "tint", 11);
            address.Padding = new Thickness(17, 10, 9, 10);
            V.Put(holder, address.Space(0, 0, 0, 17), 0, 1);
            var table = V.Grid("*", "68 38 * 49");
            var toolbar = V.Put(table, V.Grid("a a * a").Space(19, 0, 19));
            var kind = V.Combo(new[] { "全部类型", "视频", "音频" }, "全部类型", 118);
            var period = V.Combo(new[] { "全部时间", "今天", "近 7 天", "近 30 天" }, "全部时间", 118);
            kind.SelectedIndex = mediaKind;
            period.SelectedIndex = mediaPeriod;
            kind.Height = period.Height = 35;
            kind.SelectionChanged += delegate { mediaKind = kind.SelectedIndex; mediaPage = 0; FillMedia(); };
            period.SelectionChanged += delegate { mediaPeriod = period.SelectedIndex; mediaPage = 0; FillMedia(); };
            V.Put(toolbar, kind);
            V.Put(toolbar, period.Space(10), 1);
            var search = V.Search("搜索主播、文件名", mediaTerm, delegate(string term) { mediaTerm = term; mediaPage = 0; FillMedia(); }, out searchInput);
            search.Width = 222;
            V.Put(toolbar, search, 3);
            var headings = V.Grid(FileColumns).Space(21, 0, 18);
            var labels = new[] { "文件名称", "格式", "大小", "修改时间", "操作" };
            for (int i = 0; i < labels.Length; i++) V.Put(headings, V.T(labels[i], 12, "muted").Space(i == 4 ? 39 : 0), i);
            V.Put(table, V.Box(headings, "soft", 0), 0, 1);
            mediaBody = V.Stack();
            libraryScroll = V.Scroll(mediaBody);
            var scroll = libraryScroll;
            scroll.ScrollChanged += delegate
            {
                headings.Margin = new Thickness(21, 0, 18 + Math.Max(0, scroll.ActualWidth - scroll.ViewportWidth), 0);
            };
            V.Put(table, libraryScroll, 0, 2);
            var bottom = V.Put(table, V.Grid("* a a").Space(20, 0, 14), 0, 3);
            V.Put(table, V.Rule().Align(HorizontalAlignment.Stretch, VerticalAlignment.Top), 0, 3);
            mediaCount = V.Put(bottom, V.T("", 12.5, "muted"));
            mediaSummary = V.Put(bottom, V.T("", 12.5, "muted").Space(0, 0, 14), 1);
            prevMedia = V.Button("上一页", null, delegate { mediaPage--; FillMedia(); }, "link", 32);
            nextMedia = V.Button("下一页", null, delegate { mediaPage++; FillMedia(); }, "link", 32);
            V.Put(bottom, V.Row(prevMedia, nextMedia), 2);
            V.Put(holder, V.Box(table, "panel", 13, "line"), 0, 2);
            ScanMedia();
        }
        private void ScanMedia() { ScanMedia(false); }
        private async void ScanMedia(bool quietly)
        {
            if (quietly && busy) return;
            if (pendingScan != null) { pendingScan.Cancel(); pendingScan.Dispose(); }
            pendingScan = new CancellationTokenSource();
            var token = pendingScan.Token;
            string source = destination;
            busy = true;
            if (!quietly) FillMedia();
            try
            {
                int skipped = 0;
                var found = await Task.Run(() => Media.Scan(source, token, out skipped), token).ConfigureAwait(false);
                if (token.IsCancellationRequested || Dispatcher.HasShutdownStarted) return;
                await Dispatcher.InvokeAsync(new Action(delegate
                {
                    if (token.IsCancellationRequested || page != 1) return;
                    double offset = libraryScroll.VerticalOffset;
                    recordings = found;
                    unavailable = skipped;
                    busy = false;
                    FillMedia();
                    if (quietly) libraryScroll.ScrollToVerticalOffset(offset);
                }));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (Dispatcher.HasShutdownStarted) return;
                Dispatcher.Invoke(new Action(delegate
                {
                    if (page != 1 || token.IsCancellationRequested) return;
                    busy = false;
                    recordings.Clear();
                    FillMedia();
                    Report(ex);
                }));
            }
        }

        private void FillMedia()
        {
            mediaBody.Children.Clear();
            libraryScroll.ScrollToTop();
            DateTime since = mediaPeriod == 0 ? DateTime.MinValue : DateTime.Today.AddDays(mediaPeriod == 1 ? 0 : mediaPeriod == 2 ? -6 : -29);
            var result = busy ? new List<Media>() : recordings.Where(f =>
                (mediaKind == 0 || f.Audio == (mediaKind == 2)) && f.Updated >= since &&
                (f.Name + " " + f.Group).IndexOf(mediaTerm.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            int pages = (result.Count + FilesPerPage - 1) / FilesPerPage;
            mediaPage = Math.Max(0, Math.Min(pages - 1, mediaPage));
            mediaCount.Text = busy ? "正在读取录制目录…" : "共 " + result.Count + " 个文件    ·    " + Units.Bytes(result.Sum(m => m.Size))
                + (unavailable > 0 ? "    ·    " + unavailable + " 个目录不可读" : "");
            mediaSummary.Text = pages > 1 ? (mediaPage + 1) + " / " + pages : "";
            V.Show(prevMedia, pages > 1);
            V.Show(nextMedia, pages > 1);
            prevMedia.IsEnabled = mediaPage > 0;
            nextMedia.IsEnabled = mediaPage + 1 < pages;
            if (result.Count == 0)
            {
                var empty = recordings.Count == 0;
                var state = V.Empty(busy ? "cycle" : "library", busy ? "正在查找录像" : empty ? "还没有录制文件" : "没有匹配的文件",
                    busy ? "正在浏览本地录制目录…" : empty ? "开播并开始录制后，视频和音频会显示在这里。" : "请更换关键词或筛选条件。",
                    empty && !busy ? V.Button("前往直播监控", "monitor", delegate { Go(0); }, "tint") : null);
                V.Put(mediaBody, state);
            }
            foreach (var media in result.Skip(mediaPage * FilesPerPage).Take(FilesPerPage))
            {
                var item = V.Grid(FileColumns).Space(21, 0, 18);
                item.Height = 72;
                var basic = V.Grid("a *");
                var mark = V.Box(V.Icon(media.Audio ? "music" : "video", 20, media.Audio ? "aqua" : "blue"), media.Audio ? "mint" : "tint", 9);
                mark.Height = mark.Width = 37;
                V.Put(basic, mark.Space(0, 0, 11));
                V.Put(basic, V.Stack(V.T(media.Name, 13, "ink", true), V.T(media.Group, 11.5, "muted").Space(0, 4))
                    .Align(HorizontalAlignment.Stretch).Space(0, 0, 8), 1);
                var detail = V.Plain(basic, delegate { MediaDialog(media); }, 56).Hint(media.Name + "\n查看文件详情");
                detail.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                V.Put(item, detail.Space(0, 0, 9));
                V.Put(item, V.T(media.Format, 12.5, "body"), 1);
                V.Put(item, V.T(media.Size == 0 && engine.Running ? "写入中" : Units.Bytes(media.Size), 12, media.Size == 0 && engine.Running ? "blue" : "body"), 2);
                V.Put(item, V.T(media.Updated.ToString("MM-dd  HH:mm"), 12, "muted").Hint(media.Updated.ToString("yyyy-MM-dd HH:mm:ss")), 3);
                var play = V.IconButton("play", "播放", delegate { Play(media); }, 32, "blue");
                play.IsEnabled = media.Size > 0;
                var action = media.Format == "TS" ? V.IconButton("cycle", "另存为 MP4，保留原文件", delegate { AskRemux(media); }, 32) :
                    V.IconButton("info", "查看文件详情", delegate { MediaDialog(media); }, 32);
                if (media.Format == "TS" && media.Size == 0) action.IsEnabled = false;
                V.Put(item, V.Row(play, V.IconButton("files", "定位文件", delegate { Explore(media.PathName, true); }, 32).Space(5), action.Space(5)), 4);
                V.Put(mediaBody, item);
                V.Put(mediaBody, V.Rule().Space(21, 0, 19));
            }
        }
        private void Play(Media media)
        {
            if (!File.Exists(media.PathName) || !Media.Eligible(media.PathName)) throw new FileNotFoundException("无法找到该录像，请刷新文件列表。");
            if (new FileInfo(media.PathName).Length == 0) { Toast("文件尚未写入播放内容，请稍候刷新。", true); return; }
            string player = Dependencies.Find(root, "ffplay");
            if (player == null) { Process.Start(new ProcessStartInfo(media.PathName) { UseShellExecute = true }); return; }
            Process.Start(new ProcessStartInfo(player, "-autoexit -hide_banner -loglevel error -protocol_whitelist file -window_title \"轻录 · 播放\" -i \"" + media.PathName + "\"")
            { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = root });
        }
        private async void MediaDialog(Media media)
        {
            var info = V.T("正在读取媒体信息…", 13, "blue");
            var details = V.Stack(V.Note(media.Name, 15, "ink"), info.Space(0, 14),
                V.Note(media.Format + "     " + Units.Bytes(media.Size) + "     " + media.Updated.ToString("yyyy-MM-dd HH:mm:ss")).Space(0, 10),
                V.Note(media.PathName, 12).Space(0, 12));
            Modal("文件详情", details, V.Row(media.Format == "TS" ? V.Button("另存为 MP4", "cycle", delegate { AskRemux(media); }, "link").Space(0, 0, 10) : null,
                V.Button("定位文件", "files", delegate { Explore(media.PathName, true); }).Space(0, 0, 10),
                V.Button("播放", "play", delegate { Play(media); }, "primary")), 535);
            try { info.Text = await Task.Run(() => media.Probe(root)); }
            catch (Exception) { info.Text = "无法读取媒体信息，请检查文件和 ffprobe。"; }
        }
    }
}
