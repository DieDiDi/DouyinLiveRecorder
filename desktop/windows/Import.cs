using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace QingLu
{
    internal sealed class RoomImport
    {
        public readonly List<Room> New = new List<Room>();
        public int Duplicates;
        public readonly List<int> Invalid = new List<int>();

        public RoomImport(string text, IEnumerable<Room> existing)
        {
            var seen = new HashSet<string>(existing.Select(r => r.Key));
            var lines = Regex.Split(text.TrimStart('\ufeff'), @"\r\n|\n|\r");
            for (int i = 0; i < lines.Length; ++i)
            {
                string value = lines[i].Trim();
                if (value.Length == 0 || value.StartsWith(";") || (value.StartsWith("#") && !value.Contains("."))) continue;
                try
                {
                    string raw = Room.Extract(value);
                    var room = Room.Parse(raw, i, true);
                    if (!seen.Add(room.Key)) Duplicates++;
                    else New.Add(room);
                }
                catch (ArgumentException) { Invalid.Add(i + 1); }
                catch (UriFormatException) { Invalid.Add(i + 1); }
            }
        }
    }

    internal sealed partial class StudioWindow
    {
        private static string ReadImport(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists || (info.Extension.ToLowerInvariant() != ".txt" && info.Extension.ToLowerInvariant() != ".ini"))
                throw new ArgumentException("请选择 TXT 或 INI 格式的直播间列表。");
            if (info.Length > 2 * 1024 * 1024) throw new ArgumentException("请拆成 2 MB 以内的小文件再导入。");
            string raw;
            try { raw = File.ReadAllText(path, new UTF8Encoding(false, true)); }
            catch (DecoderFallbackException) { raw = File.ReadAllText(path, Encoding.GetEncoding(936)); }
            if (raw.Contains("[Cookie]") || raw.Contains("[录制设置]") || raw.Contains("[推送配置]"))
                throw new ArgumentException("这是录制设置。请改选 URL_config.ini 直播间列表，避免导入登录信息。");
            return raw;
        }

        private void ImportRooms() { ShowImport(""); }
        private void ShowImport(string initial)
        {
            var input = V.Field(initial, "https://live.douyin.com/123456789\n超清，https://live.bilibili.com/12345，主播: 周末直播");
            input.AcceptsReturn = true;
            input.VerticalContentAlignment = VerticalAlignment.Top;
            input.Height = 182;
            input.TextWrapping = TextWrapping.Wrap;
            input.MaxLength = 2097152;
            input.Padding = new Thickness(12, 11, 12, 11);
            input.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            var notice = V.Note("", 12.5, "muted");
            var status = V.T("", 13, "body", true);
            var pick = V.Button("选择文件", "files", delegate
            {
                var dialog = new OpenFileDialog { Title = "选择直播间地址列表", Filter = "直播间列表 (*.txt;*.ini)|*.txt;*.ini" };
                if (dialog.ShowDialog(this) == true)
                {
                    string content = ReadImport(dialog.FileName);
                    if (input.Text.Trim().Length > 0) input.AppendText(Environment.NewLine);
                    input.AppendText(content);
                }
            }, "link", 33);
            var head = V.Grid("* a");
            V.Put(head, V.T("每行一个直播间，可粘贴分享文字", 13, "body"));
            V.Put(head, pick, 1);
            var wrap = V.Stack(head, input.Space(0, 7, 0, 14), status, notice.Space(0, 7));
            var okay = V.Button("确认导入", null, delegate
            {
                var parsed = new RoomImport(input.Text, rooms);
                if (parsed.New.Count == 0) { Toast("没有可导入的新地址。", true); return; }
                roomSearch = "";
                roomFilter = roomPage = 0;
                CommitRooms(doc => doc.Lines.AddRange(parsed.New.Select(x => x.Serialize())),
                    "已导入 " + parsed.New.Count + " 个直播间。");
                RenderPage();
            }, "primary");
            var debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(190) };
            Action preview = delegate
            {
                debounce.Stop();
                var parsed = new RoomImport(input.Text, rooms);
                status.Text = "可导入 " + parsed.New.Count + " 个     重复 " + parsed.Duplicates + " 个     无效 " + parsed.Invalid.Count + " 行";
                notice.Text = parsed.Invalid.Count == 0 ? "自动跳过重复地址。以 # 开头的直播间将保留为停用状态。" :
                    "第 " + String.Join("、", parsed.Invalid.Take(8)) + (parsed.Invalid.Count > 8 ? " 等" : "") + " 行无法识别，将跳过。";
                notice.Foreground = V.B(parsed.Invalid.Count > 0 ? "amber" : "muted");
                okay.IsEnabled = parsed.New.Count > 0;
            };
            debounce.Tick += delegate { preview(); };
            input.TextChanged += delegate { okay.IsEnabled = false; debounce.Stop(); debounce.Start(); };
            preview();
            Modal("批量导入", wrap, V.Row(V.Button("取消", null, CloseModal).Space(0, 0, 10), okay), 548, input);
        }
    }
}
