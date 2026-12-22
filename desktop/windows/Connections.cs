using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;

namespace QingLu
{
    internal sealed partial class StudioWindow
    {
        private TextBlock deliveryDescription;
        private void ShowDeliverySummary()
        {
            string active = draft.Get(Ini.Channels, "", Ini.Push);
            deliveryDescription.Text = active.Length == 0 ? "还没有启用推送渠道。设置渠道后才能收到提醒。" :
                "当前渠道  " + active.Replace(",", "、");
        }
        private Grid Secret(string title, string key, string part, string hint = "")
        {
            string original = draft.Get(key, "", part);
            bool had = original.Length > 0;
            var secret = new PasswordBox { MaxLength = 0, PasswordChar = '●' };
            AutomationProperties.SetName(secret, title);
            var holder = V.Grid();
            V.Put(holder, secret);
            var tip = V.Put(holder, V.T(had ? "已设置，输入可替换" : "尚未填写", 12, had ? "aqua" : "faint").Space(13, 0, 6));
            tip.IsHitTestVisible = false;
            var clear = V.Button("清空", null, null, "ghost", 34);
            clear.IsEnabled = had;
            bool erase = false;
            secret.PasswordChanged += delegate
            {
                string value = secret.Password;
                V.Show(tip, value.Length == 0);
                clear.IsEnabled = value.Length > 0 || had;
                if (!erase) Modify(part, key, value.Length == 0 ? original : value);
            };
            clear.Click += delegate
            {
                erase = true;
                secret.Clear();
                original = "";
                had = false;
                Modify(part, key, "");
                erase = false;
                tip.Text = "保存后清空";
                tip.Foreground = V.B("amber");
                V.Show(tip, true);
                clear.IsEnabled = false;
            };
            var row = V.Grid("1.04* 1.6* a");
            row.MinHeight = 65;
            var names = V.Stack(V.T(title, 13.5, "body", true));
            if (hint.Length > 0) V.Put(names, V.Note(hint, 12).Space(0, 3));
            V.Put(row, names.Align(HorizontalAlignment.Stretch).Space(0, 9, 14, 9));
            V.Put(row, holder, 1);
            V.Put(row, clear.Space(4), 2);
            return row;
        }

        private static string CookieLabel(string key)
        {
            string label = key.Substring(0, key.Length - "cookie".Length).TrimEnd('_');
            switch (label.ToLowerInvariant())
            {
                case "sooplive": return "SOOP";
                case "tiktok": return "TikTok";
                case "b站": return "哔哩哔哩";
                case "youtube": return "YouTube";
                case "netease": return "网易 CC";
                case "twitcasting": return "TwitCasting";
                case "6room": return "六间房";
                case "jd": return "京东";
                case "taobao": return "淘宝";
                case "weibo": return "微博";
                default: return label;
            }
        }
        private FrameworkElement LoginSettings()
        {
            var cookieKeys = draft.Keys(Ini.Cookie).Where(k => k.EndsWith("cookie", StringComparison.OrdinalIgnoreCase)).ToList();
            if (cookieKeys.Count == 0) cookieKeys.AddRange(new[] { "抖音cookie", "快手cookie", "tiktok_cookie", "b站cookie", "sooplive_cookie", "youtube_cookie" });
            var labels = cookieKeys.Select(CookieLabel).ToArray();
            var platform = V.Combo(labels, labels[0], 207);
            var cookieView = V.Grid();
            Action update = delegate
            {
                cookieView.Children.Clear();
                if (platform.SelectedIndex >= 0) V.Put(cookieView, Secret("登录 Cookie", cookieKeys[platform.SelectedIndex], Ini.Cookie,
                    platform.SelectedItem.ToString() == "抖音" ? "录制抖音需要有效的登录信息。" : "请使用自己的平台登录信息。"));
            };
            platform.SelectionChanged += delegate { update(); };
            update();
            var platforms = new[] { "SOOP", "FlexTV", "PopkonTV", "TwitCasting" };
            var login = V.Combo(platforms, platforms[0], 207);
            var accounts = V.Stack();
            Action loginChanged = delegate
            {
                accounts.Children.Clear();
                var name = (string)login.SelectedItem;
                string prefix = name == "SOOP" ? "sooplive" : name.ToLowerInvariant();
                V.Put(accounts, Secret("平台账号", prefix + "账号", Ini.Account));
                V.Put(accounts, V.Rule());
                V.Put(accounts, Secret("密码", prefix + "密码", Ini.Account));
                if (name == "PopkonTV")
                {
                    V.Put(accounts, V.Rule());
                    V.Put(accounts, Secret("Partner Code", "partner_code", Ini.Account));
                    V.Put(accounts, V.Rule());
                    V.Put(accounts, Secret("访问令牌", "popkontv_token", Ini.Auth));
                }
                if (name == "TwitCasting")
                {
                    V.Put(accounts, V.Rule());
                    string before = section;
                    section = Ini.Account;
                    V.Put(accounts, Option("账号类型", "", FieldFor("twitcasting账号类型", "normal", "", 207)));
                    section = before;
                }
            };
            login.SelectionChanged += delegate { loginChanged(); };
            loginChanged();
            return V.Stack(
                Group("平台 Cookie", "lock", Option("直播平台", "选择平台后可单独更新它的登录信息。", platform), cookieView),
                Group("账号登录", "globe", Option("账号所属平台", "仅适用于提供账号登录的海外平台。", login), accounts),
                V.NoteBox("凭据沿用引擎的本地明文配置，界面不会回显已有内容。留空保留原值，点「清空」再保存才会删除。请妥善保管配置和备份。"));
        }

        private FrameworkElement ProxySettings()
        {
            FrameworkElement address = draft.Get(Ini.Proxy).Contains("@") ?
                (FrameworkElement)Secret("代理地址", Ini.Proxy, Ini.Record) :
                LongOption("代理地址", "可填写 127.0.0.1:7890 或包含协议的地址。", FieldFor(Ini.Proxy, "", "例如 127.0.0.1:7890"));
            return V.Stack(Group("网络代理", "globe",
                    Option("启用代理", "为下方指定的平台使用代理地址。", ToggleFor(Ini.ProxySwitch, true)),
                    address,
                    LongOption("使用代理的平台", "填写域名中的关键词，用逗号分隔。", FieldFor(Ini.ProxySites, "", "tiktok, sooplive, twitch, youtu")),
                    LongOption("额外使用代理的平台", "优先级高于代理开关。即使关闭代理，这些平台也将尝试使用上面的地址。", FieldFor(Ini.ExtraSites, "", "可选"))),
                Group("连接检测", "cycle",
                    Option("跳过系统代理检测", "可缩短启动等待时间，不会自动配置代理。", ToggleFor(Ini.SkipCheck))));
        }

        private FrameworkElement NotificationRules()
        {
            var panel = V.Stack(Group("消息提醒", "bell",
                    Option("开播通知", "检测到开播时向所选渠道推送。", ToggleFor("开播推送开启(是/否)", true)),
                    Option("关播通知", "检测到直播结束后发送消息。", ToggleFor("关播推送开启(是/否)"))),
                Group("仅通知模式", "signal",
                    Option("只推送，不录制", "开启后所有启用的直播间都不会保存录像。", ToggleFor(Ini.NotifyOnly)),
                    Option("推送检测间隔", "仅通知模式下，直播期间再次检查状态的间隔。", NumberField(Ini.PushRate, "1800", "秒"))));
            deliveryDescription = V.Note("");
            ShowDeliverySummary();
            var quick = V.Button("配置渠道", "arrow", delegate { SelectPreferences(1); }, "link");
            var link = V.Grid("* a").Space(4, 0, 4);
            V.Put(link, deliveryDescription);
            V.Put(link, quick, 1);
            V.Put(panel, link);
            return panel;
        }
        private static readonly string[] Channels = { "微信", "钉钉", "TG", "邮箱", "Bark", "ntfy", "PushPlus" };
        private static string[] RequiredFields(string channel)
        {
            switch (channel)
            {
                case "微信": return new[] { "微信推送接口链接" };
                case "钉钉": return new[] { "钉钉推送接口链接" };
                case "TG": return new[] { "tgapi令牌", "tg聊天id(个人或者群组id)" };
                case "邮箱": return new[] { "smtp邮件服务器", "邮箱登录账号", "发件人密码(授权码)", "发件人邮箱", "收件人邮箱" };
                case "Bark": return new[] { "bark推送接口链接" };
                case "ntfy": return new[] { "ntfy推送地址" };
                default: return new[] { "pushplus推送token" };
            }
        }
        private void CheckChannels()
        {
            var active = draft.Get(Ini.Channels, "", Ini.Push).ToUpperInvariant();
            foreach (string channel in Channels)
            {
                if (!active.Contains(channel.ToUpperInvariant())) continue;
                foreach (var field in RequiredFields(channel))
                {
                    if (String.IsNullOrWhiteSpace(draft.Get(field, "", Ini.Push)))
                    {
                        SelectPreferences(1);
                        throw new ArgumentException("请补充 " + channel + " 的「" + field + "」，或停用该渠道。");
                    }
                }
            }
            string port = draft.Get("SMTP邮件服务器端口", "", Ini.Push);
            if (active.Contains("邮箱") && port.Length > 0) Ini.Whole(port, 1, 65535, "邮件服务器端口");
        }
        private FrameworkElement DeliverySettings()
        {
            var content = V.Stack();
            var selection = new List<string>(Channels.Where(c => draft.Get(Ini.Channels, "", Ini.Push).ToUpperInvariant().Contains(c.ToUpperInvariant())));
            foreach (var value in Channels)
            {
                string channel = value;
                var enabled = V.Switch(selection.Contains(channel), "启用 " + channel);
                var panel = V.Stack();
                foreach (var key in RequiredFields(channel))
                {
                    V.Put(panel, V.Rule());
                    V.Put(panel, Secret(key, key, Ini.Push));
                }
                if (channel == "钉钉")
                {
                    V.Put(panel, Option("通知所有人", "", ToggleFor("钉钉通知@全体(是/否)")));
                    V.Put(panel, Secret("指定通知手机号", "钉钉通知@对象(填手机号)", Ini.Push));
                }
                if (channel == "邮箱")
                {
                    V.Put(panel, Option("使用 SSL", "", ToggleFor("是否使用SMTP服务SSL加密(是/否)", true)));
                    V.Put(panel, Option("SMTP 端口", "", FieldFor("SMTP邮件服务器端口", "", "默认端口", 180)));
                    V.Put(panel, Option("发件人昵称", "", FieldFor("发件人显示昵称", "", "可选", 234)));
                }
                if (channel == "Bark")
                {
                    V.Put(panel, Option("中断级别", "", FieldFor("bark推送中断级别", "active", "", 202)));
                    V.Put(panel, Option("推送铃声", "", FieldFor("bark推送铃声", "bell", "", 202)));
                }
                if (channel == "ntfy")
                {
                    V.Put(panel, Option("推送标签", "", FieldFor("ntfy推送标签", "tada", "", 202)));
                    V.Put(panel, Secret("推送邮箱", "ntfy推送邮箱", Ini.Push));
                }
                V.Show(panel, selection.Contains(channel));
                enabled.Click += delegate
                {
                    if (enabled.IsChecked == true) selection.Add(channel);
                    else selection.Remove(channel);
                    Modify(Ini.Push, Ini.Channels, String.Join(",", selection));
                    ShowDeliverySummary();
                    V.Show(panel, selection.Contains(channel));
                };
                var wrap = V.Box(V.Stack(Option(channel == "TG" ? "Telegram" : channel, "", enabled), panel), "panel", 12, "line");
                wrap.Padding = new Thickness(20, 0, 20, 0);
                V.Put(content, wrap.Space(0, 0, 0, 12));
            }
            V.Put(content, V.NoteBox("开启后，录制引擎会把主播名、直播链接等信息发往所选渠道。保存设置不会发送测试消息。"));
            return content;
        }
        private FrameworkElement NotificationContent()
        {
            return V.Stack(Group("消息模板", "edit",
                LongOption("消息标题", "", FieldFor("自定义推送标题", "", "直播间状态更新通知")),
                LongOption("开播消息", "", FieldFor("自定义开播推送内容", "", "[直播间名称] 正在直播中，时间：[时间]")),
                LongOption("关播消息", "", FieldFor("自定义关播推送内容", "", "[直播间名称] 直播已结束，时间：[时间]"))),
                V.NoteBox(@"[直播间名称] 会替换为主播名，[时间] 会替换为检测时间。用 \n 换行，留空使用引擎默认内容。"));
        }
    }
}
