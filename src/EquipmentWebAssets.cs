using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace MapleOverlay
{
    internal static class EquipmentWebAssets
    {
        private static readonly Assembly App = typeof(EquipmentWebAssets).Assembly;
        private static string installed;
        private static readonly object Gate = new object();
        private static Task<string> loader;

        internal static Task<string> PrepareLoaderAsync()
        {
            lock (Gate)
            {
                if (loader == null || loader.IsFaulted || loader.IsCanceled)
                    loader = Task.Run(new Func<string>(PrepareLoader));
                return loader;
            }
        }

        private static string PrepareLoader()
        {
            string assets = Prepare();
            string arch = Environment.Is64BitProcess
                ? (String.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "ARM64",
                    StringComparison.OrdinalIgnoreCase) ? "arm64" : "x64")
                : "x86";
            CoreWebView2Environment.SetLoaderDllFolderPath(Path.Combine(assets, arch));
            return assets;
        }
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

        private static string Prepare()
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
