using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Linq;

namespace QingLu
{
    // Vector artwork remains sharp without any network requests, including at 150/200% DPI.
    internal sealed class WaveSurface : FrameworkElement
    {
        public WaveSurface() { IsHitTestVisible = false; SnapsToDevicePixels = false; }
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 1 || h < 1) return;
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 14, 14));
            var bg = V.Fade("hero1", "hero3", 12);
            dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));
            double offset = Math.Min(w * .46, Math.Max(215, w * .32));
            double width = w - offset;
            for (int y = 0; y < 13; ++y)
                for (int x = 0; x < 45; ++x)
                {
                    double p = 1 - x * 15.0 / width;
                    if (p < .13) break;
                    dc.DrawEllipse(V.B(V.Dark ? "#257389F9" : "#325975C8"), null, new Point(w - x * 15 - 7, y * 15 + 6), .74, .74);
                }
            dc.PushTransform(new TranslateTransform(offset, 0));
            Ribbon(dc, width, h, 0, 34, "#1B92F9", "#20CAEA");
            Ribbon(dc, width, h, 1, 52, "#7387FF", "#6540FE");
            Ribbon(dc, width, h, 2, 41, "#7CA4FF", "#3655EA");
            Ribbon(dc, width, h, 3, 14, "#8F6FFF", "#9A65FF");
            dc.Pop();
            dc.Pop();
        }

        private static void Ribbon(DrawingContext dc, double w, double h, int band, int count, string c1, string c2)
        {
            Color color1 = V.B(c1).Color, color2 = V.B(c2).Color;
            var brush = new LinearGradientBrush();
            brush.StartPoint = new Point(0, 0);
            brush.EndPoint = new Point(1, 0);
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color1.R, color1.G, color1.B), .01));
            brush.GradientStops.Add(new GradientStop(color1, .38));
            brush.GradientStops.Add(new GradientStop(color2, .78));
            brush.GradientStops.Add(new GradientStop(color1, 1));
            brush.Freeze();
            var pen = new Pen(brush, band == 3 ? 1.1 : .94);
            pen.Freeze();
            for (int i = 0; i < count; i++)
            {
                double a = i / (count - 1.0), k = a - .5;
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    Func<double, double, Point> p = (x, y) => new Point(w * x, h * y);
                    if (band == 0)
                    {
                        ctx.BeginFigure(p(0, .62 + k * .10), false, false);
                        ctx.BezierTo(p(.21, .73 - k * .28), p(.33, .05 + k * .52), p(.55, .56 + k * .24), true, true);
                        ctx.BezierTo(p(.73, .96 - k * .23), p(.8, .11 + k * .37), p(1.04, .18 - k * .19), true, true);
                    }
                    if (band == 1)
                    {
                        ctx.BeginFigure(p(0, .52 + k * .3), false, false);
                        ctx.BezierTo(p(.24, .24 - k * .04), p(.28, 1.25 - k * .21), p(.54 + k * .07, .46 + k * .31), true, true);
                        ctx.BezierTo(p(.73 + k * .02, -.18 + k * .40), p(.75 + k * .04, 1.02 - k * .66), p(1.05, .45 + k * .31), true, true);
                    }
                    if (band == 2)
                    {
                        ctx.BeginFigure(p(0, .73 + k * .14), false, false);
                        ctx.BezierTo(p(.31, .89 - k * .49), p(.35 + k * .06, .11 + k * .06), p(.54, .48 - k * .11), true, true);
                        ctx.BezierTo(p(.75, .92 - k * .29), p(.77, .05 - k * .22), p(1.07, .85 + k * .38), true, true);
                    }
                    if (band == 3)
                    {
                        ctx.BeginFigure(p(.11, .52 + k * .12), false, false);
                        ctx.BezierTo(p(.46, .68 - k * .11), p(.5, -.09 + k * .27), p(.69, .47 + k * .14), true, true);
                        ctx.BezierTo(p(.82, .87 + k * .18), p(.86, .92 - k * .28), p(1.03, .58 - k * .06), true, true);
                    }
                }
                geo.Freeze();
                dc.PushOpacity((V.Dark ? .68 : 1) * ((band == 0 ? .18 : band == 3 ? .19 : .25) + .33 * a * a));
                dc.DrawGeometry(null, pen, geo);
                dc.Pop();
            }
        }
    }

    internal static partial class V
    {
        public static FrameworkElement Brand(double size)
        {
            var panel = new Canvas { Width = 40, Height = 40 };
            var heights = new[] { 9, 18, 26, 15, 8 };
            for (int i = 0; i < heights.Length; i++)
            {
                var bar = Box(null, "white", 2);
                bar.Width = 3.3;
                bar.Height = heights[i];
                Canvas.SetLeft(bar, 7.3 + 5.5 * i);
                Canvas.SetTop(bar, (40 - heights[i]) / 2.0);
                panel.Children.Add(bar);
            }
            var icon = Box(panel, "button", 12);
            icon.Width = icon.Height = 40;
            icon.Background = Fade("#728BFF", "#3948EA", 57);
            return new Viewbox { Child = icon, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        }

        public static FrameworkElement PlatformMark(string name)
        {
            var tile = Box(null, "#151723", 11);
            tile.Width = tile.Height = 40;
            tile.VerticalAlignment = VerticalAlignment.Center;
            if (name == "抖音" || name == "TikTok")
            {
                var note = new Canvas { Width = 26, Height = 26 };
                string shape = "M13 2H17C17.3 5.2 19.7 7.6 23 7.8V12A10 10 0 0 1 17 9.8V17A7 7 0 1 1 10 10V14A3 3 0 1 0 13 17Z";
                foreach (var color in new[] { "#00EEE5", "#FF2B55", "white" })
                {
                    var path = new Path { Data = Geometry.Parse(shape), Fill = B(color) };
                    double d = color == "white" ? 0 : color == "#FF2B55" ? 1.15 : -1.15;
                    Canvas.SetLeft(path, d);
                    Canvas.SetTop(path, d);
                    note.Children.Add(path);
                }
                tile.Child = note;
            }
            else if (name == "哔哩哔哩" || name == "YouTube")
            {
                tile.Background = B(name == "YouTube" ? "#F0324A" : "#F56A9B");
                tile.Child = Icon(name == "YouTube" ? "play" : "video", 23, "white");
            }
            else
            {
                string[] colors = { "#5473EF", "#E07E32", "#9D56DD", "#1AAB9B", "#CA517B", "#5461C4" };
                int index = String.IsNullOrEmpty(name) ? 0 : name[0] % colors.Length;
                tile.Background = B(colors[index]);
                if (name == "自定义流" || name == "其他平台") tile.Child = Icon("signal", 24, "white");
                else tile.Child = T(name.Substring(0, Math.Min(Char.IsLetter(name[0]) && name[0] < 128 ? 2 : 1, name.Length)), 16, "white", true).Align(HorizontalAlignment.Center);
            }
            return tile;
        }
    }
}
