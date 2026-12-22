using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace QingLu
{
    internal static class Remux
    {
        public static string OutputFor(string path)
        {
            string mp4 = Path.ChangeExtension(path, ".mp4");
            if (!File.Exists(mp4) && !Directory.Exists(mp4)) return mp4;
            string prefix = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path));
            for (int suffix = 2; suffix <= 1000; ++suffix)
            {
                string candidate = prefix + " (" + suffix + ").mp4";
                if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
            }
            throw new IOException("同名文件太多，请整理目录后再试。");
        }

        public static void Convert(string root, string input, string requested)
        {
            string tool = Dependencies.Find(root, "ffmpeg");
            if (tool == null) throw new FileNotFoundException("未找到 FFmpeg。");
            if (!String.Equals(Path.GetExtension(input), ".ts", StringComparison.OrdinalIgnoreCase)
                || !String.Equals(Path.GetExtension(requested), ".mp4", StringComparison.OrdinalIgnoreCase)
                || !String.Equals(Path.GetDirectoryName(input), Path.GetDirectoryName(requested), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("请选择已录制完成的 TS 文件。");
            if (File.Exists(requested)) throw new IOException("目标文件已经存在，请刷新后重试。");
            string temp = Path.Combine(Path.GetDirectoryName(input), ".qinglu-" + Guid.NewGuid().ToString("N") + ".partial");
            FileStream source;
            try { source = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.Read); }
            catch (IOException) { throw new IOException("该分段正在写入或已被移动，请等录制结束后刷新列表。"); }
            using (source)
            {
                if (source.Length == 0) throw new IOException("这个文件还没有录制内容。");
                string drive = Path.GetPathRoot(input);
                if (!drive.StartsWith(@"\\") && new DriveInfo(drive).AvailableFreeSpace < source.Length)
                    throw new IOException("磁盘空间不足以另存为 MP4。");
                string args = "-nostdin -hide_banner -loglevel error -n -protocol_whitelist file -i \"" + input +
                    "\" -map 0:v? -map 0:a? -c copy -movflags +faststart -f mp4 \"" + temp + "\"";
                try
                {
                    var info = new ProcessStartInfo(tool, args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = root };
                    using (var process = Process.Start(info))
                    {
                        process.WaitForExit();
                        if (process.ExitCode != 0 || !File.Exists(temp) || new FileInfo(temp).Length == 0)
                            throw new IOException("转换失败。音视频编码可能与 MP4 不兼容，原 TS 文件已保留。");
                    }
                    File.Move(temp, requested);
                }
                finally
                {
                    if (File.Exists(temp)) File.Delete(temp);
                }
            }
        }
    }

    internal sealed partial class StudioWindow
    {
        private bool converting;
        private TextBlock conversionState;
        private void AskRemux(Media item)
        {
            if (converting) { Toast("正在转换另一个文件，请稍候。", true); return; }
            string target = Remux.OutputFor(item.PathName);
            string copyName = Path.GetFileName(target);
            Confirm("另存为 MP4？", "会在同一文件夹中创建「" + copyName + "」，保留原始 TS 文件。仅重新封装音视频，不改变画质。", "开始转换",
                delegate { BeginRemux(item.PathName, target); }, false);
        }
        private async void BeginRemux(string path, string target)
        {
            if (converting) return;
            converting = true;
            if (page == 1) V.Show(conversionState, true);
            feed.Log("开始将 TS 分段另存为 MP4。");
            try
            {
                await Task.Run(() => Remux.Convert(root, path, target));
                feed.Log("已另存为 MP4，保留了原 TS 分段。", Severity.Success);
                Toast("MP4 已保存到同一文件夹，原文件已保留。");
                if (page == 1) ScanMedia();
            }
            catch (Exception ex)
            {
                feed.Log("另存 MP4 未完成，原文件已保留。", Severity.Warning);
                Report(ex);
            }
            finally
            {
                converting = false;
                if (page == 1 && conversionState != null) V.Show(conversionState, false);
            }
        }
    }
}
