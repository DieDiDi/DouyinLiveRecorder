using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace QingLu
{
    // Only the engine in this folder is eligible. Its own hidden console is also
    // the boundary for Ctrl+C. Never kill unrelated ffmpeg or Python instances.
    internal sealed class Engine : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct StartInfo
        {
            public int cb;
            public string reserved, desktop, title;
            public int x, y, xSize, ySize, columns, rows, fill, flags;
            public short show, size;
            public IntPtr reservedPtr, input, output, error;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInfo { public IntPtr handle, thread; public int pid, tid; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Point { public short X, Y; public Point(int x, int y) { X = (short)x; Y = (short)y; } }
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public short Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct ConsoleInfo { public Point Size, Cursor; public short Attributes; public Rect Window; public Point Maximum; }
        [StructLayout(LayoutKind.Explicit, CharSet = CharSet.Unicode)]
        private struct Cell { [FieldOffset(0)] public char Value; [FieldOffset(2)] public ushort Attributes; }

        private delegate bool ControlHandler(int signal);
        private static readonly ControlHandler ProtectUI = delegate(int code) { return code == 0 || code == 1; };
        private const string Kernel = "kernel32.dll";
        [DllImport(Kernel, CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateProcess(string app, StringBuilder line, IntPtr pa, IntPtr ta, bool inherit,
            int flags, IntPtr env, string cwd, ref StartInfo startup, out ProcessInfo process);
        [DllImport(Kernel, SetLastError = true)] private static extern bool CloseHandle(IntPtr handle);
        [DllImport(Kernel, SetLastError = true)] private static extern bool AttachConsole(int pid);
        [DllImport(Kernel, SetLastError = true)] private static extern bool FreeConsole();
        [DllImport(Kernel, SetLastError = true)] private static extern bool SetConsoleCtrlHandler(ControlHandler handler, bool add);
        [DllImport(Kernel, SetLastError = true)] private static extern bool GenerateConsoleCtrlEvent(int code, int group);
        [DllImport(Kernel, SetLastError = true)] private static extern int GetConsoleProcessList([Out] int[] list, int length);
        [DllImport(Kernel, CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFile(string path, uint access, int share, IntPtr sec, int mode, int flags, IntPtr template);
        [DllImport(Kernel, SetLastError = true)] private static extern bool GetConsoleScreenBufferInfo(SafeFileHandle h, out ConsoleInfo info);
        [DllImport(Kernel, SetLastError = true)] private static extern bool SetConsoleScreenBufferSize(SafeFileHandle h, Point size);
        [DllImport(Kernel, CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool ReadConsoleOutput(SafeFileHandle h,
            [Out] Cell[] cells, Point dimensions, Point origin, ref Rect area);

        internal const string Name = "DouyinLiveRecorder.exe";
        private Process process;
        private SafeFileHandle output;
        private bool attached, protectedUI;
        private string[] previous = new string[0];
        private Cell[] cache;
        private DateTime lastAttempt, lastSample;
        private int lastCursor = -1;
        private readonly int currentPid = Process.GetCurrentProcess().Id;
        public int Pid { get { return process == null ? 0 : process.Id; } }
        public DateTime Started { get; private set; }
        public bool Stopping { get; private set; }
        public DateTime StopRequested { get; private set; }
        public bool Connected { get { return attached && protectedUI && output != null && !output.IsInvalid && !output.IsClosed; } }
        public bool Running { get { return process != null; } }
        public static bool AlreadyRunning(string folder)
        {
            string path = Path.Combine(folder, Name);
            foreach (Process p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Name)))
            {
                using (p)
                {
                    try { if (String.Equals(path, p.MainModule.FileName, StringComparison.OrdinalIgnoreCase)) return true; }
                    catch (Win32Exception) { }
                    catch (InvalidOperationException) { }
                }
            }
            return false;
        }

        public void Start(string root)
        {
            if (Running || AlreadyRunning(root)) throw new InvalidOperationException("此目录的录制程序已在运行。请在原窗口按 Ctrl+C 停止后再启动。");
            string path = Path.Combine(root, Name);
            if (!File.Exists(path) || !Directory.Exists(Path.Combine(root, "_internal")))
                throw new FileNotFoundException("找不到完整的录制引擎。请将轻录放回 DouyinLiveRecorder.exe 所在目录。");
            Dependencies.Prepare(root);
            StartInfo si = new StartInfo();
            si.cb = Marshal.SizeOf(si);
            si.show = 0;
            si.flags = 1; // STARTF_USESHOWWINDOW
            si.title = "轻录 · 录制引擎";
            ProcessInfo child;
            if (!CreateProcess(path, new StringBuilder("\"" + path + "\""), IntPtr.Zero, IntPtr.Zero, false, 0x10,
                IntPtr.Zero, root, ref si, out child))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                process = Process.GetProcessById(child.pid);
                var keepHandle = process.Handle;
            }
            finally { CloseHandle(child.thread); CloseHandle(child.handle); }
            Started = DateTime.Now;
            Stopping = false;
            previous = new string[0];
            lastCursor = -1;
            Connect();
        }

        private void Connect()
        {
            lastAttempt = DateTime.UtcNow;
            if (process == null || process.HasExited) return;
            if (!attached) attached = AttachConsole(process.Id);
            if (!attached) return;
            if (!protectedUI) protectedUI = SetConsoleCtrlHandler(ProtectUI, true);
            if (output != null) output.Dispose();
            output = CreateFile("CONOUT$", 0xc0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            ConsoleInfo info;
            if (!output.IsInvalid && GetConsoleScreenBufferInfo(output, out info))
                SetConsoleScreenBufferSize(output, new Point(Math.Max(360, (int)info.Size.X), Math.Max(360, (int)info.Size.Y)));
        }

        private int[] Members()
        {
            if (!attached) return new int[0];
            int[] ids = new int[1024];
            int count = GetConsoleProcessList(ids, ids.Length);
            if (count > ids.Length)
            {
                ids = new int[count];
                count = GetConsoleProcessList(ids, ids.Length);
            }
            return ids.Take(count).Where(id => id != currentPid).ToArray();
        }

        public void Stop()
        {
            if (process == null || process.HasExited) return;
            if (!Connected) Connect();
            if (!attached || !protectedUI || !Members().Contains(process.Id))
                throw new InvalidOperationException("尚未连上独立录制控制台，请稍后再试。为保护文件，没有强行结束进程。");
            if (!GenerateConsoleCtrlEvent(0, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
            Stopping = true;
            StopRequested = DateTime.Now;
        }

        public bool Finished(out int code)
        {
            code = 0;
            if (process == null || !process.HasExited) return false;
            if (Members().Length > 0)
            {
                if (!Stopping) { Stopping = true; StopRequested = DateTime.Now; }
                return false;
            }
            code = process.ExitCode;
            Dispose();
            return true;
        }

        public string[] ReadNew()
        {
            if (!Connected && (DateTime.UtcNow - lastAttempt).TotalSeconds > 0.6) Connect();
            ConsoleInfo info;
            if (!Connected || !GetConsoleScreenBufferInfo(output, out info)) return new string[0];
            int width = Math.Min(640, (int)info.Size.X);
            int end = info.Cursor.Y;
            int cur = end * 100000 + info.Cursor.X;
            if (lastCursor == cur && end < info.Size.Y - 1 && (DateTime.UtcNow - lastSample).TotalSeconds < 1.5) return new string[0];
            lastSample = DateTime.UtcNow;
            int rows = Math.Min(end + 1, 160);
            if (width < 1 || rows < 1) return new string[0];
            if (cache == null || cache.Length < rows * width) cache = new Cell[width * rows];
            var list = new List<string>();
            // Small chunks keep ReadConsoleOutput reliable across Windows console hosts.
            int perChunk = Math.Max(1, 7600 / width);
            for (int top = 0; top < rows; top += perChunk)
            {
                int height = Math.Min(perChunk, rows - top);
                int first = end - rows + 1 + top;
                var rect = new Rect { Top = (short)first, Bottom = (short)(first + height - 1), Left = 0, Right = (short)(width - 1) };
                if (!ReadConsoleOutput(output, cache, new Point(width, height), new Point(0, 0), ref rect)) return new string[0];
                for (int y = 0; y < height; y++)
                {
                    var line = new StringBuilder();
                    for (int x = 0; x < width; x++)
                    {
                        var cell = cache[y * width + x];
                        if ((cell.Attributes & 0x200) == 0 && cell.Value != 0) line.Append(cell.Value);
                    }
                    string value = line.ToString().Trim();
                    if (value.Length > 0) list.Add(value);
                }
            }
            lastCursor = cur;
            int overlap = Math.Min(previous.Length, list.Count);
            for (; overlap > 0; overlap--)
            {
                bool match = true;
                for (int i = 0; i < overlap; i++)
                    if (!String.Equals(previous[previous.Length - overlap + i], list[i], StringComparison.Ordinal)) { match = false; break; }
                if (match) break;
            }
            previous = list.ToArray();
            return previous.Skip(overlap).ToArray();
        }

        public void Dispose()
        {
            if (output != null) output.Dispose();
            output = null;
            if (attached) FreeConsole();
            attached = protectedUI = false;
            if (process != null) process.Dispose();
            process = null;
            previous = new string[0];
            cache = null;
        }
    }
}
