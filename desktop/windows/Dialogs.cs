using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace QingLu
{
    internal sealed partial class StudioWindow
    {
        private IInputElement priorFocus;
        private void Modal(string title, FrameworkElement body, FrameworkElement actions, double width = 488, Control focus = null)
        {
            V.Show(toastBox, false);
            if (modalLayer.Visibility != Visibility.Visible) priorFocus = Keyboard.FocusedElement;
            modalLayer.Children.Clear();
            V.Show(modalLayer, true);
            shell.IsHitTestVisible = false;
            var panel = V.Grid("*", "a * a");
            var head = V.Put(panel, V.Grid("* a").Space(26, 19, 19, 17));
            V.Put(head, V.T(title, 19, "ink", true));
            var close = V.Put(head, V.IconButton("close", "关闭  Esc", CloseModal, 31), 1);
            var scroll = V.Scroll(body);
            scroll.Margin = new Thickness(26, 0, 26, 0);
            V.Put(panel, scroll, 0, 1);
            V.Put(panel, actions.Align(HorizontalAlignment.Right).Space(22, 23, 26, 23), 0, 2);
            var box = V.Box(panel, "panel", 17, "line");
            box.Width = width;
            box.MaxHeight = Math.Max(350, ActualHeight - 56);
            box.Align(HorizontalAlignment.Center);
            box.Effect = new System.Windows.Media.Effects.DropShadowEffect { Opacity = .13, BlurRadius = 32, ShadowDepth = 6 };
            V.Put(modalLayer, box);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (box.IsVisible) (focus ?? close).Focus();
            }));
        }
        private void CloseModal()
        {
            V.Show(modalLayer, false);
            modalLayer.Children.Clear();
            shell.IsHitTestVisible = true;
            if (priorFocus != null) Keyboard.Focus(priorFocus);
            priorFocus = null;
        }
        private FrameworkElement Actions(string text, Action commit, bool danger = false)
        {
            var button = V.Button(text, null, commit, danger ? "danger" : "primary");
            button.IsDefault = true;
            return V.Row(V.Button("取消", null, CloseModal, "outline").Space(0, 0, 10), button);
        }
        private void Confirm(string title, string message, string approve, Action next, bool danger)
        {
            Modal(title, V.Note(message, 14, "body"), Actions(approve, delegate { CloseModal(); next(); }, danger), 456);
        }
        private void Help()
        {
            var contents = V.Stack();
            string[][] rows = {
                new[] { "添加直播间", "粘贴直播间网址或分享文字。也可以把 TXT、INI 地址列表拖到监控列表中，每行一个链接。批量导入保留画质、主播名和行首 # 停用标记。" },
                new[] { "开始监控", "启用开关决定哪些直播间参与监控。点击「开始监控」后，检测到开播时才会录制。抖音需要有效的 Cookie，可在「网络与登录」中更新。" },
                new[] { "安全停止", "停用单个直播间会在引擎下次读取列表时生效。结束全部监控时会向本次引擎发出 Ctrl+C。请等到显示「监控未启动」再关机，手动停止时可能保留 TS 分段。" },
                new[] { "查找文件", "在「录制文件」中播放或定位录像。默认保存在程序目录下的 downloads。点击 TS 分段右侧的转换按钮可另存为 MP4，此操作保留原文件。" },
                new[] { "配置与隐私", "界面沿用 config 文件夹内的配置。保存前自动备份，最近 10 份保存在 backup_config\\QingLu。配置、引擎日志和备份可能含有登录信息，请勿分享。" },
                new[] { "快捷键", "Ctrl+N  添加直播间      Ctrl+F  搜索      Ctrl+S  保存设置\nF5  刷新当前页              Esc  关闭对话框" }
            };
            foreach (var row in rows)
            {
                V.Put(contents, V.T(row[0], 14, "ink", true).Space(0, 0, 8, 5));
                V.Put(contents, V.Note(row[1]).Space(0, 0, 10, 17));
            }
            V.Put(contents, V.Note("轻录 1.0   ·   录制引擎 DouyinLiveRecorder v4.0.7 / Hmily\n请仅录制你有权保存的内容。", 12));
            Modal("使用帮助", contents, V.Row(
                V.Button("创建桌面快捷方式", "open", delegate
                {
                    bool created = Shortcut.Create(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        System.Reflection.Assembly.GetExecutingAssembly().Location);
                    Toast(created ? "已在桌面创建轻录快捷方式。" : "桌面上已有同名快捷方式，已保留。");
                }, "link").Space(0, 0, 12),
                V.Button("打开备份目录", "files", delegate { Explore(Path.Combine(root, "backup_config")); }, "outline").Space(0, 0, 10),
                V.Button("知道了", null, CloseModal, "primary")), 554);
        }
        private void CommitRooms(Action<TextConfig> edit, string log, bool close = true)
        {
            var doc = new TextConfig(urlPath);
            if (!roomFile.IsCurrent())
            {
                LoadFiles();
                if (close) CloseModal();
                RenderPage();
                Toast("列表刚刚被更新，已重新读取。请检查后再提交。", true);
                return;
            }
            edit(doc);
            doc.Save();
            if (close) CloseModal();
            LoadFiles();
            feed.Log(log, Severity.Success);
            if (page != 0 || loadFailure != null || rooms.Count == 0) RenderPage();
            else RefreshDashboard(true);
            Toast(log);
        }

        private void EditRoom(Room original)
        {
            bool add = original == null;
            var url = V.Field(add ? "" : original.Url, "粘贴直播间链接或分享文字");
            var name = V.Field(add ? "" : original.Name, "可选，留空时由引擎识别主播名");
            var choices = (new[] { "跟随全局" }).Concat(Ini.Qualities);
            var quality = V.Combo(choices, add || original.Quality.Length == 0 ? "跟随全局" : original.Quality);
            var enabled = V.Switch(add || original.Enabled, "启用此直播间");
            var detail = V.T("支持直播间页面、抖音分享链接和直播流直链", 12, "muted");
            Action preview = delegate
            {
                try
                {
                    var room = Room.Parse(Room.Extract(url.Text), -1, true);
                    detail.Text = room.Platform + "   ·   " + room.DisplayUrl + (room.Url != Room.Extract(url.Text) ? "   ·   将使用标准地址" : "");
                    detail.Foreground = V.B("blue");
                }
                catch (Exception)
                {
                    detail.Text = "支持直播间页面、抖音分享链接和直播流直链";
                    detail.Foreground = V.B("muted");
                }
            };
            url.TextChanged += delegate { preview(); };
            preview();
            var form = V.Stack(V.T("直播间地址", 13, "body", true).Space(0, 0, 0, 9), url, detail.Space(0, 7, 0, 18));
            var comboRow = V.Grid("1.6* 14 1*");
            V.Put(comboRow, V.Stack(V.T("主播名称", 13, "body", true).Space(0, 0, 0, 8), name));
            V.Put(comboRow, V.Stack(V.T("录制画质", 13, "body", true).Space(0, 0, 0, 8), quality), 2);
            V.Put(form, comboRow);
            var enableRow = V.Grid("* a").Space(0, 22, 0, 0);
            V.Put(enableRow, V.T("参与监控", 13.5, "body", true));
            V.Put(enableRow, enabled, 1);
            V.Put(form, enableRow);
            if (!add && engine.Running)
            {
                url.IsReadOnly = true;
                enabled.IsEnabled = false;
                V.Put(form, V.NoteBox("监控期间地址已锁定。画质和名称修改会在下次启动生效。若要停录，请使用列表开关。").Space(0, 16));
            }
            Action save = delegate
            {
                Room room;
                try
                {
                    room = Room.Input(Room.Extract(url.Text), name.Text, quality.SelectedIndex == 0 ? "" : (string)quality.SelectedItem, enabled.IsChecked == true);
                    if (rooms.Any(x => x != original && x.Key == room.Key)) throw new ArgumentException("这个直播间已在列表中，请直接编辑已有条目。");
                }
                catch (Exception ex) { Report(ex); url.Focus(); return; }
                if (add) { roomSearch = ""; roomFilter = 0; roomPage = rooms.Count / RoomsPerPage; }
                CommitRooms(delegate(TextConfig doc)
                {
                    if (add) doc.Lines.Add(room.Serialize());
                    else doc.Lines[original.Line] = room.Serialize();
                }, add ? "已添加直播间。" : "已保存直播间设置。");
                if (add) RenderPage();
            };
            Modal(add ? "添加直播间" : "编辑直播间", form, Actions(add ? "添加直播间" : "保存修改", save), 512, add ? url : name);
        }

        private void ChangeRoomState(Room room)
        {
            Action run = delegate
            {
                CommitRooms(delegate(TextConfig file)
                {
                    string line = file.Lines[room.Line];
                    int leading = line.Length - line.TrimStart().Length;
                    file.Lines[room.Line] = room.Enabled ? line.Insert(leading, "#") :
                        line.Substring(0, leading) + line.TrimStart().TrimStart('#').TrimStart();
                    if (!room.Enabled) feed.Reactivate(room);
                }, room.Enabled ? engine.Running ? "已提交停用，等待引擎读取列表。" : "已停用该直播间。" : "已启用该直播间。", false);
            };
            if (room.Enabled && engine.Running)
                Confirm("停用这个直播间？", "「" + room.Title + "」将停止监控，正在进行的录制也会结束。其他直播间不受影响。", "停用", run, true);
            else run();
        }

        private void MoreActions(Room room, Button anchor)
        {
            var menu = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Bottom, AllowsTransparency = true, StaysOpen = false, PopupAnimation = PopupAnimation.Fade };
            var choices = V.Stack();
            Action<string, string, Action> add = delegate(string label, string glyph, Action callback)
            {
                string color = glyph == "remove" ? "red" : "body";
                var choice = V.Plain(V.Row(V.Icon(glyph, 16, color), V.T(label, 13, color).Space(9)),
                    delegate { menu.IsOpen = false; callback(); }, 36);
                choice.HorizontalContentAlignment = HorizontalAlignment.Left;
                choice.Padding = new Thickness(11, 0, 16, 0);
                V.Put(choices, choice);
            };
            if (room.Platform != "自定义流" && room.Platform != "其他平台")
                add("打开直播间", "open", delegate { Process.Start(new ProcessStartInfo(room.Url) { UseShellExecute = true }); });
            add("复制地址", "copy", delegate { Clipboard.SetText(room.Url); Toast("直播间地址已复制。"); });
            V.Put(choices, V.Rule().Space(6, 4, 6, 4));
            add("移除直播间", "remove", delegate { RemoveRoom(room); });
            menu.Child = V.Box(choices, "panel", 10, "stroke", 5);
            menu.HorizontalOffset = -96;
            menu.IsOpen = true;
        }
        private void RemoveRoom(Room room)
        {
            if (engine.Running) { Toast("请先停止监控再移除地址。若要单独停录，请使用「启用」开关。", true); return; }
            Confirm("移除直播间？", "将从监控列表中移除「" + room.Title + "」。已经保存的录制文件会保留。", "移除",
                delegate { CommitRooms(doc => doc.Lines.RemoveAt(room.Line), "已移除直播间。", false); }, true);
        }
    }
}
