using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;

[assembly: AssemblyTitle("轻录直播助手")]
[assembly: AssemblyProduct("轻录 · 直播录制助手")]
[assembly: AssemblyDescription("DouyinLiveRecorder 桌面控制台")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace QingLu
{
    internal static class Program
    {
        public static Application ApplicationFor(bool dark)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            using (Stream res = Assembly.GetExecutingAssembly().GetManifestResourceStream("Styles.xaml"))
                app.Resources = (ResourceDictionary)XamlReader.Load(res);
            V.Theme(dark);
            return app;
        }

        [STAThread]
        public static void Main()
        {
            string root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            bool first;
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + Units.Instance(root), out first))
            {
                if (!first) { signal.Set(); return; }
                try
                {
                    bool dark = false;
                    try { dark = File.ReadAllText(Path.Combine(root, "Studio", "appearance.txt")).Trim() == "dark"; }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    var application = ApplicationFor(dark);
                    var window = new StudioWindow(root, false);
                    var activation = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                    activation.Tick += delegate { if (signal.WaitOne(0)) window.RestoreWindow(); };
                    activation.Start();
                    application.DispatcherUnhandledException += delegate(object sender, DispatcherUnhandledExceptionEventArgs e)
                    {
                        e.Handled = true;
                        window.Report(e.Exception);
                    };
                    application.Run(window);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("轻录启动失败。\n\n" + ex.GetBaseException().Message, "轻录直播助手", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }
}
