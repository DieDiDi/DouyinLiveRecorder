using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace QingLu
{
    internal enum Severity { Info, Success, Warning, Error }
    internal class Activity
    {
        public readonly DateTime Time = DateTime.Now;
        public string Body;
        public Severity Level;
        public string Label
        {
            get
            {
                switch (Level)
                {
                    case Severity.Warning: return "提醒";
                    case Severity.Error: return "错误";
                    case Severity.Success: return "成功";
                    default: return "信息";
                }
            }
        }
        public override string ToString() { return Time.ToString("HH:mm:ss") + "  [" + Label + "]  " + Body; }
    }

    internal class RoomStatus
    {
        public string Key, Alias = "", State = "检测中", Quality = "";
        public DateTime Began;
        public int Number;
        public bool IsRecording { get { return State == "录制中"; } }
        public bool Problem { get { return State == "重试中" || State == "录制出错"; } }
    }

    // Interpret confirmed engine events, never display raw console text or stream query strings.
    internal sealed class Telemetry
    {
        private readonly Dictionary<string, RoomStatus> states = new Dictionary<string, RoomStatus>();
        private readonly Dictionary<int, string> order = new Dictionary<int, string>();
        private static readonly Regex Address = new Regex(@"^(?:传入|新增)地址[:：]\s*(https?://\S+)");
        private static readonly Regex State = new Regex(@"^序号(\d+)\s+(.+?)(?:\[([^\]]+)\])?\s+(等待直播|正在直播中|正在录制中|直播录制完成|直播录制出错)(.*)");
        private static readonly Regex Trouble = new Regex(@"序号(\d+)\s+网址内容获取失败");
        private static readonly Regex Prepare = new Regex(@"^(.+?) 准备开始录制(视频|音频)");
        private static readonly Regex Removed = new Regex(@"^\[(?:序号(\d+)\s+)?(.+?)\](?:已被注释|录制时已被注释|已经从录制列表中移除)");
        public readonly List<Activity> Events = new List<Activity>();
        public int Revision;
        public int LogRevision;
        public bool Loaded;
        public string Stage = "";
        public bool LowDisk;
        public int Active { get { return states.Values.Count(v => v.IsRecording); } }
        public int Problems { get { return states.Values.Count(v => v.Problem); } }
        public void Log(string message, Severity level = Severity.Info)
        {
            var last = Events.LastOrDefault();
            if (last != null && last.Body == message && (DateTime.Now - last.Time).TotalSeconds < 5) return;
            Events.Add(new Activity { Body = message, Level = level });
            if (Events.Count > 600) Events.RemoveAt(0);
            Revision++;
            LogRevision++;
        }

        public void Reset()
        {
            states.Clear();
            order.Clear();
            LowDisk = Loaded = false;
            Stage = "";
            Revision++;
        }

        public RoomStatus For(Room room)
        {
            RoomStatus status;
            if (states.TryGetValue(room.Key, out status)) return status;
            return null;
        }

        public void Reactivate(Room room)
        {
            var status = For(room);
            if (status != null && !status.IsRecording) status.State = "检测中";
            Revision++;
        }

        private RoomStatus Track(string key)
        {
            RoomStatus status;
            if (!states.TryGetValue(key, out status)) states[key] = status = new RoomStatus { Key = key };
            return status;
        }

        private RoomStatus Identify(int number, string name, IList<Room> rooms)
        {
            string key = null;
            if (!String.IsNullOrEmpty(name))
            {
                var known = states.Values.Where(s => s.Alias == name).Take(2).ToList();
                if (known.Count == 1 && (number == 0 || known[0].Number == number)) key = known[0].Key;
                if (key == null)
                {
                    var exact = rooms.Where(r => r.Name == name).Take(2).ToList();
                    if (exact.Count == 1) key = exact[0].Key;
                }
            }
            if (key == null && number != 0) order.TryGetValue(number, out key);
            if (key == null && rooms.Count(r => r.Enabled) == 1) key = rooms.First(r => r.Enabled).Key;
            if (key == null) return null;
            var status = Track(key);
            if (number != 0) { status.Number = number; order[number] = key; }
            if (!String.IsNullOrWhiteSpace(name)) status.Alias = name;
            return status;
        }

        public void Consume(string text, IList<Room> rooms)
        {
            if (text.IndexOf("直播源地址", StringComparison.Ordinal) >= 0 || text.Contains("System Proxy:")) return;
            Match m = Address.Match(text);
            if (m.Success)
            {
                Uri uri;
                if (!Uri.TryCreate(m.Groups[1].Value, UriKind.Absolute, out uri)) return;
                var k = Platforms.Identity(uri.OriginalString);
                var item = rooms.FirstOrDefault(r => r.Key == k);
                if (item == null) return;
                if (!Loaded) { Loaded = true; Stage = ""; Log("引擎已载入直播间，开始检测开播状态。", Severity.Success); }
                if (!states.ContainsKey(k))
                {
                    var index = states.Count + 1;
                    order[index] = k;
                    Track(k).Number = index;
                }
                Revision++;
                return;
            }
            if (text.StartsWith("系统代理检测中")) { Stage = "正在检查代理连接"; Revision++; return; }
            if (text.Contains("未检测到全局/规则网络代理")) { Log("未检测到系统代理。仅录制国内平台时可忽略。"); return; }
            if (text.StartsWith("全局/规则网络代理")) { Log("系统代理检测完成。"); return; }
            if (text.Contains("未知链接")) { Log("引擎跳过了无法识别的直播间链接，请检查地址。", Severity.Warning); return; }
            if (text.Contains("Disk space remaining") || text.Contains("磁盘空间不足"))
            { LowDisk = true; Log("剩余空间低于预留值，引擎将停止录制。", Severity.Error); return; }
            if (text.Contains("没有正在录制的直播") || text.Contains("没有正在监测和录制"))
            {
                foreach (var s in states.Values.Where(s => s.IsRecording)) { s.State = "检测中"; Revision++; }
                return;
            }
            m = Trouble.Match(text);
            if (m.Success)
            {
                var status = Identify(Int32.Parse(m.Groups[1].Value), "", rooms);
                if (status != null) status.State = "重试中";
                var room = rooms.FirstOrDefault(r => status != null && r.Key == status.Key);
                Log((room == null ? "直播间" : room.Title) + " 获取失败，引擎会重试。请检查地址、网络或平台登录信息。", Severity.Warning);
                return;
            }
            m = Removed.Match(text);
            if (m.Success)
            {
                int n;
                Int32.TryParse(m.Groups[1].Value, out n);
                string alias = m.Groups[2].Value;
                var s = states.Values.FirstOrDefault(x => x.Alias == alias && (n == 0 || x.Number == n));
                if (s == null && n > 0)
                    s = states.Values.FirstOrDefault(x => x.Number == n && x.Alias.Length == 0);
                if (s != null)
                {
                    states.Remove(s.Key);
                    if (order.ContainsKey(s.Number) && order[s.Number] == s.Key) order.Remove(s.Number);
                    Log(s.Alias + " 已停止监控。");
                }
                return;
            }
            m = Prepare.Match(text);
            if (m.Success)
            {
                var s = Identify(0, m.Groups[1].Value, rooms);
                if (s != null && !s.IsRecording)
                {
                    s.State = "录制中";
                    s.Began = DateTime.Now;
                    Log(s.Alias + " 开始录制" + m.Groups[2].Value + "。", Severity.Success);
                }
                return;
            }
            m = State.Match(text);
            if (m.Success)
            {
                string alias = Regex.Replace(m.Groups[2].Value, @"\s+\d{4}-\d\d-\d\d \d\d:\d\d:\d\d$", "");
                var s = Identify(Int32.Parse(m.Groups[1].Value), alias, rooms);
                if (s == null) return;
                var action = m.Groups[4].Value;
                string lastState = s.State, lastQuality = s.Quality;
                if (action == "等待直播")
                {
                    if (s.State != "未开播") Log(alias + " 暂未开播，继续监控。");
                    s.State = "未开播";
                }
                else if (action == "正在直播中")
                {
                    if (!s.IsRecording && s.State != "直播中") { s.State = "直播中"; Log(alias + " 已开播。"); }
                }
                else if (action == "正在录制中")
                {
                    if (!s.IsRecording) Log(alias + " 正在录制。", Severity.Success);
                    s.State = "录制中";
                    s.Quality = m.Groups[3].Value;
                    TimeSpan elapsed;
                    if (TimeSpan.TryParse(m.Groups[5].Value.Trim(), out elapsed)) s.Began = DateTime.Now - elapsed;
                    else if (s.Began == default(DateTime)) s.Began = DateTime.Now;
                }
                else if (action == "直播录制完成")
                {
                    s.State = "等待复查";
                    Log(alias + " 本次录制完成。", Severity.Success);
                }
                else
                {
                    s.State = "录制出错";
                    Log(alias + " 录制出错，请检查剩余空间与网络连接。", Severity.Error);
                }
                if (lastState != s.State || lastQuality != s.Quality) Revision++;
                return;
            }
            if (text.Contains("直播状态消息推送") || text.Contains("直播消息推送到"))
            {
                var result = Regex.Match(text, @"成功(\d+)[,，]\s*失败(\d+)");
                if (result.Success)
                    Log("消息推送完成，成功 " + result.Groups[1].Value + " 条，失败 " + result.Groups[2].Value + " 条。",
                        result.Groups[2].Value == "0" ? Severity.Success : Severity.Warning);
                else if (text.Contains("失败")) Log("推送未成功，请检查渠道的连接和凭据。", Severity.Warning);
                return;
            }
            if (text.Contains("错误信息") || text.Contains("Error:") || text.Contains("失败") || text.Contains("ERROR"))
            {
                if (text.Contains("cookie") || text.Contains("Cookie") || text.Contains("登录"))
                    Log("平台登录信息可能已过期，请检查「网络与登录」。", Severity.Warning);
                else if (text.Contains("403")) Log("平台返回 403，请检查直播间地址和登录状态。", Severity.Warning);
                else if (text.Contains("ffmpeg")) Log("FFmpeg 报错，请检查录制格式和音视频流。", Severity.Error);
                else Log("引擎报告异常，可在日志目录中检查详细原因。", Severity.Warning);
            }
        }
    }
}
