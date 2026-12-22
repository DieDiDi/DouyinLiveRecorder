using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace QingLu
{
    internal static partial class V
    {
        public static bool Dark;
        private static readonly Dictionary<string, SolidColorBrush> Palette = new Dictionary<string, SolidColorBrush>();
        public static readonly FontFamily Font = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
        public static readonly FontFamily Latin = new FontFamily("Segoe UI, Microsoft YaHei UI");
        public static void Theme(bool dark)
        {
            Dark = dark;
            Palette.Clear();
            string[] entries = {
                "bg F6F8FC 10131D", "panel FFFFFF 1A1F2E", "field FFFFFF 151A27", "soft F7F9FD 202638",
                "line E6EAF2 2B3245", "stroke DCE2EE 363F56", "ink 18223D EDF1FE", "body 35425F CAD2EA",
                "muted 677490 A0ABC6", "faint 8995AE 8291AF", "off C8D1E1 46516C", "tint EDF0FF 2A3257",
                "blue 4759ED 9AA9FF", "button 4759ED 5769EB", "blue2 687DFF 8094FF", "overlay 103F55ED 17ABB7FF",
                "aqua 098577 50D6BC", "mint E3F8F2 153F3D", "red D94557 FF8194", "redbg FFEDEF 442632",
                "amber B16B16 E9B26A", "amberbg FFF5E4 432F20", "white FFFFFF FFFFFF", "transparent 00000000 00000000",
                "hero1 EBF0FF 202A4C", "hero2 EEF0FF 27294B", "hero3 E3E9FF 242C58", "heroline DCE3FF 333D66",
                "herotext 1D2B59 F0F3FF", "herobody 56658D BAC8EA", "shadow 0A18264A 30000000"
            };
            foreach (string entry in entries)
            {
                var parts = entry.Split(' ');
                var brush = B("#" + parts[dark ? 2 : 1]);
                Palette[parts[0]] = brush;
                Application.Current.Resources[parts[0]] = brush;
            }
        }
        public static SolidColorBrush B(string name)
        {
            SolidColorBrush value;
            if (Palette.TryGetValue(name, out value)) return value;
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(name));
            brush.Freeze();
            Palette[name] = brush;
            return brush;
        }
        public static LinearGradientBrush Fade(string a, string b, double angle = 0)
        {
            var brush = new LinearGradientBrush(B(a).Color, B(b).Color, angle);
            brush.Freeze();
            return brush;
        }
        public static T Space<T>(this T item, double l, double t = 0, double r = 0, double b = 0) where T : FrameworkElement
        { item.Margin = new Thickness(l, t, r, b); return item; }
        public static T Align<T>(this T item, HorizontalAlignment horizontal, VerticalAlignment vertical = VerticalAlignment.Center) where T : FrameworkElement
        { item.HorizontalAlignment = horizontal; item.VerticalAlignment = vertical; return item; }
        public static T Hint<T>(this T item, string text) where T : FrameworkElement
        {
            item.ToolTip = text;
            ToolTipService.SetInitialShowDelay(item, 420);
            AutomationProperties.SetName(item, text);
            return item;
        }
        public static void Show(UIElement element, bool visible)
        { element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed; }
        private static GridLength Size(string token)
        {
            if (token == "a") return GridLength.Auto;
            if (token.EndsWith("*")) return new GridLength(token.Length == 1 ? 1 : double.Parse(token.TrimEnd('*'), CultureInfo.InvariantCulture), GridUnitType.Star);
            return new GridLength(Double.Parse(token, CultureInfo.InvariantCulture));
        }
        public static Grid Grid(string columns = "*", string rows = "*")
        {
            var grid = new Grid();
            foreach (var token in columns.Split(' ')) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = Size(token) });
            foreach (var token in rows.Split(' ')) grid.RowDefinitions.Add(new RowDefinition { Height = Size(token) });
            return grid;
        }
        public static T Put<T>(Panel panel, T child, int column = 0, int row = 0, int span = 1) where T : FrameworkElement
        {
            if (column != 0) System.Windows.Controls.Grid.SetColumn(child, column);
            if (row != 0) System.Windows.Controls.Grid.SetRow(child, row);
            if (span != 1) System.Windows.Controls.Grid.SetColumnSpan(child, span);
            panel.Children.Add(child);
            return child;
        }
        public static StackPanel Stack(params UIElement[] children)
        {
            var stack = new StackPanel();
            foreach (var item in children) if (item != null) stack.Children.Add(item);
            return stack;
        }
        public static StackPanel Row(params UIElement[] children)
        {
            var row = Stack(children);
            row.Orientation = Orientation.Horizontal;
            row.VerticalAlignment = VerticalAlignment.Center;
            return row;
        }
        public static Border Box(UIElement child = null, string fill = "panel", double radius = 12, string edge = null, double padding = 0)
        {
            return new Border
            {
                Background = B(fill), CornerRadius = new CornerRadius(radius), BorderBrush = edge == null ? null : B(edge),
                BorderThickness = new Thickness(edge == null ? 0 : 1), Child = child, Padding = new Thickness(padding)
            };
        }
        public static Border Rule(bool vertical = false)
        {
            return new Border { Background = B("line"), Height = vertical ? Double.NaN : 1, Width = vertical ? 1 : Double.NaN };
        }
        public static TextBlock T(string value, double size = 14, string color = "ink", bool strong = false)
        {
            return new TextBlock {
                Text = value, FontFamily = Font, FontSize = size >= 11.5 && size < 15 ? size + .7 : size, Foreground = B(color),
                FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
        }
        public static TextBlock Note(string value, double size = 13, string color = "muted")
        {
            var t = T(value, size, color);
            t.TextTrimming = TextTrimming.None;
            t.TextWrapping = TextWrapping.Wrap;
            t.LineHeight = t.FontSize * 1.55;
            return t;
        }
        public static FrameworkElement Icon(string name, double size = 18, string color = "muted")
        { return Glyphs.Icon(name, size, color); }
        public static Ellipse Dot(string color, double size = 7)
        { return new Ellipse { Width = size, Height = size, Fill = B(color), VerticalAlignment = VerticalAlignment.Center }; }
        public static Button Plain(UIElement content, Action action, double height = 36, string fill = "transparent", string border = null)
        {
            var button = new Button { Content = content, Background = B(fill), BorderBrush = border == null ? null : B(border),
                BorderThickness = new Thickness(border == null ? 0 : 1), Padding = new Thickness(0), Height = height };
            if (action != null) button.Click += delegate { action(); };
            return button;
        }
        public static Button Button(string label, string icon, Action action, string kind = "outline", double height = 38)
        {
            bool solid = kind == "primary" || kind == "danger";
            string color = solid ? "white" : kind == "link" || kind == "tint" ? "blue" : kind == "negative" ? "red" : "body";
            string fill = kind == "outline" ? "panel" : kind == "primary" ? "button" : kind == "danger" ? "#DA4056" : kind == "tint" ? "tint" :
                kind == "negative" ? "redbg" : "transparent";
            var caption = T(label, height >= 40 ? 14 : 13, color, solid || kind == "tint");
            var content = Row(icon == null ? null : Icon(icon, height > 39 ? 18 : 16, color).Space(0, 0, 7), caption);
            var button = Plain(content, action, height, fill, kind == "outline" ? "stroke" : null);
            var pad = kind == "link" || kind == "ghost" ? 9 : height >= 40 ? 21 : 16;
            button.Padding = new Thickness(pad, 0, pad, 0);
            AutomationProperties.SetName(button, label);
            return button;
        }
        public static Button IconButton(string icon, string tip, Action action, double size = 34, string color = "muted", double glyph = 17)
        {
            var button = Plain(Icon(icon, glyph, color), action, size);
            button.Width = size;
            button.VerticalAlignment = VerticalAlignment.Center;
            return button.Hint(tip);
        }
        public static CheckBox Switch(bool value, string title)
        {
            var item = new CheckBox { IsChecked = value };
            AutomationProperties.SetName(item, title);
            return item;
        }
        public static TextBox Field(string value, string placeholder = "", double width = Double.NaN)
        {
            var item = new TextBox { Text = value, Width = width, Tag = placeholder, FontFamily = Font, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(item, placeholder);
            return item;
        }
        public static ComboBox Combo(IEnumerable<string> values, string value, double width = Double.NaN)
        {
            var combo = new ComboBox { FontFamily = Font, Width = width, VerticalAlignment = VerticalAlignment.Center };
            foreach (var v in values) combo.Items.Add(v);
            combo.SelectedItem = value;
            if (combo.SelectedIndex < 0 && combo.Items.Count > 0) combo.SelectedIndex = 0;
            return combo;
        }
        public static ScrollViewer Scroll(FrameworkElement content)
        {
            return new ScrollViewer {
                Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, CanContentScroll = false,
                Focusable = false, PanningMode = PanningMode.VerticalOnly
            };
        }
        public static Grid Search(string hint, string initial, Action<string> change, out TextBox input)
        {
            var grid = Grid();
            var field = Put(grid, Field(initial, hint));
            field.Height = 34;
            field.Padding = new Thickness(32, 0, 28, 0);
            Put(grid, Icon("search", 16, "faint").Align(HorizontalAlignment.Left).Space(10));
            var clear = Put(grid, IconButton("close", "清除搜索", delegate { field.Clear(); field.Focus(); }, 25, "faint", 14)
                .Align(HorizontalAlignment.Right).Space(0, 0, 4));
            Show(clear, initial.Length > 0);
            field.TextChanged += delegate { Show(clear, field.Text.Length > 0); change(field.Text); };
            input = field;
            return grid;
        }
        public static Border NoteBox(string message, bool warning = false)
        {
            string color = warning ? "amber" : "blue";
            var inside = Grid("a *");
            Put(inside, Icon("info", 16, color).Align(HorizontalAlignment.Left, VerticalAlignment.Top).Space(0, 3, 9));
            Put(inside, Note(message, 12.5, warning ? "amber" : "body"), 1);
            var box = Box(inside, warning ? "amberbg" : "tint", 9);
            box.Padding = new Thickness(14, 10, 14, 10);
            return box;
        }
        public static FrameworkElement Empty(string icon, string title, string note, Button action = null)
        {
            var large = Box(Icon(icon, 29, "blue"), "tint", 19);
            large.Width = large.Height = 62;
            return Stack(large, T(title, 16, "ink", true).Align(HorizontalAlignment.Center).Space(0, 16),
                T(note, 13, "muted").Align(HorizontalAlignment.Center).Space(0, 7),
                action == null ? null : action.Align(HorizontalAlignment.Center).Space(0, 20))
                .Align(HorizontalAlignment.Center).Space(10, 35, 10, 35);
        }
    }
}
