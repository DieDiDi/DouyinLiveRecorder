using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace QingLu
{
    internal sealed partial class StudioWindow
    {
        private const string RoomColumns = "2.7* 1.37* 1.04* .77* 84";
        private int roomFilter, roomPage;
        private const int RoomsPerPage = 50;
        private string roomSearch = "", lastHeroKey, quickText = "";
        private TextBlock heroTitle, heroDetail, heroTimer, roomFooter;
        private Border heroSignal, heroCall, summary;
        private StackPanel filterBar, tableBody;
        private ScrollViewer tableScroll;
        private Button prevRoom, nextRoom;
        private Grid roomFootGrid;
        private readonly Dictionary<RoomStatus, TextBlock> counters = new Dictionary<RoomStatus, TextBlock>();

        private void Dashboard()
        {
            var grid = V.Put(view, V.Grid("*", "a a 20 * a"));
            var buttons = V.Row(V.Button("批量导入", "batch", ImportRooms).Space(0, 0, rooms.Count > 0 ? 11 : 0),
                rooms.Count == 0 ? null : V.Button("添加直播间", "plus", delegate { EditRoom(null); }, "primary").Hint("添加直播间  Ctrl+N"));
            V.Put(grid, Header("直播监控", buttons));
            var hero = V.Grid();
            V.Put(hero, new WaveSurface());
            var status = V.Stack();
            heroSignal = V.Box(null, "transparent", 9);
            heroSignal.Height = heroSignal.Width = 16;
            heroTitle = V.T("", 22, "herotext", true);
            V.Put(status, V.Row(heroSignal.Space(0, 1, 10), heroTitle));
            heroDetail = V.Put(status, V.T("", 13, "herobody").Space(0, 8, 0, 19));
            heroCall = V.Box(null, "transparent", 10);
            heroTimer = V.T("", 17, "herobody", true);
            heroTimer.FontFamily = V.Latin;
            V.Put(status, V.Row(heroCall, heroTimer.Space(18)));
            V.Put(hero, status.Align(HorizontalAlignment.Left).Space(27, 18, 20, 18));
            var heroBox = V.Box(hero, "transparent", 15, "heroline");
            heroBox.Height = ActualHeight > 1 && ActualHeight < 690 || ActualHeight == 0 && Height < 690 ? 149 : 172;
            V.Put(grid, heroBox, 0, 1);
            lastHeroKey = "";
            var list = V.Grid("*", "62 38 * a");
            var toolbar = V.Put(list, V.Grid("* a").Space(21, 0, 20));
            filterBar = V.Put(toolbar, V.Row());
            var search = V.Search("搜索主播或直播间", roomSearch, delegate(string text)
            { roomSearch = text; roomPage = 0; FillRooms(true); }, out searchInput);
            search.Width = 210;
            V.Put(toolbar, search, 1);
            var head = V.Put(list, V.Grid(), 0, 1);
            head.Background = V.B("soft");
            var fields = new[] { "直播间", "监控状态", "录制画质", "启用", "操作" };
            var padded = V.Grid(RoomColumns).Space(22, 0, 19);
            V.Put(head, padded);
            for (int i = 0; i < fields.Length; ++i)
                V.Put(padded, V.T(fields[i], 12.5, "muted").Space(i == 3 ? 5 : i == 4 ? 17 : 0), i);
            tableBody = V.Stack();
            tableScroll = V.Scroll(tableBody);
            var scroll = tableScroll;
            scroll.ScrollChanged += delegate
            {
                padded.Margin = new Thickness(22, 0, 19 + Math.Max(0, scroll.ActualWidth - scroll.ViewportWidth), 0);
            };
            V.Put(list, tableScroll, 0, 2);
            roomFootGrid = V.Put(list, V.Grid("* a a"), 0, 3);
            roomFootGrid.Height = 44;
            V.Put(roomFootGrid, V.Rule().Align(HorizontalAlignment.Stretch, VerticalAlignment.Top), 0, 0, 3);
            roomFooter = V.Put(roomFootGrid, V.T("", 12, "muted").Space(22));
            prevRoom = V.Button("上页", null, delegate { roomPage--; FillRooms(true); }, "link", 30);
            nextRoom = V.Button("下页", null, delegate { roomPage++; FillRooms(true); }, "link", 30);
            V.Put(roomFootGrid, V.Row(prevRoom, nextRoom), 1);
            V.Put(roomFootGrid, V.Button("刷新", "cycle", Reload, "ghost", 30).Hint("重新读取配置  F5").Space(4, 0, 11), 2);
            var card = V.Box(list, "panel", 14, "line");
            card.AllowDrop = true;
            card.DragOver += delegate(object sender, DragEventArgs e) { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            card.Drop += delegate(object sender, DragEventArgs e)
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0) ShowImport(ReadImport(files[0]));
                e.Handled = true;
            };
            V.Put(grid, card, 0, 3);
            summary = V.Put(grid, RecordingPlan().Space(0, 16), 0, 4);
            Action compact = delegate
            {
                bool shortView = view.ActualHeight > 0 && view.ActualHeight < 592;
                heroBox.Height = shortView ? 146 : 172;
                status.Margin = new Thickness(27, shortView ? 8 : 14, 10, shortView ? 8 : 14);
                V.Show(summary, !shortView);
                V.Show(roomFootGrid, view.ActualHeight < 1 || view.ActualHeight > 515 || rooms.Count > RoomsPerPage);
            };
            grid.SizeChanged += delegate { compact(); };
            compact();
            RefreshDashboard(true);
        }

        private Border RecordingPlan()
        {
            var grid = V.Grid("a 1* 1.15* 1.22* a");
            grid.Height = 70;
            V.Put(grid, V.Row(V.Icon("tune", 18, "blue"), V.T("录制方案", 14, "ink", true).Space(9),
                new Border { Height = 22, Width = 1, Background = V.B("line") }.Space(22, 0, 0)).Space(21));
            string fmt = settings.VideoType;
            string[] titles = { "画质", "格式", "分段" };
            string[] values = { settings.Get(Ini.Quality, "原画"), fmt == "TS" && settings.Yes(Ini.ConvertMp4) ? "TS → MP4" : fmt,
                settings.Yes(Ini.Segment) ? Units.Duration(settings.Get(Ini.Seconds, "1800")) : "不分段" };
            for (int i = 0; i < titles.Length; i++)
            {
                var cell = V.Grid("a *").Space(20, 0, 2);
                V.Put(cell, V.T(titles[i], 12.5, "muted"));
                V.Put(cell, V.T(values[i], 13, "body", true).Space(9).Hint(values[i]), 1);
                V.Put(grid, cell, i + 1);
            }
            var edit = V.Plain(V.Row(V.T("调整", 13, "blue"), V.Icon("arrow", 15, "blue").Space(4)), delegate { Go(3); });
            edit.Width = 69;
            V.Put(grid, edit.Space(2, 0, 11), 4);
            return V.Box(grid, "panel", 13, "line");
        }

        private void RefreshDashboard(bool rebuild)
        {
            int enabled = rooms.Count(r => r.Enabled);
            bool running = engine.Running, stopping = running && engine.Stopping;
            bool retry = stopping && (DateTime.Now - engine.StopRequested).TotalSeconds > 10;
            bool notify = settings.Yes(Ini.NotifyOnly, false, Ini.Push);
            string key = running + "/" + stopping + "/" + retry + "/" + enabled + "/" + rooms.Count + "/" + feed.Stage + "/" +
                         feed.Loaded + "/" + feed.Active + "/" + feed.Problems;
            if (lastHeroKey != key)
            {
                lastHeroKey = key;
                heroTitle.Text = !running ? "监控未启动" : stopping ? "正在停止监控" : !feed.Loaded ? "正在启动" : notify ? "仅推送监控中" : "监控运行中";
                string tone = !running ? "faint" : stopping || !feed.Loaded ? "amber" : "aqua";
                heroSignal.Background = V.B(!running ? "#298491AB" : tone == "aqua" ? "#2D24BC99" : "#39E0A24B");
                heroSignal.Child = V.Dot(tone, 8);
                string detail = "已启用 " + enabled + " 个直播间";
                if (!running)
                    detail = enabled > 0 ? detail + (notify ? "，开播后仅推送消息" : "，开播后自动录制") :
                        rooms.Count == 0 ? "添加直播间后，轻录会在开播时自动录制" : "请先打开下方直播间的启用开关";
                else if (stopping) detail = retry ? "正在等待引擎退出，请勿强制关闭" : "等待录制程序完成文件写入…";
                else if (!feed.Loaded) detail = feed.Stage.Length > 0 ? feed.Stage + "，请稍候…" : "正在连接录制引擎…";
                else detail = "已启用 " + enabled + " 个直播间   ·   " + (notify ? "仅发送通知" : feed.Active + " 个录制中")
                    + (feed.Problems > 0 ? "   ·   " + feed.Problems + " 个异常" : "   ·   每 " + Units.Duration(settings.Get(Ini.Poll, "120")) + " 检测");
                heroDetail.Text = detail;
                string caption = !running ? rooms.Count == 0 ? "添加直播间" : "开始监控" : stopping ? retry ? "重试停止" : "正在停止" : "停止监控";
                var cta = V.Button(caption, running ? "stop" : rooms.Count == 0 ? "plus" : "play", ToggleEngine, running ? "danger" : "primary", 41);
                cta.IsEnabled = running ? !stopping || retry : rooms.Count == 0 || enabled > 0;
                heroCall.Child = cta;
            }
            heroTimer.Text = running ? Units.Elapsed(DateTime.Now - engine.Started) : "";
            if (rebuild) FillRooms(false);
            foreach (var pair in counters) pair.Value.Text = Units.Elapsed(DateTime.Now - pair.Key.Began);
        }

        private void FillRooms(bool reset)
        {
            filterBar.Children.Clear();
            var names = new[] { "全部", "录制中", "已停用", "异常" };
            var counts = new[] { rooms.Count, feed.Active, rooms.Count(r => !r.Enabled), feed.Problems };
            for (int i = 0; i < names.Length; i++)
            {
                if (i == 3 && counts[i] == 0 && roomFilter != 3) continue;
                int idx = i;
                bool selected = roomFilter == i;
                var group = V.Row(V.T(names[i], 13.5, selected ? "blue" : "muted", selected));
                if (counts[i] > 0 || i == 0)
                {
                    var count = V.Box(V.T(counts[i].ToString(), 11.5, selected ? "blue" : "muted", true).Align(HorizontalAlignment.Center),
                        selected ? "tint" : "soft", 6);
                    count.MinWidth = 21;
                    count.Height = 19;
                    count.Padding = new Thickness(5, 0, 5, 0);
                    V.Put(group, count.Space(6, 1));
                }
                var tab = V.Grid();
                V.Put(tab, V.Plain(group, delegate { roomFilter = idx; roomPage = 0; FillRooms(true); }, 35));
                if (selected)
                {
                    var marker = V.Box(null, "blue", 2);
                    marker.Height = 3;
                    marker.Width = 24;
                    V.Put(tab, marker.Align(HorizontalAlignment.Center, VerticalAlignment.Bottom));
                }
                tab.Height = 62;
                V.Put(filterBar, tab.Space(0, 0, 25));
            }
            double oldOffset = tableScroll.VerticalOffset;
            tableBody.Children.Clear();
            counters.Clear();
            string term = roomSearch.Trim();
            var result = rooms.Where(r =>
            {
                var status = feed.For(r);
                if (roomFilter == 1 && (status == null || !status.IsRecording)) return false;
                if (roomFilter == 2 && r.Enabled) return false;
                if (roomFilter == 3 && (status == null || !status.Problem)) return false;
                return (r.Title + " " + r.DisplayUrl + " " + r.Platform + " " + (status == null ? "" : status.Alias))
                    .IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
            }).ToList();
            roomPage = Math.Max(0, Math.Min(roomPage, (result.Count - 1) / RoomsPerPage));
            foreach (var room in result.Skip(RoomsPerPage * roomPage).Take(RoomsPerPage))
            {
                V.Put(tableBody, RoomRow(room));
                V.Put(tableBody, V.Rule().Space(21, 0, 20));
            }
            if (result.Count == 0)
            {
                string label = rooms.Count == 0 ? "添加你的第一个直播间" : term.Length > 0 ? "没有匹配的直播间" :
                    roomFilter == 1 ? "当前没有正在录制的直播" : roomFilter == 2 ? "没有停用的直播间" : "暂时没有异常";
                string note = rooms.Count == 0 ? "粘贴直播间链接，或拖入 TXT / INI 地址列表" : "切换到全部直播间查看其他任务";
                var empty = V.Empty("monitor", label, note);
                empty.Margin = new Thickness(0, 16, 0, 16);
                V.Put(tableBody, empty);
            }
            else if (roomFilter == 0 && term.Length == 0 && result.Count < 3)
                V.Put(tableBody, QuickAdd().Space(21, 15, 20, 14));
            roomFooter.Text = "共 " + result.Count + " 个直播间" + (result.Count > RoomsPerPage ? "    第 " + (roomPage + 1) + " 页" : "");
            V.Show(prevRoom, result.Count > RoomsPerPage);
            V.Show(nextRoom, result.Count > RoomsPerPage);
            prevRoom.IsEnabled = roomPage > 0;
            nextRoom.IsEnabled = result.Count > (roomPage + 1) * RoomsPerPage;
            tableScroll.ScrollToVerticalOffset(reset ? 0 : oldOffset);
        }

        private FrameworkElement QuickAdd()
        {
            var line = V.Grid();
            var entry = V.Put(line, V.Field(quickText, "粘贴直播间链接或分享文字，按 Enter 快速添加"));
            entry.Height = 42;
            entry.Padding = new Thickness(40, 0, 91, 0);
            entry.Background = V.B("soft");
            entry.BorderBrush = V.B("line");
            V.Put(line, V.Icon("link", 17, "faint").Align(HorizontalAlignment.Left).Space(14));
            Action submit = delegate
            {
                if (String.IsNullOrWhiteSpace(entry.Text)) { entry.Focus(); return; }
                try
                {
                    var room = Room.Parse(Room.Extract(entry.Text), -1, true);
                    if (rooms.Any(r => r.Key == room.Key)) throw new ArgumentException("这个直播间已在列表中。");
                    quickText = "";
                    CommitRooms(doc => doc.Lines.Add(room.Serialize()), "已添加直播间。", false);
                }
                catch (Exception ex) { Report(ex); entry.Focus(); }
            };
            var add = V.Button("添加", "plus", submit, "link", 32).Align(HorizontalAlignment.Right).Space(0, 0, 6);
            add.IsEnabled = entry.Text.Trim().Length != 0;
            V.Put(line, add);
            entry.TextChanged += delegate { quickText = entry.Text; add.IsEnabled = entry.Text.Trim().Length != 0; };
            entry.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { submit(); e.Handled = true; }
            };
            DataObject.AddPastingHandler(entry, delegate(object sender, DataObjectPastingEventArgs e)
            {
                string text = e.DataObject.GetData(DataFormats.UnicodeText) as string;
                if (text != null && text.Trim().IndexOfAny(new[] { '\r', '\n' }) >= 0)
                {
                    e.CancelCommand();
                    ShowImport(text);
                }
            });
            return line;
        }

        private FrameworkElement RoomRow(Room room)
        {
            var live = feed.For(room);
            bool session = engine.Running;
            string alias = room.Name;
            if (alias.Length == 0 && live != null) alias = live.Alias;
            var grid = V.Grid(RoomColumns).Space(22, 0, 19);
            grid.Height = 79;
            var identity = V.Put(grid, V.Grid("a *"));
            V.Put(identity, V.PlatformMark(room.Platform).Hint(room.Platform).Space(0, 0, 13));
            string name = alias.Length > 0 ? alias : room.Title;
            string detail = (alias.Length > 0 ? room.Platform + "  ·  " : "") + room.DisplayUrl;
            var title = V.Stack(V.T(name, 14, "ink", true).Hint(name), V.T(detail, 11.5, "muted").Hint(room.DisplayUrl).Space(0, 5));
            V.Put(identity, title.Align(HorizontalAlignment.Stretch).Space(0, 0, 12), 1);
            string state = !room.Enabled ? live != null && live.IsRecording ? "停用中" : "已停用" :
                room.Platform == "其他平台" ? "检查链接" : !session ? "待启动" : engine.Stopping ? "停止中" : live == null ? "等待检测" : live.State;
            bool bad = state == "重试中" || state == "录制出错" || state == "检查链接";
            string tone = state == "录制中" ? "red" : bad ? "amber" : state == "直播中" ? "aqua" : !session || !room.Enabled ? "muted" : "blue";
            string fill = tone == "red" ? "redbg" : tone == "amber" ? "amberbg" : tone == "aqua" ? "mint" : tone == "muted" ? "soft" : "tint";
            var tag = V.Box(V.Row(V.Dot(tone == "muted" ? "faint" : tone, 6), V.T(state, 12, tone).Space(6)), fill, 7);
            tag.Padding = new Thickness(10, 5, 10, 5);
            var stateCol = V.Stack(tag).Align(HorizontalAlignment.Left);
            if (live != null && live.IsRecording)
                counters[live] = V.Put(stateCol, V.T(Units.Elapsed(DateTime.Now - live.Began), 12, "muted").Align(HorizontalAlignment.Center).Space(0, 3));
            V.Put(grid, stateCol, 1);
            string quality = room.Quality.Length > 0 ? room.Quality : settings.Get(Ini.Quality, "原画");
            if (live != null && live.IsRecording && live.Quality.Length > 0) quality = live.Quality;
            V.Put(grid, V.T(quality, 13, "body").Hint(room.Quality.Length == 0 ? "跟随录制方案" : "单独设置的画质"), 2);
            var toggle = V.Switch(room.Enabled, "启用 " + name);
            toggle.Cursor = Cursors.Hand;
            toggle.HorizontalAlignment = HorizontalAlignment.Left;
            toggle.ToolTip = room.Enabled ? "停用此直播间" : "启用此直播间";
            toggle.Click += delegate { toggle.IsChecked = room.Enabled; ChangeRoomState(room); };
            V.Put(grid, toggle, 3);
            var edit = V.IconButton("edit", "编辑直播间", delegate { EditRoom(room); });
            Button more = null;
            more = V.IconButton("more", "更多操作", delegate { MoreActions(room, more); });
            V.Put(grid, V.Row(edit, more.Space(2)), 4);
            var container = V.Box(grid, "transparent", 0);
            container.MouseEnter += delegate { container.Background = V.B("soft"); };
            container.MouseLeave += delegate { container.Background = V.B("transparent"); };
            return container;
        }
    }
}
