using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Automation;
using Forms = System.Windows.Forms;

namespace QingLu
{
    internal sealed partial class StudioWindow
    {
        private Ini draft;
        private string section;
        private Button prefsApply, prefsUndo;
        private TextBlock prefsState;
        private StackPanel prefsTabs;
        private readonly int[] subPages = new int[6];
        private readonly List<ScrollViewer> sections = new List<ScrollViewer>();

        private void Preferences()
        {
            draft = new Ini(iniPath);
            prefsApply = V.Button("保存设置", "ok", SavePreferences, "primary").Hint("保存设置  Ctrl+S");
            prefsUndo = V.Button("撤销修改", null, Reload, "ghost");
            prefsState = V.T("", 12, "muted");
            saveSettings = SavePreferences;
            var box = V.Put(view, V.Grid("*", "a a *"));
            V.Put(box, Header(Titles[page], V.Row(prefsState.Space(0, 0, 9), prefsUndo.Space(0, 0, 7), prefsApply)));
            prefsTabs = V.Row();
            var tabs = V.Put(box, V.Grid("* a").Space(0, 0, 0, 17), 0, 1);
            V.Put(tabs, prefsTabs);
            if (engine.Running) V.Put(tabs, V.T("建议停止监控后再修改设置", 12, "amber"), 1);
            sections.Clear();
            var groups = V.Put(box, V.Grid(), 0, 2);
            section = Ini.Record;
            if (page == 3)
            {
                AddPrefsPage(groups, "录制参数", CaptureSettings());
                AddPrefsPage(groups, "保存与命名", SaveSettings());
                AddPrefsPage(groups, "监控选项", DetectionSettings());
            }
            else if (page == 4)
            {
                AddPrefsPage(groups, "平台登录", LoginSettings());
                AddPrefsPage(groups, "代理设置", ProxySettings());
            }
            else
            {
                section = Ini.Push;
                AddPrefsPage(groups, "通知规则", NotificationRules());
                AddPrefsPage(groups, "推送渠道", DeliverySettings());
                AddPrefsPage(groups, "消息内容", NotificationContent());
            }
            SelectPreferences(subPages[page]);
            FlagSettings(false);
        }

        private void AddPrefsPage(Grid host, string name, FrameworkElement body)
        {
            var scroll = V.Scroll(body);
            scroll.Tag = name;
            sections.Add(V.Put(host, scroll));
        }
        private void SelectPreferences(int which)
        {
            subPages[page] = which;
            prefsTabs.Children.Clear();
            for (int j = 0; j < sections.Count; j++)
            {
                int idx = j;
                bool active = j == which;
                V.Show(sections[j], active);
                var b = V.Button((string)sections[j].Tag, null, delegate { SelectPreferences(idx); }, active ? "tint" : "ghost", 35);
                b.Padding = new Thickness(15, 0, 15, 0);
                V.Put(prefsTabs, b.Space(0, 0, 7));
            }
        }

        private void FlagSettings(bool changed)
        {
            dirty = changed;
            prefsApply.IsEnabled = prefsUndo.IsEnabled = dirty;
            prefsState.Text = dirty ? "有未保存的修改" : "";
        }
        private void Modify(string group, string key, string value)
        {
            draft.Set(key, value, group);
            FlagSettings(true);
        }
        private void SavePreferences()
        {
            if (!dirty) return;
            try
            {
                if (page == 3)
                {
                    string location = draft.Get(Ini.Location);
                    if (location.Length > 0 && !Directory.Exists(draft.Destination(root)))
                    { SelectPreferences(1); throw new ArgumentException("请先选择一个已经存在的保存文件夹。"); }
                }
                if (page == 5) CheckChannels();
                draft.Validate();
                if (!draft.File.IsCurrent()) throw new IOException("引擎或其他程序已修改设置。请先刷新，再重新填写修改项。");
                if ((!settings.Yes(Ini.DeleteSource) || !settings.Yes(Ini.ConvertMp4) || settings.VideoType != "TS") &&
                    draft.Yes(Ini.DeleteSource) && draft.Yes(Ini.ConvertMp4) && draft.VideoType == "TS")
                {
                    Confirm("转换后删除 TS 原文件？", "此设置会在录制引擎完成 MP4 转换后删除对应的 TS 分段。如需保留两份文件，请返回关闭这个选项。", "确认保存", WritePreferences, true);
                    return;
                }
                WritePreferences();
            }
            catch (Exception ex) { Report(ex); }
        }
        private void WritePreferences()
        {
            draft.File.Save();
            LoadFiles();
            UpdateVolume();
            feed.Log("已保存「" + Titles[page] + "」。", Severity.Success);
            RenderPage();
            Toast(engine.Running ? "设置已保存。已有任务请在停止后重新启动以应用全部修改。" : "设置已保存。");
        }

        private static Border Group(string name, string glyph, params FrameworkElement[] rows)
        {
            var s = V.Stack(V.Row(V.Icon(glyph, 18, "blue"), V.T(name, 15, "ink", true).Space(10)).Space(0, 17, 0, 14));
            foreach (var row in rows)
            {
                if (row == null) continue;
                V.Put(s, V.Rule());
                V.Put(s, row);
            }
            var group = V.Box(s, "panel", 13, "line");
            group.Padding = new Thickness(22, 0, 22, 5);
            return group.Space(0, 0, 0, 15);
        }

        private static Grid Option(string title, string hint, FrameworkElement control)
        {
            var row = V.Grid("* a");
            row.MinHeight = hint.Length == 0 ? 56 : 65;
            var names = V.Stack(V.T(title, 13.5, "body", true));
            if (hint.Length != 0) V.Put(names, V.Note(hint, 12).Space(0, 3));
            V.Put(row, names.Align(HorizontalAlignment.Stretch).Space(0, 8, 14, 8));
            control.VerticalAlignment = VerticalAlignment.Center;
            V.Put(row, control, 1);
            AutomationProperties.SetName(control, title);
            return row;
        }
        private static Grid LongOption(string title, string hint, Control field, FrameworkElement extra = null)
        {
            var row = V.Grid("* a", "a a a").Space(0, 14, 0, 14);
            V.Put(row, V.T(title, 13, "body", true).Space(0, 0, 0, 8), 0, 0, 2);
            V.Put(row, field, 0, 1);
            if (extra != null) V.Put(row, extra.Space(9), 1, 1);
            if (hint.Length > 0) V.Put(row, V.Note(hint, 12).Space(0, 6), 0, 2, 2);
            AutomationProperties.SetName(field, title);
            return row;
        }
        private TextBox FieldFor(string key, string fallback = "", string placeholder = "", double width = Double.NaN)
        {
            string part = section;
            var field = V.Field(draft.Get(key, fallback, part), placeholder, width);
            field.TextChanged += delegate { Modify(part, key, field.Text.Trim()); };
            return field;
        }
        private CheckBox ToggleFor(string key, bool fallback = false)
        {
            string part = section;
            var toggle = V.Switch(draft.Yes(key, fallback, part), key);
            toggle.Click += delegate { Modify(part, key, toggle.IsChecked == true ? "是" : "否"); };
            return toggle;
        }

        private ComboBox Choose(string key, string[] items, string selected, double width = 184)
        {
            string part = section;
            var combo = V.Combo(items, selected, width);
            combo.SelectionChanged += delegate
            {
                var str = combo.SelectedItem as string;
                if (!String.IsNullOrEmpty(str)) Modify(part, key, key == Ini.Format ? str.ToLowerInvariant() : str);
            };
            return combo;
        }
        private FrameworkElement NumberField(string key, string defaults, string unit, double width = 120)
        {
            var input = FieldFor(key, defaults, "", width);
            input.HorizontalContentAlignment = HorizontalAlignment.Right;
            var suffix = V.T(unit, 12.5, "muted").Space(10);
            suffix.Width = 32;
            return V.Row(input, suffix);
        }

        private FrameworkElement CaptureSettings()
        {
            var format = Choose(Ini.Format, Ini.Formats, draft.VideoType);
            var segment = ToggleFor(Ini.Segment);
            var convert = ToggleFor(Ini.ConvertMp4);
            var encode = ToggleFor(Ini.Recode);
            var remove = ToggleFor(Ini.DeleteSource);
            var seconds = FieldFor(Ini.Seconds, "1800", "", 92);
            var presets = V.Combo(new[] { "自定义", "5 分钟", "10 分钟", "15 分钟", "30 分钟", "1 小时", "2 小时" }, "自定义", 122);
            string[] times = { "", "300", "600", "900", "1800", "3600", "7200" };
            Action updatePreset = delegate { presets.SelectedIndex = Math.Max(0, Array.IndexOf(times, seconds.Text)); };
            updatePreset();
            seconds.TextChanged += delegate { updatePreset(); };
            presets.SelectionChanged += delegate { if (presets.SelectedIndex > 0) seconds.Text = times[presets.SelectedIndex]; };
            var duration = V.Row(presets.Space(0, 0, 9), seconds, V.T("秒", 12, "muted").Space(9));
            var tools = Group("录制后处理", "cycle",
                Option("自动转换为 MP4", "使用 TS 录制时，直播正常结束后批量转换。", convert),
                Option("重新编码为 H.264", "提高播放器兼容性，转换需要更长时间。", encode),
                Option("转换后删除原文件", "开启后只保留 MP4 文件，节省磁盘空间。", remove));
            Action update = delegate
            {
                string selected = (string)format.SelectedItem;
                bool audio = selected.Contains("音频");
                segment.IsEnabled = selected != "FLV";
                duration.IsEnabled = segment.IsEnabled && segment.IsChecked == true;
                convert.IsEnabled = selected == "TS";
                remove.IsEnabled = encode.IsEnabled = convert.IsEnabled && convert.IsChecked == true;
                tools.Opacity = selected == "TS" ? 1 : .67;
                format.ToolTip = audio ? "仅保存音频" : "视频文件封装格式";
            };
            format.SelectionChanged += delegate { update(); };
            segment.Click += delegate { update(); };
            convert.Click += delegate { update(); };
            update();
            return V.Stack(Group("录制方案", "video",
                Option("默认画质", "已单独设置画质的直播间使用自己的设置。", Choose(Ini.Quality, Ini.Qualities, draft.Get(Ini.Quality, "原画"))),
                Option("保存格式", "长时间录制推荐 TS。MP3 和 M4A 只录音频。", format),
                Option("分段录制", "达到设定时长后创建下一个文件。FLV 不支持分段。", segment),
                Option("分段时长", "", duration)), tools);
        }

        private FrameworkElement SaveSettings()
        {
            var location = FieldFor(Ini.Location, "", "默认保存在程序目录下的 downloads");
            var browse = V.Button("选择目录", "files", delegate
            {
                using (var picker = new Forms.FolderBrowserDialog { Description = "选择录制文件保存位置", ShowNewFolderButton = true })
                {
                    if (Directory.Exists(location.Text)) picker.SelectedPath = location.Text;
                    else if (Directory.Exists(destination)) picker.SelectedPath = destination;
                    if (picker.ShowDialog() == Forms.DialogResult.OK) location.Text = picker.SelectedPath;
                }
            });
            var reset = V.Button("恢复默认", null, delegate { location.Clear(); }, "link");
            return V.Stack(Group("存储位置", "files",
                    LongOption("保存目录", "只影响新录制的文件，已保存的录像会留在原目录。", location, V.Row(browse, reset.Space(6))),
                    Option("最少预留空间", "磁盘剩余空间低于此值时，引擎会停止录制。", NumberField(Ini.Reserve, "1.0", "GB"))),
                Group("文件组织", "edit",
                    Option("按主播分文件夹", "", ToggleFor("保存文件夹是否以作者区分", true)),
                    Option("按日期分文件夹", "", ToggleFor("保存文件夹是否以时间区分")),
                    Option("按直播标题分文件夹", "", ToggleFor("保存文件夹是否以标题区分")),
                    Option("文件名包含直播标题", "", ToggleFor("保存文件名是否包含标题")),
                    Option("移除名称中的表情符号", "", ToggleFor("是否去除名称中的表情符号", true))));
        }
        private FrameworkElement DetectionSettings()
        {
            return V.Stack(Group("开播检测", "clock",
                    Option("检测间隔", "未开播时再次检查的间隔。引擎会在此基础上小幅浮动。", NumberField(Ini.Poll, "120", "秒")),
                    Option("并发检测数", "同一时间访问网络的线程数，建议保留 3。", NumberField(Ini.Workers, "3", "个")),
                    Option("地址读取间隔", "依次载入多个直播间时的等待时间。", NumberField(Ini.Delay, "0", "秒"))),
                Group("其他选项", "tune",
                    Option("强制使用 HTTPS 录制", "部分平台或自定义直播流不适用。", ToggleFor("是否强制启用https录制")),
                    Option("生成时间字幕文件", "仅在非分段视频录制时生效。", ToggleFor("生成时间字幕文件"))),
                V.NoteBox("直播间开播后会持续录制。检测间隔只影响等待开播的时间，过短可能触发平台访问限制。"));
        }
    }
}
