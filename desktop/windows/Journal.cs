using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace QingLu
{
    internal sealed partial class StudioWindow
    {
        private int logKind, logPage;
        private string logTerm = "";
        private StackPanel logBody;
        private TextBlock logCount;
        private ScrollViewer logScroll;
        private Button prevLog, nextLog;
        private const int LogsPerPage = 80;

        private void Journal()
        {
            var grid = V.Put(view, V.Grid("*", "a * a"));
            V.Put(grid, Header("运行日志", V.Row(V.Button("复制记录", "copy", delegate
            {
                var lines = MatchedLogs().ToList();
                if (lines.Count == 0) { Toast("当前没有可复制的记录。", true); return; }
                Clipboard.SetText(String.Join(Environment.NewLine, lines.Select(log => log.ToString())));
                Toast("已复制 " + lines.Count + " 条记录。");
            }).Space(0, 0, 10), V.Button("打开日志目录", "files", delegate { Explore(Path.Combine(root, "logs")); }, "primary"))));
            var list = V.Grid("*", "67 38 * 48");
            var tools = V.Grid("a * a").Space(20, 0, 20);
            var levels = V.Combo(new[] { "全部级别", "错误与提醒", "仅错误", "仅成功" }, "全部级别", 135);
            levels.Height = 35;
            levels.SelectedIndex = logKind;
            levels.SelectionChanged += delegate { logKind = levels.SelectedIndex; logPage = 0; FillJournal(); };
            V.Put(tools, levels);
            var search = V.Search("搜索日志", logTerm, delegate(string input) { logTerm = input; logPage = 0; FillJournal(); }, out searchInput);
            search.Width = 212;
            V.Put(tools, search, 2);
            V.Put(list, tools);
            var headings = V.Grid("112 92 *").Space(22, 0, 19);
            V.Put(headings, V.T("时间", 12, "muted"));
            V.Put(headings, V.T("级别", 12, "muted"), 1);
            V.Put(headings, V.T("事件", 12, "muted"), 2);
            V.Put(list, V.Box(headings, "soft", 0), 0, 1);
            logBody = V.Stack();
            logScroll = V.Scroll(logBody);
            V.Put(list, logScroll, 0, 2);
            var bottom = V.Put(list, V.Grid("* a a").Space(21, 0, 14), 0, 3);
            V.Put(list, V.Rule().Align(HorizontalAlignment.Stretch, VerticalAlignment.Top), 0, 3);
            logCount = V.Put(bottom, V.T("", 12, "muted"));
            prevLog = V.Button("上一页", null, delegate { --logPage; FillJournal(); }, "link", 31);
            nextLog = V.Button("下一页", null, delegate { ++logPage; FillJournal(); }, "link", 31);
            V.Put(bottom, V.Row(prevLog, nextLog), 1);
            V.Put(bottom, V.Button("清空列表", "remove", delegate
            {
                Confirm("清空本次运行记录？", "只会清除当前窗口中的记录，磁盘上的引擎日志将保留。", "清空",
                    delegate { feed.Events.Clear(); FillJournal(); }, true);
            }, "ghost", 31), 2);
            V.Put(grid, V.Box(list, "panel", 13, "line"), 0, 1);
            V.Put(grid, V.Note("本页仅保留本次运行的最近 600 条事件。引擎原始日志可能包含直播地址和登录信息，请谨慎分享。", 12).Space(3, 13), 0, 2);
            FillJournal();
        }
        private System.Collections.Generic.IEnumerable<Activity> MatchedLogs()
        {
            return feed.Events.Where(log => (logKind == 0 || (logKind == 1 && (log.Level == Severity.Error || log.Level == Severity.Warning)) ||
                (logKind == 2 && log.Level == Severity.Error) || (logKind == 3 && log.Level == Severity.Success)) &&
                log.ToString().IndexOf(logTerm.Trim(), StringComparison.OrdinalIgnoreCase) >= 0);
        }
        private void FillJournal()
        {
            var logs = MatchedLogs().Reverse().ToList();
            logBody.Children.Clear();
            logPage = Math.Max(0, Math.Min(logPage, (logs.Count - 1) / LogsPerPage));
            logCount.Text = "共 " + logs.Count + " 条事件" + (logs.Count > LogsPerPage ? "    ·    第 " + (logPage + 1) + " 页" : "");
            V.Show(prevLog, logs.Count > LogsPerPage);
            V.Show(nextLog, logs.Count > LogsPerPage);
            prevLog.IsEnabled = logPage > 0;
            nextLog.IsEnabled = (logPage + 1) * LogsPerPage < logs.Count;
            foreach (var log in logs.Skip(logPage * LogsPerPage).Take(LogsPerPage))
            {
                var row = V.Grid("112 92 *").Space(22, 0, 20);
                row.MinHeight = 56;
                var time = V.T(log.Time.ToString("HH:mm:ss"), 13, "muted");
                time.FontFamily = V.Latin;
                V.Put(row, time.Hint(log.Time.ToString("yyyy-MM-dd HH:mm:ss")));
                string color = log.Level == Severity.Error ? "red" : log.Level == Severity.Warning ? "amber" : log.Level == Severity.Success ? "aqua" : "blue";
                string fill = color == "red" ? "redbg" : color == "amber" ? "amberbg" : color == "aqua" ? "mint" : "tint";
                var label = V.Box(V.T(log.Label, 12, color), fill, 6).Align(HorizontalAlignment.Left);
                label.Padding = new Thickness(10, 4, 10, 4);
                V.Put(row, label, 1);
                V.Put(row, V.Note(log.Body, 13, "body").Space(0, 12, 0, 12), 2);
                V.Put(logBody, row);
                V.Put(logBody, V.Rule().Space(21, 0, 19));
            }
            if (logs.Count == 0) V.Put(logBody, V.Empty("log", "没有符合条件的日志", "开始监控后，可在此查看运行事件。"));
            logScroll.ScrollToTop();
        }
    }
}
