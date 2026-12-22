using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace QingLu
{
    // Keep the engine's text files intact, including unknown keys, BOM and comments.
    internal sealed class TextConfig
    {
        public readonly string FileName;
        public readonly List<string> Lines;
        private readonly byte[] original;
        private readonly bool exists;
        private readonly Encoding encoding;
        private readonly string eol;
        private readonly bool finalNewline;
        private readonly int preamble;

        public TextConfig(string path)
        {
            FileName = path;
            exists = File.Exists(path);
            original = exists ? Read(path) : new byte[0];
            encoding = new UTF8Encoding(true, true);
            preamble = original.Length == 0 || original.Take(3).SequenceEqual(encoding.GetPreamble()) ? 3 : 0;
            string content;
            try { content = encoding.GetString(original, Math.Min(preamble, original.Length), Math.Max(0, original.Length - preamble)); }
            catch (DecoderFallbackException) { throw new InvalidDataException(Path.GetFileName(path) + " 需要使用 UTF-8 编码，未覆盖原文件。"); }
            eol = content.Contains("\r\n") || content.Length == 0 ? "\r\n" : content.Contains("\n") ? "\n" : "\r";
            finalNewline = content.Length == 0 || content.EndsWith("\n") || content.EndsWith("\r");
            Lines = Regex.Split(content, @"\r\n|\n|\r").ToList();
            if (finalNewline) Lines.RemoveAt(Lines.Count - 1);
        }

        private static byte[] Read(string path)
        {
            using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var mem = new MemoryStream())
            {
                input.CopyTo(mem);
                return mem.ToArray();
            }
        }

        public bool IsCurrent()
        {
            return exists == File.Exists(FileName) && (!exists || original.SequenceEqual(Read(FileName)));
        }

        public bool Save()
        {
            string data = String.Join(eol, Lines) + (finalNewline && Lines.Count > 0 ? eol : "");
            byte[] bytes = (preamble == 0 ? new byte[0] : encoding.GetPreamble()).Concat(encoding.GetBytes(data)).ToArray();
            if (exists && original.SequenceEqual(bytes)) return false;
            var dir = Path.GetDirectoryName(FileName);
            Directory.CreateDirectory(dir);
            string tmp = Path.Combine(dir, ".ql-" + Guid.NewGuid().ToString("N") + ".tmp");
            string backupDir = Path.Combine(Directory.GetParent(dir).FullName, "backup_config", "QingLu");
            string prefix = Path.GetFileName(FileName) + ".";
            try
            {
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                if (!IsCurrent()) throw new IOException("文件已在其他地方更新。请刷新后再修改，以免覆盖新的内容。");
                if (exists)
                {
                    Directory.CreateDirectory(backupDir);
                    string backup = Path.Combine(backupDir, prefix + DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff") + ".bak");
                    File.Replace(tmp, FileName, backup);
                    try
                    {
                        foreach (string file in Directory.GetFiles(backupDir, prefix + "*.bak")
                            .Where(f => Regex.IsMatch(Path.GetFileName(f), "^" + Regex.Escape(prefix) + @"\d{8}-\d{6}-\d{7}\.bak$"))
                            .OrderByDescending(f => f).Skip(10))
                            File.Delete(file);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                else File.Move(tmp, FileName);
                return true;
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
    }

    internal sealed class Ini
    {
        public const string Record = "录制设置", Push = "推送配置", Cookie = "Cookie", Account = "账号密码", Auth = "Authorization";
        public const string Quality = "原画|超清|高清|标清|流畅", Format = "视频保存格式ts|mkv|flv|mp4|mp3音频|m4a音频",
            Location = "直播保存路径(不填则默认)", Poll = "循环时间(秒)", Segment = "分段录制是否开启", Seconds = "视频分段时间(秒)",
            ConvertMp4 = "录制完成后自动转为mp4格式", DeleteSource = "追加格式后删除原文件", Recode = "mp4格式重新编码为h264",
            Reserve = "录制空间剩余阈值(gb)", Workers = "同一时间访问网络的线程数", Delay = "排队读取网址时间(秒)",
            ProxySwitch = "是否使用代理ip(是/否)", Proxy = "代理地址", ProxySites = "使用代理录制的平台(逗号分隔)",
            ExtraSites = "额外使用代理录制的平台(逗号分隔)", SkipCheck = "是否跳过代理检测(是/否)",
            NotifyOnly = "只推送通知不录制(是/否)", Channels = "直播状态推送渠道", PushRate = "直播推送检测频率(秒)",
            Script = "是否录制完成后执行自定义脚本";
        public static readonly string[] Qualities = { "原画", "蓝光", "超清", "高清", "标清", "流畅" };
        public static readonly string[] Formats = { "TS", "MKV", "MP4", "FLV", "MP3音频", "M4A音频" };
        public readonly TextConfig File;
        public Ini(string path) { File = new TextConfig(path); }

        private static string Section(string line)
        {
            string s = line.Trim();
            return s.StartsWith("[") && s.EndsWith("]") ? s.Substring(1, s.Length - 2).Trim() : null;
        }

        private static string Key(string line)
        {
            var s = line.TrimStart();
            int eq = s.IndexOf('=');
            return eq <= 0 || s.StartsWith("#") || s.StartsWith(";") ? null : s.Substring(0, eq).TrimEnd();
        }

        public IEnumerable<string> Keys(string section)
        {
            string here = "";
            foreach (var line in File.Lines)
            {
                var heading = Section(line);
                if (heading != null) here = heading;
                else if (String.Equals(here, section, StringComparison.OrdinalIgnoreCase) && Key(line) != null) yield return Key(line);
            }
        }

        private int Find(string section, string key, out int insert)
        {
            insert = -1;
            bool matching = false;
            for (int n = 0; n < File.Lines.Count; n++)
            {
                string line = File.Lines[n], heading = Section(line);
                if (heading != null)
                {
                    if (matching) break;
                    matching = String.Equals(section, heading, StringComparison.OrdinalIgnoreCase);
                    if (matching) insert = n + 1;
                }
                else if (matching)
                {
                    if (String.Equals(Key(line), key, StringComparison.OrdinalIgnoreCase)) return n;
                    if (line.Trim().Length > 0) insert = n + 1;
                }
            }
            return -1;
        }

        public string Get(string key, string fallback = "", string section = Record)
        {
            int pos;
            int index = Find(section, key, out pos);
            if (index < 0) return fallback;
            string line = File.Lines[index];
            return line.Substring(line.IndexOf('=') + 1).Trim();
        }

        public bool Yes(string key, bool fallback = false, string section = Record)
        { return Get(key, fallback ? "是" : "否", section) == "是"; }

        public void Set(string key, string value, string section = Record)
        {
            if (value == null || value.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
                throw new ArgumentException("每个设置项只能填写一行内容。");
            int insert;
            int index = Find(section, key, out insert);
            if (index >= 0)
            {
                string line = File.Lines[index];
                if (Get(key, "", section) == value) return;
                int p = line.IndexOf('=') + 1;
                while (p < line.Length && (line[p] == ' ' || line[p] == '\t')) p++;
                File.Lines[index] = line.Substring(0, p) + value;
            }
            else
            {
                if (insert < 0)
                {
                    if (File.Lines.Count > 0) File.Lines.Add("");
                    File.Lines.Add("[" + section + "]");
                    insert = File.Lines.Count;
                }
                File.Lines.Insert(insert, key + " = " + value);
            }
        }

        public string VideoType
        {
            get
            {
                string fmt = Get(Format, "TS").ToUpperInvariant();
                if (fmt == "MP3" || fmt == "M4A") fmt += "音频";
                return fmt;
            }
        }
        public string Destination(string root)
        {
            string target = Get(Location);
            return Path.GetFullPath(Path.Combine(root, String.IsNullOrWhiteSpace(target) ? "downloads" : target));
        }

        public static int Whole(string raw, int minimum, int maximum, string title)
        {
            int value;
            if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out value) || value < minimum || value > maximum)
                throw new ArgumentException(title + "请填写 " + minimum + " 至 " + maximum + " 之间的整数。");
            return value;
        }
        public static double DiskLimit(string value)
        {
            double result;
            if (!double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out result)
                || result < 0 || result > 10000000 || double.IsNaN(result))
                throw new ArgumentException("请填写有效的预留空间，例如 1 或 2.5。");
            return result;
        }
        public void Validate()
        {
            Whole(Get(Poll, "120"), 1, 8640000, "检测间隔");
            Whole(Get(Workers, "3"), 1, 10000, "并发检测数");
            Whole(Get(Delay, "0"), 0, 86400, "地址读取间隔");
            if (Yes(Segment)) Whole(Get(Seconds, "1800"), 1, 8640000, "分段时长");
            DiskLimit(Get(Reserve, "1"));
            Whole(Get(PushRate, "1800", Push), 1, 8640000, "推送检测间隔");
            if (Yes(NotifyOnly, false, Push) && Get(Channels, "", Push).Length == 0)
                throw new ArgumentException("当前开启了仅推送模式，请先选择推送渠道，或关闭仅推送模式。");
            if (Yes(ProxySwitch) && Get(Proxy).Length > 0 && Get(ProxySites).Length == 0)
                throw new ArgumentException("已设置代理地址，请填写使用代理的平台。");
        }
    }

    internal sealed class Room
    {
        public int Line;
        public string Url, Name = "", Quality = "", Host, Platform, Id, Original;
        public bool Enabled = true;
        public string Title { get { return Name.Length != 0 ? Name : Platform + (Id.Length > 0 ? " · " + Id : "直播间"); } }
        private string cachedKey;
        public string Key { get { return cachedKey ?? (cachedKey = Platforms.Identity(Url)); } }
        public string Effective { get { return Platforms.Normalize(Url); } }
        public string DisplayUrl
        {
            get
            {
                Uri uri = new Uri(Url);
                if (Platform == "自定义流") return uri.Host + "/…/" + Path.GetExtension(uri.AbsolutePath).TrimStart('.').ToUpperInvariant();
                return uri.Host + (uri.AbsolutePath.Length > 68 ? "/…" : uri.AbsolutePath.TrimEnd('/'));
            }
        }

        public string Serialize()
        {
            return (Enabled ? "" : "#") + (Quality.Length > 0 ? Quality + "," : "") + Url + (Name.Length > 0 ? ",主播: " + Name : "");
        }

        public static Room Parse(string raw, int line, bool fromUser)
        {
            string text = raw.Trim();
            var room = new Room { Original = raw, Line = line, Enabled = !text.StartsWith("#") };
            text = text.TrimStart('#').TrimStart();
            string[] parts = Regex.Split(text, "[,，]").Select(t => t.Trim()).ToArray();
            int pos = parts.Length > 1 && Ini.Qualities.Contains(parts[0]) ? 1 : 0;
            if (parts.Length > pos + 2) throw new ArgumentException("请用一行填写一个地址，名称中不能含逗号。");
            if (pos == 1) room.Quality = parts[0];
            string url = parts[pos];
            if (url.StartsWith(";") || url.StartsWith("#") || url.StartsWith("//") || url.Contains("\\")
                || Regex.IsMatch(url, @"[\s""<>|\x00-\x1f]")) throw new ArgumentException("请填写完整的直播间链接。");
            if (!url.Contains("://")) url = "https://" + url;
            Uri parsed;
            if (!Uri.TryCreate(url, UriKind.Absolute, out parsed) ||
                (parsed.Scheme != "https" && parsed.Scheme != "http") || parsed.Host.Length == 0 || parsed.UserInfo.Length > 0
                || (!parsed.Host.Contains(".") && parsed.Host != "localhost" && parsed.HostNameType != UriHostNameType.IPv6))
                throw new ArgumentException("请输入以 http:// 或 https:// 开头的直播间链接。");
            room.Host = parsed.Host.ToLowerInvariant();
            room.Platform = Platforms.Label(parsed);
            if (fromUser && (parsed.AbsolutePath == "/" && parsed.Query == "" || url.Length < 18))
                throw new ArgumentException("链接中缺少直播间编号或主播路径。");
            if (fromUser && room.Platform == "其他平台")
                throw new ArgumentException("引擎无法识别这个域名。请用直播间网页链接，或 .m3u8、.flv 直链。");
            if (parts.Length > pos + 1)
                room.Name = Regex.Replace(parts[pos + 1], @"^主播\s*[:：]\s*", "").Trim();
            if (fromUser) CheckName(room.Name);
            room.Url = fromUser ? Platforms.Normalize(url) : url;
            room.Id = Platforms.Identifier(new Uri(room.Url));
            return room;
        }
        public static void CheckName(string name)
        {
            if (name.Length > 80 || Regex.IsMatch(name, @"[,，|\x00-\x1f]"))
                throw new ArgumentException("名称最长 80 个字符，不能含有逗号、竖线或换行。");
        }

        public static List<Room> Load(TextConfig file)
        {
            var result = new List<Room>();
            for (int i = 0; i < file.Lines.Count; i++)
            {
                string line = file.Lines[i];
                if (String.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith(";")) continue;
                try { result.Add(Parse(line, i, false)); }
                catch (ArgumentException) { }
                catch (UriFormatException) { }
            }
            return result;
        }
        public static Room Input(string url, string label, string quality, bool enabled)
        {
            if (Regex.IsMatch(url, @"[\r\n,，]")) throw new ArgumentException("请输入一个链接。添加多个直播间请使用批量导入。");
            CheckName(label);
            var room = Parse(url, -1, true);
            room.Name = label.Trim();
            room.Quality = quality;
            room.Enabled = enabled;
            return room;
        }
        public static string Extract(string value)
        {
            string text = value.Trim();
            if (Regex.IsMatch(text, @"^#?(原画|蓝光|超清|高清|标清|流畅)[,，]")) return text;
            Match m = Regex.Match(text, @"https?://[^\s，,。！？【】《》<>""“”]+", RegexOptions.IgnoreCase);
            if (!m.Success || (m.Index <= 1 && !Regex.IsMatch(text, @"\s") || text.Contains("主播:") || text.Contains("主播："))) return text;
            return (text.StartsWith("#") ? "#" : "") + m.Value.TrimEnd(')', '）', '!', '。');
        }
    }

    internal static class Platforms
    {
        private static readonly Dictionary<string, string> Hosts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static Platforms()
        {
            string[] groups = {
                "抖音 live.douyin.com www.douyin.com v.douyin.com", "快手 live.kuaishou.com", "虎牙 www.huya.com",
                "斗鱼 www.douyu.com", "哔哩哔哩 live.bilibili.com", "YY www.yy.com", "TikTok www.tiktok.com",
                "小红书 www.xiaohongshu.com www.redelight.cn xhslink.com", "Bigo www.bigo.tv slink.bigovideo.tv",
                "Blued app.blued.cn", "网易CC cc.163.com", "千度热播 qiandurebo.com", "猫耳FM fm.missevan.com",
                "LOOK look.163.com", "TwitCasting twitcasting.tv", "百度 live.baidu.com", "微博 weibo.com",
                "酷狗 fanxing.kugou.com fanxing2.kugou.com mfanxing.kugou.com", "花椒 www.huajiao.com",
                "流星 www.7u66.com wap.7u66.com", "AcFun live.acfun.cn m.acfun.cn", "畅聊 live.tlclw.com wap.tlclw.com",
                "音播 live.ybw1666.com wap.ybw1666.com", "映客 www.inke.cn", "知乎 www.zhihu.com", "嗨秀 www.haixiutv.com",
                "VV星球 h5webcdnp.vvxqiu.com", "17Live 17.live", "浪Live www.lang.live", "飘飘 m.pp.weimipopo.com",
                "六间房 v.6.cn m.6.cn", "乐嗨 www.lehaitv.com", "花猫 h.catshow168.com", "淘宝 e.tb.cn huodong.m.taobao.com",
                "京东 3.cn eco.m.jd.com", "咪咕 www.miguvideo.com m.miguvideo.com", "连接 show.lailianjie.com",
                "来秀 www.imkktv.com", "Picarto www.picarto.tv", "SOOP play.sooplive.co.kr m.sooplive.co.kr www.sooplive.com m.sooplive.com",
                "PandaTV www.pandalive.co.kr", "WinkTV www.winktv.co.kr", "FlexTV www.flextv.co.kr www.ttinglive.com",
                "PopkonTV www.popkontv.com", "Twitch www.twitch.tv", "LiveMe www.liveme.com", "ShowRoom www.showroom-live.com",
                "CHZZK chzzk.naver.com m.chzzk.naver.com", "YouTube www.youtube.com youtu.be", "Faceit www.faceit.com"
            };
            foreach (string group in groups)
            {
                string[] items = group.Split(' ');
                foreach (var item in items.Skip(1)) Hosts[item] = items[0];
            }
        }
        public static string Label(Uri url)
        {
            string platform;
            if (Hosts.TryGetValue(url.Host, out platform)) return platform;
            if (url.Host.StartsWith("live.shopee.") || url.Host.EndsWith(".shp.ee")) return "Shopee";
            if (url.OriginalString.Contains(".flv") || url.OriginalString.Contains(".m3u8")) return "自定义流";
            return "其他平台";
        }
        public static string Normalize(string url)
        {
            var u = new Uri(url);
            if (u.Host == "www.douyin.com")
            {
                var m = Regex.Match(u.AbsolutePath, @"^/(?:follow/)?live/([A-Za-z0-9_-]+)/?$");
                if (m.Success) return "https://live.douyin.com/" + m.Groups[1].Value;
            }
            if (u.Host == "live.douyin.com" && u.AbsolutePath.Length > 1)
                return "https://live.douyin.com" + u.AbsolutePath.TrimEnd('/');
            return url;
        }
        public static string Identity(string url)
        {
            var u = new Uri(Normalize(url));
            string[] cleans = { "live.bilibili.com", "www.huajiao.com", "www.zhihu.com", "www.huya.com",
                "chzzk.naver.com", "www.liveme.com", "www.haixiutv.com", "v.6.cn", "m.6.cn", "www.lehaitv.com" };
            return u.Authority.ToLowerInvariant() + u.AbsolutePath.TrimEnd('/') + (cleans.Contains(u.Host) ? "" : u.Query);
        }
        public static string Identifier(Uri u)
        {
            if (Label(u) == "自定义流") return u.Host;
            string[] paths = u.AbsolutePath.Trim('/').Split('/');
            string last = paths.Last();
            if ((last == "live" || last == "stream") && paths.Length > 1) last = paths[paths.Length - 2];
            Match id = Regex.Match(u.Query, @"[?&](?:room_id|rid|roomId|liveId|uid|id|roomnumber|v)=([\w-]+)");
            if (id.Success) last = id.Groups[1].Value;
            return last.Length > 19 ? last.Substring(0, 8) + "…" + last.Substring(last.Length - 6) : last;
        }
    }

    internal static class Units
    {
        public static string Bytes(long size)
        {
            string[] labels = { "B", "KB", "MB", "GB", "TB", "PB" };
            int level = 0;
            double value = size;
            while (level < labels.Length - 1 && value >= 1024) { value /= 1024; level++; }
            return value.ToString(level == 0 ? "0" : "0.#", CultureInfo.InvariantCulture) + " " + labels[level];
        }
        public static string Duration(string value)
        {
            int seconds;
            if (Int32.TryParse(value, out seconds) && seconds > 0)
            {
                if (seconds % 3600 == 0) return (seconds / 3600) + " 小时";
                if (seconds % 60 == 0) return (seconds / 60) + " 分钟";
            }
            return value + " 秒";
        }
        public static string Elapsed(TimeSpan time)
        {
            return String.Format("{0:00}:{1:00}:{2:00}", (int)Math.Max(0, time.TotalHours), Math.Max(0, time.Minutes), Math.Max(0, time.Seconds));
        }
        public static string Instance(string root)
        {
            using (var hash = SHA256.Create())
                return "QingLu-" + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(root).ToUpperInvariant()))).Replace("-", "").Substring(0, 24);
        }
    }
}
