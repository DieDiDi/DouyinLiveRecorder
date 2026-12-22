using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace QingLu
{
    internal static class Shortcut
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class LinkObject { }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLink
        {
            void GetPath(IntPtr path, int length, IntPtr data, int flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription(IntPtr name, int length);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory(IntPtr path, int length);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string path);
            void GetArguments(IntPtr args, int length);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int command);
            void SetShowCmd(int command);
            void GetIconLocation(IntPtr path, int length, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, int reserved);
            void Resolve(IntPtr hwnd, int flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }
        public static bool Create(string folder, string target)
        {
            if (!Directory.Exists(folder) || !File.Exists(target)) throw new IOException("无法找到应用或桌面文件夹。");
            string destination = Path.Combine(folder, "轻录直播助手.lnk");
            if (File.Exists(destination)) return false;
            string tmp = Path.Combine(folder, ".ql-" + Guid.NewGuid().ToString("N") + ".lnk");
            var link = (IShellLink)new LinkObject();
            try
            {
                link.SetPath(target);
                link.SetWorkingDirectory(Path.GetDirectoryName(target));
                link.SetIconLocation(target, 0);
                link.SetDescription("轻录直播助手");
                ((IPersistFile)link).Save(tmp, true);
                File.Move(tmp, destination);
                return true;
            }
            finally
            {
                Marshal.FinalReleaseComObject(link);
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }
    }
}
