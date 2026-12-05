using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;

namespace MapleOverlay
{
    internal static class EquipmentWebAssets
    {
        private static readonly Assembly App = typeof(EquipmentWebAssets).Assembly;
        private static string installed;
        internal static void Register()
        {
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs args) {
                if (args.Name == null || !args.Name.StartsWith("Microsoft.Web.WebView2.Core,",StringComparison.Ordinal)) return null;
                using (Stream stream = App.GetManifestResourceStream("MapleOverlay.WebView2.dll"))
                using (MemoryStream bytes = new MemoryStream()) {
                    stream.CopyTo(bytes);
                    return Assembly.Load(bytes.ToArray());
                }
            };
        }

        internal static string Prepare()
        {
            if (installed != null) return installed;
            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "运行临时", "装备识别");
            string target = Path.Combine(root, App.ManifestModule.ModuleVersionId.ToString("N"));
            Directory.CreateDirectory(target);
            using (FileStream guard = new FileStream(Path.Combine(target, ".extract"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
            using (Stream content = App.GetManifestResourceStream("MapleOverlay.Equipment.zip"))
            using (ZipArchive zip = new ZipArchive(content)) {
                foreach (ZipArchiveEntry entry in zip.Entries)
                    using (Stream input = entry.Open())
                        Install(input, Path.Combine(target, entry.FullName));
                foreach (string name in new string[] { "equipment-ocr.html", "equipment-ocr.js" })
                    using (Stream input = App.GetManifestResourceStream("MapleOverlay." + name))
                        Install(input, Path.Combine(target, "web", name));
            }
            installed = target;
            return target;
        }
        private static void Install(Stream input, string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            using (var bytes = new MemoryStream()) {
                input.CopyTo(bytes);
                byte[] data = bytes.ToArray();
                if (File.Exists(file) && new FileInfo(file).Length == data.Length &&
                    System.Linq.Enumerable.SequenceEqual(data, File.ReadAllBytes(file))) return;
                File.WriteAllBytes(file, data);
            }
        }
    }
}
