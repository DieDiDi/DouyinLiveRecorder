using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace QingLu
{
    internal static class Glyphs
    {
        // One coordinate system keeps strokes and optical spacing consistent at fractional DPI.
        private static readonly Dictionary<string, string> Paths = new Dictionary<string, string>
        {
            {"monitor","M5 4H19Q22 4 22 7V16Q22 19 19 19H5Q2 19 2 16V7Q2 4 5 4Z M8 22H16 M6 12H8L10 8 13 15 15 11H18"},
            {"video","M5 4H19Q22 4 22 7V17Q22 20 19 20H5Q2 20 2 17V7Q2 4 5 4Z M10 9L15 12 10 15Z"},
            {"files","M3 6Q3 4 5 4H10L13 7H20Q22 7 22 9V18Q22 20 20 20H5Q3 20 3 18Z M3 10H22"},
            {"library","M8 6H19Q22 6 22 9V17Q22 20 19 20H8Q5 20 5 17V9Q5 6 8 6Z M2 15V7Q2 3 6 3H16 M12 10L16 13 12 16Z"},
            {"log","M7 2H16L20 6V20Q20 22 18 22H6Q4 22 4 20V4Q4 2 7 2Z M15 2V7H20 M8 11H16 M8 15H16 M8 7H10"},
            {"sliders","M3 6H7 M11 6H21 M3 18H13 M17 18H21 M3 12H13 M17 12H21 M7 6A2 2 0 1 1 11 6A2 2 0 1 1 7 6 M13 12A2 2 0 1 1 17 12A2 2 0 1 1 13 12 M13 18A2 2 0 1 1 17 18A2 2 0 1 1 13 18"},
            {"tune","M3 7H7 M13 7H21 M3 17H11 M17 17H21 M7 7A3 3 0 1 1 13 7A3 3 0 1 1 7 7 M11 17A3 3 0 1 1 17 17A3 3 0 1 1 11 17"},
            {"globe","M2 12A10 10 0 1 1 22 12A10 10 0 1 1 2 12 M2 12H22 M12 2C6 8 6 16 12 22C18 16 18 8 12 2Z"},
            {"bell","M4 17C4 16 6 14 6 10V9A6 6 0 0 1 18 9V10C18 14 20 16 20 17Q20 18 19 18H5Q4 18 4 17Z M10 21Q12 23 14 21 M12 2V3"},
            {"disk","M3 13L6 5Q6 4 8 4H16Q18 4 18 5L21 13 M5 12H19Q22 12 22 15V17Q22 20 19 20H5Q2 20 2 17V15Q2 12 5 12 M6 16H6.1 M10 16H10.1"},
            {"help","M2 12A10 10 0 1 1 22 12A10 10 0 1 1 2 12 M9 9C9 5.5 15 5.5 15 9C15 12 12 11.5 12 14 M12 17V17.2"},
            {"info","M2 12A10 10 0 1 1 22 12A10 10 0 1 1 2 12 M12 11V17 M12 7V7.2"},
            {"ok","M5 12L10 17 20 6"}, {"plus","M5 12H19 M12 5V19"}, {"minus","M5 12H19"},
            {"max","M5 5H19V19H5Z"}, {"restore","M5 8H16V19H5Z M8 5H19V16"},
            {"close","M6 6L18 18 M6 18L18 6"}, {"tray","M4 15V18Q4 20 6 20H18Q20 20 20 18V15 M12 3V15 M7 10L12 15 17 10"},
            {"moon","M20.5 14A9.4 9.4 0 0 1 10 3A9.2 9.2 0 1 0 20.5 14Z"},
            {"sun","M7 12A5 5 0 1 1 17 12A5 5 0 1 1 7 12 M12 2V4 M12 20V22 M2 12H4 M20 12H22 M5 5L6.5 6.5 M17.5 17.5L19 19 M5 19L6.5 17.5 M17.5 6.5L19 5"},
            {"play","M6.5 4.7Q6.5 3 8 3.8L20 11Q21.5 12 20 13L8 20.2Q6.5 21 6.5 19.3Z"},
            {"stop","M7 5H17Q19 5 19 7V17Q19 19 17 19H7Q5 19 5 17V7Q5 5 7 5Z"},
            {"batch","M7 3H15L20 8V20Q20 22 18 22H6Q4 22 4 20V5Q4 3 7 3Z M14 3V9H20 M12 12V18 M9 15L12 18 15 15"},
            {"search","M3 10.5A7.5 7.5 0 1 1 18 10.5A7.5 7.5 0 1 1 3 10.5 M16 16L21 21"},
            {"edit","M14 6L18 10 M4 20L9 19 21 7Q22 6 21 5L19 3Q18 2 17 3L5 15Z M14 20H21"},
            {"remove","M3 6H21 M9 6V3H15V6 M6 6L7 20Q7 21 9 21H15Q17 21 17 20L18 6 M10 10V17 M14 10V17"},
            {"more","M4 12H4.1 M12 12H12.1 M20 12H20.1"},
            {"copy","M10 9H18Q21 9 21 12V19Q21 22 18 22H10Q8 22 8 19V11Q8 9 10 9Z M4 16Q3 16 3 14V5Q3 3 5 3H13Q15 3 15 5"},
            {"open","M14 3H21V10 M21 3L11 13 M18 14V19Q18 21 16 21H5Q3 21 3 19V8Q3 6 5 6H10"},
            {"arrow","M9 6L15 12 9 18"}, {"down","M6 9L12 15 18 9"},
            {"cycle","M21 5V11H15 M3 19V13H9 M21 11A9 9 0 0 0 4 8 M3 13A9 9 0 0 0 20 16"},
            {"clock","M2 12A10 10 0 1 1 22 12A10 10 0 1 1 2 12 M12 6V12L16 14"},
            {"split","M4 5H9V19H4Z M15 5H20V19H15Z M12 3V6 M12 9V12 M12 15V18 M12 20V21"},
            {"pause","M8 5V19 M16 5V19"},
            {"music","M9 17V6L20 4V15 M9 17A3 3 0 1 1 3 17A3 3 0 1 1 9 17 M20 15A3 3 0 1 1 14 15A3 3 0 1 1 20 15"},
            {"lock","M6 10H18Q20 10 20 12V19Q20 21 18 21H6Q4 21 4 19V12Q4 10 6 10Z M8 10V7A4 4 0 1 1 16 7V10 M12 14V17"},
            {"link","M10 13Q7 10 11 6L13 4A5 5 0 0 1 20 11L17 14 M14 11Q17 14 13 18L11 20A5 5 0 0 1 4 13L7 10"},
            {"signal","M3 11V13 M7.5 7V17 M12 3V21 M16.5 8V16 M21 10V14"},
            {"record","M2 12A10 10 0 1 1 22 12A10 10 0 1 1 2 12 M8 12A4 4 0 1 1 16 12A4 4 0 1 1 8 12"},
            {"empty","M3 13L7 5H17L21 13V19H3Z M3 13H9L10 15H14L15 13H21"}
        };

        public static FrameworkElement Icon(string key, double size, string color)
        {
            var path = new Path { Data = Geometry.Parse(Paths[key]), Stroke = V.B(color), StrokeThickness = key == "more" ? 3.3 : key == "plus" || key == "ok" ? 2.1 : 1.75,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            if (key == "play" || key == "stop") { path.Fill = V.B(color); path.StrokeThickness = 0.6; }
            var canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(path);
            return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
        }
    }
}
