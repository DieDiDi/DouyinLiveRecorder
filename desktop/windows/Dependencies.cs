using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace QingLu
{
    internal static class Dependencies
    {
        public static string Find(string root, string name)
        {
            var paths = new List<string> {
                Path.Combine(root, name == "node" ? "node" : "ffmpeg"),
                Path.Combine(root, "tools")
            };
            paths.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'));
            if (name == "node") paths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs"));
            if (name != "node") paths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft", "WinGet", "Links"));
            foreach (string item in paths)
            {
                string folder = item.Trim().Trim('"');
                if (!Path.IsPathRooted(folder)) continue;
                string executable = Path.Combine(folder, name + ".exe");
                if (File.Exists(executable)) return executable;
            }
            return null;
        }

        public static void Prepare(string root)
        {
            var required = new[]{ "ffmpeg", "node" };
            var resolved = required.Select(name => Find(root, name)).ToArray();
            if (resolved[0] == null || resolved[1] == null)
                throw new FileNotFoundException("缺少 " + String.Join("、", required.Where((name, index) => resolved[index] == null)) +
                    "。请按压缩包内的 README.txt 安装，再重新打开轻录。");
            var folders = resolved.Select(Path.GetDirectoryName).Distinct(StringComparer.OrdinalIgnoreCase);
            Environment.SetEnvironmentVariable("PATH", String.Join(";", folders) + ";" + Environment.GetEnvironmentVariable("PATH"));
        }
    }
}
