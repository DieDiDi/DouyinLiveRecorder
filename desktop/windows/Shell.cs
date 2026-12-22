using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace QingLu
{
    internal sealed partial class StudioWindow : Window
    {
        private readonly string root, iniPath, urlPath;
        private readonly bool checking;
        private readonly Engine engine = new Engine();
        private readonly Telemetry feed = new Telemetry();
        private readonly DispatcherTimer pulse = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        private readonly DispatcherTimer toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.6) };
        private TextConfig roomFile;
        private List<Room> rooms = new List<Room>();
        private Ini settings;
        private string loadFailure, destination, lastFileStamp;
        private Forms.NotifyIcon tray;
        private Drawing.Icon trayIcon;
        private Forms.ToolStripMenuItem trayToggle;
        private Grid canvas, shell, view, modalLayer;
        private Border toastBox, volumeBar;
        private TextBlock volumeText, driveLabel;
        private readonly List<Button> navigation = new List<Button>();
        private static readonly string[] Titles = { "直播监控", "录制文件", "运行日志", "录制设置", "网络与登录", "消息推送" };
        private static readonly string[] NavIcons = { "monitor", "library", "log", "tune", "globe", "bell" };
        private int page, ticks;
        private bool closeWhenDone, exitConfirmed, dirty;
        private TextBox searchInput;
        private Action saveSettings;
        private long freeSpace = -1;
        private double diskFraction = 0;
        private int lastRevision, lastLogRevision;
        private Button runningLabel;
        private TextBlock runningLabelText;

        public StudioWindow(string baseDir, bool preview)
        {
            root = baseDir;
            checking = preview;
            iniPath = Path.Combine(root, "config", "config.ini");
            urlPath = Path.Combine(root, "config", "URL_config.ini");
            Title = "轻录直播助手";
            FontFamily = V.Font;
            FontSize = 14;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Width = Math.Min(1180, SystemParameters.WorkArea.Width * .94);
            Height = Math.Min(796, SystemParameters.WorkArea.Height * .94);
            MinWidth = Math.Min(786, SystemParameters.WorkArea.Width);
            MinHeight = Math.Min(540, SystemParameters.WorkArea.Height);
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6),
                GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            StateChanged += delegate { FixMaximize(); };
            Closing += HandleClosing;
            Closed += delegate
            {
                pulse.Stop();
                toastTimer.Stop();
                if (pendingScan != null) { pendingScan.Cancel(); pendingScan.Dispose(); pendingScan = null; }
                engine.Dispose();
                if (tray != null) { tray.Visible = false; tray.Dispose(); }
                if (trayIcon != null) trayIcon.Dispose();
            };
            PreviewKeyDown += KeyboardShortcut;
            toastTimer.Tick += delegate { toastTimer.Stop(); V.Show(toastBox, false); };
            LoadFiles();
            feed.Log("轻录已就绪，已载入 " + rooms.Count + " 个直播间。");
            BuildShell();
            if (!checking)
            {
                CreateTray();
                pulse.Tick += delegate { Tick(); };
                pulse.Start();
                if (Engine.AlreadyRunning(root))
                    Toast("同目录的录制程序已在独立运行，请先在原窗口按 Ctrl+C 停止。", true);
            }
        }

        private void BuildShell()
        {
            Background = V.B("bg");
            Foreground = V.B("ink");
            canvas = V.Grid();
            canvas.Background = V.B("bg");
            shell = V.Put(canvas, V.Grid("196 *"));
            var side = V.Grid("*", "a a * a a");
            var sidebar = V.Box(side, "panel", 0, "line");
            sidebar.BorderThickness = new Thickness(0, 0, 1, 0);
            V.Put(shell, sidebar);
            var brand = V.Row(V.Brand(39), V.Stack(V.T("轻录", 21, "ink", true), V.T("直播录制助手", 11, "muted").Space(0, 1)).Space(12));
            brand.MouseLeftButtonDown += DragTop;
            V.Put(side, brand.Space(25, 28, 10, 30));
            var nav = V.Put(side, V.Stack(), 0, 1);
            nav.Margin = new Thickness(14, 0, 14, 0);
            navigation.Clear();
            for (int i = 0; i < Titles.Length; i++)
            {
                if (i == 0 || i == 3)
                {
                    if (i == 3) V.Put(nav, V.Rule().Space(12, 15, 12, 19));
                    V.Put(nav, V.T(i == 0 ? "工作台" : "偏好设置", 11.5, "faint").Space(15, 0, 0, 10));
                }
                int target = i;
                var button = V.Plain(null, delegate { Go(target); }, 44);
                button.HorizontalContentAlignment = HorizontalAlignment.Left;
                button.Padding = new Thickness(15, 0, 6, 0);
                System.Windows.Automation.AutomationProperties.SetName(button, Titles[i]);
                navigation.Add(V.Put(nav, button.Space(0, 0, 0, 4)));
            }
            var disk = V.Grid("*", "a a a");
            V.Put(disk, V.Row(V.Icon("disk", 17, "muted"), driveLabel = V.T("存储空间", 12, "body", true).Space(8)));
            volumeBar = V.Box(null, "blue", 3);
            volumeBar.HorizontalAlignment = HorizontalAlignment.Left;
            var track = V.Box(volumeBar, "line", 3);
            track.Height = 5;
            track.SizeChanged += delegate { volumeBar.Width = Math.Max(0, track.ActualWidth * diskFraction); };
            V.Put(disk, track.Space(0, 12, 0, 9), 0, 1);
            volumeText = V.Put(disk, V.T("", 11.5, "muted"), 0, 2);
            var storage = V.Plain(disk, OpenDestination, 96, "soft").Hint("打开录制目录");
            storage.Padding = new Thickness(14, 10, 14, 10);
            storage.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            V.Put(side, storage.Space(17, 0, 17, 14), 0, 3);
            var footer = V.Grid("* a");
            V.Put(footer, V.Plain(V.Row(V.Icon("help", 17), V.T("使用帮助", 12.5, "muted").Space(7)), Help, 34));
            var version = V.T("v1.0", 11.5, "faint");
            version.FontFamily = V.Latin;
            V.Put(footer, version.Hint("轻录 1.0  ·  DouyinLiveRecorder 4.0.7"), 1);
            V.Put(side, footer.Space(16, 0, 24, 15), 0, 4);

            var right = V.Put(shell, V.Grid("*", "42 *"), 1);
            var top = V.Put(right, V.Grid("* a"));
            top.Background = V.B("transparent");
            var drag = V.Put(top, V.Box(null, "transparent", 0));
            drag.MouseLeftButtonDown += DragTop;
            runningLabelText = V.T("监控中", 12, "aqua");
            runningLabel = V.Plain(V.Row(V.Dot("aqua"), runningLabelText.Space(8)), delegate { Go(0); }, 29);
            runningLabel.Padding = new Thickness(10, 0, 10, 0);
            V.Put(top, runningLabel.Align(HorizontalAlignment.Left).Hint("回到直播监控").Space(21, 4));
            var caption = V.Row(
                V.IconButton(V.Dark ? "sun" : "moon", V.Dark ? "浅色模式" : "深色模式", FlipTheme, 31, "muted", 16),
                V.IconButton("tray", "收起到系统托盘", HideToTray, 31, "muted", 17).Space(4),
                new Border { Background = V.B("stroke"), Width = 1, Height = 15, Margin = new Thickness(12, 0, 9, 0) },
                V.IconButton("minus", "最小化", delegate { WindowState = WindowState.Minimized; }, 32, "body", 17),
                V.IconButton("max", "最大化 / 还原", SwitchMaximize, 32, "body", 15).Space(4),
                V.IconButton("close", "关闭", Close, 32, "body", 17).Space(4)
            );
            V.Put(top, caption.Space(0, 0, 10), 1);
            view = V.Put(right, V.Grid().Space(32, 3, 32, 25), 0, 1);
            modalLayer = V.Put(canvas, V.Grid());
            modalLayer.Background = V.B("#640D193B");
            KeyboardNavigation.SetTabNavigation(modalLayer, KeyboardNavigationMode.Cycle);
            V.Show(modalLayer, false);
            toastBox = V.Put(canvas, V.Box(null, "ink", 10));
            toastBox.Align(HorizontalAlignment.Center, VerticalAlignment.Bottom).Space(16, 0, 16, 30);
            toastBox.MaxWidth = 650;
            toastBox.IsHitTestVisible = false;
            V.Show(toastBox, false);
            Content = canvas;
            shell.SizeChanged += delegate { ResizeShell(brand, nav, storage, footer); };
            ResizeShell(brand, nav, storage, footer);
            FixMaximize();
            UpdateVolume();
            RenderPage();
        }

        private void ResizeShell(StackPanel brand, StackPanel nav, Button storage, Grid footer)
        {
            bool narrow = (ActualWidth > 1 ? ActualWidth : Width) < 970;
            double height = ActualHeight > 1 ? ActualHeight : Height;
            bool compact = height < 650;
            shell.ColumnDefinitions[0].Width = new GridLength(narrow ? 78 : 196);
            brand.Margin = new Thickness(narrow ? 18 : 25, compact ? 14 : 28, 9, compact ? 17 : 30);
            V.Show(brand.Children[1], !narrow);
            brand.ToolTip = narrow ? Title : null;
            V.Show(storage, !narrow && height >= 575);
            storage.Height = compact ? 76 : 96;
            storage.Margin = new Thickness(17, 0, 17, compact ? 5 : 14);
            footer.Margin = new Thickness(narrow ? 8 : 16, 0, narrow ? 8 : 24, compact ? 7 : 15);
            V.Show(footer.Children[1], !narrow);
            V.Show(((StackPanel)((Button)footer.Children[0]).Content).Children[1], !narrow);
            if (narrow) ((Button)footer.Children[0]).ToolTip = "使用帮助";
            nav.Margin = new Thickness(narrow ? 12 : 14, 0, narrow ? 12 : 14, 0);
            foreach (var label in nav.Children.OfType<TextBlock>()) V.Show(label, !narrow);
            foreach (var item in navigation) item.Height = compact ? 38 : 44;
            view.Margin = new Thickness(narrow ? 23 : 32, compact ? 0 : 3, narrow ? 23 : 32, compact ? 17 : 25);
            FormatNavigation(narrow);
        }

        private void FormatNavigation(bool narrow)
        {
            for (int i = 0; i < navigation.Count; i++)
            {
                bool active = i == page;
                var button = navigation[i];
                button.Background = V.B(active ? "tint" : "transparent");
                button.Content = V.Row(V.Icon(NavIcons[i], narrow ? 21 : 19, active ? "blue" : "muted"),
                    narrow ? null : V.T(Titles[i], 15, active ? "blue" : "body", active).Space(13));
                button.ToolTip = narrow ? Titles[i] : null;
                button.Padding = new Thickness(narrow ? 0 : 15, 0, narrow ? 0 : 6, 0);
                button.HorizontalContentAlignment = narrow ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            }
        }

        private void RenderPage()
        {
            if (pendingScan != null) { pendingScan.Cancel(); pendingScan.Dispose(); pendingScan = null; }
            dirty = false;
            saveSettings = null;
            searchInput = null;
            FormatNavigation(shell.ColumnDefinitions[0].Width.Value < 100);
            view.Children.Clear();
            UpdateTray();
            if (loadFailure != null)
            {
                var error = V.Stack(V.NoteBox(loadFailure, true), V.Button("重新读取", "cycle", Reload).Space(0, 16).Align(HorizontalAlignment.Left));
                V.Put(view, error);
                return;
            }
            switch (page)
            {
                case 0: Dashboard(); break;
                case 1: Library(); break;
                case 2: Journal(); break;
                default: Preferences(); break;
            }
            lastRevision = feed.Revision;
            lastLogRevision = feed.LogRevision;
        }

        private void Go(int target)
        {
            if (target == page) return;
            DiscardIfNeeded(delegate { page = target; RenderPage(); });
        }

        private void DiscardIfNeeded(Action next)
        {
            if (!dirty) { next(); return; }
            Confirm("放弃未保存的修改？", "设置还没有写入配置文件。你可以返回保存，或放弃这次改动。", "放弃修改",
                delegate { dirty = false; next(); }, true);
        }

        private Grid Header(string title, FrameworkElement buttons, string detail = "")
        {
            var header = V.Grid("* a");
            var caption = V.T(title, 25, "ink", true);
            V.Put(header, detail == "" ? (FrameworkElement)caption : V.Row(caption, V.T(detail, 13, "muted").Space(14, 5)));
            if (buttons != null) V.Put(header, buttons, 1);
            header.Height = 46;
            return header.Space(0, 0, 0, 19);
        }

        private void FixMaximize()
        {
            if (canvas != null) canvas.Margin = new Thickness(WindowState == WindowState.Maximized ? SystemParameters.WindowResizeBorderThickness.Left + 3 : 0);
        }
        private void SwitchMaximize() { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }
        private void DragTop(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) { SwitchMaximize(); return; }
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                if (WindowState == WindowState.Maximized)
                {
                    var old = e.GetPosition(this);
                    double ratio = old.X / ActualWidth;
                    WindowState = WindowState.Normal;
                    var now = e.GetPosition(this);
                    Left += now.X - ratio * Width;
                    Top += now.Y - old.Y;
                }
                DragMove();
            }
        }

        private void FlipTheme()
        {
            DiscardIfNeeded(delegate
            {
                V.Theme(!V.Dark);
                BuildShell();
                if (checking) return;
                try
                {
                    Directory.CreateDirectory(Path.Combine(root, "Studio"));
                    File.WriteAllText(Path.Combine(root, "Studio", "appearance.txt"), V.Dark ? "dark" : "light");
                }
                catch (Exception) { Toast("已切换主题，无法保存本次外观偏好。", true); }
            });
        }

        private void KeyboardShortcut(object sender, KeyEventArgs e)
        {
            if (modalLayer.IsVisible)
            {
                if (e.Key == Key.Escape) { CloseModal(); e.Handled = true; }
                return;
            }
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (e.Key == Key.N && loadFailure == null)
                {
                    DiscardIfNeeded(delegate { page = 0; RenderPage(); EditRoom(null); });
                    e.Handled = true;
                }
                if (e.Key == Key.F && searchInput != null) { searchInput.Focus(); searchInput.SelectAll(); e.Handled = true; }
                if (e.Key == Key.S && saveSettings != null) { saveSettings(); e.Handled = true; }
            }
            else if (e.Key == Key.F5) { Reload(); e.Handled = true; }
        }

        internal void Report(Exception exception)
        {
            string message = exception.GetBaseException().Message;
            if (String.IsNullOrWhiteSpace(message)) message = "操作未完成，请稍后再试。";
            if (toastBox == null) MessageBox.Show(message, Title);
            else Toast(message, true);
        }

        private void Toast(string message, bool warning = false)
        {
            var contents = V.Grid("a *");
            V.Put(contents, V.Icon(warning ? "info" : "ok", 17, warning ? "#FFC676" : "#80E8CE").Space(0, 0, 10));
            V.Put(contents, V.Note(message, 13, "white"), 1);
            toastBox.Background = V.B("#F2222D49");
            toastBox.Child = contents;
            toastBox.Padding = new Thickness(19, 11, 19, 11);
            V.Show(toastBox, true);
            toastTimer.Stop();
            toastTimer.Start();
        }
    }
}
