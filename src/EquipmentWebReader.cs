using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;

namespace MapleOverlay
{
    // Accessed on the WinForms STA. One hidden controller and one worker per open backend.
    internal sealed class EquipmentWebReader : IDisposable
    {
        private const string Origin = "https://equipment.fym.invalid";
        private static bool loaderSet;
        private CoreWebView2Controller controller;
        private bool disposed;
        private int generation;
        private int ticket;
        private DateTime retryAfter;
        private TaskCompletionSource<string> pending;
        private async Task OpenAsync(IntPtr owner,int opening)
        {
            string assets = await Task.Run(new Func<string>(EquipmentWebAssets.Prepare));
            if (disposed || opening!=generation) throw new ObjectDisposedException("EquipmentWebReader");
            if (!loaderSet) {
                string arch = Environment.Is64BitProcess ?
                    (String.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "ARM64", StringComparison.OrdinalIgnoreCase) ? "arm64" : "x64") : "x86";
                CoreWebView2Environment.SetLoaderDllFolderPath(Path.Combine(assets, arch));
                loaderSet = true;
            }
            string profile = Path.Combine(Path.GetDirectoryName(assets), "浏览器数据");
            var env = await CoreWebView2Environment.CreateAsync(null, profile, null);
            if (disposed || opening!=generation) throw new ObjectDisposedException("EquipmentWebReader");
            var created = await env.CreateCoreWebView2ControllerAsync(owner);
            if (disposed || opening!=generation) { created.Close(); throw new ObjectDisposedException("EquipmentWebReader"); }
            controller = created;
            created.IsVisible = false;
            var view = created.CoreWebView2;
            view.Settings.AreDevToolsEnabled = false;
            view.Settings.AreHostObjectsAllowed = false;
            view.Settings.AreDefaultScriptDialogsEnabled = false;
            view.SetVirtualHostNameToFolderMapping("equipment.fym.invalid", Path.Combine(assets,"web"), CoreWebView2HostResourceAccessKind.Deny);
            view.NavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs e) {
                if (e.Uri != Origin + "/equipment-ocr.html") e.Cancel = true;
            };
            var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            view.NavigationCompleted += delegate(object s, CoreWebView2NavigationCompletedEventArgs e) { ready.TrySetResult(e.IsSuccess); };
            view.WebMessageReceived += delegate(object s, CoreWebView2WebMessageReceivedEventArgs e) {
                if (e.Source != Origin + "/equipment-ocr.html" || pending == null) return;
                string json = e.WebMessageAsJson;
                if (json.Length > 1024*1024) return;
                var reply = new JavaScriptSerializer().Deserialize<Reply>(json);
                if (reply != null && reply.id == ticket) pending.TrySetResult(json);
            };
            view.Navigate(Origin + "/equipment-ocr.html");
            if (await Task.WhenAny(ready.Task, Task.Delay(5000)) != ready.Task || !await ready.Task)
                throw new IOException("装备识别页加载失败");
        }
        private sealed class Reply { public int id {get;set;} }
        internal async Task<OcrResult> ReadAsync(IntPtr owner, Bitmap image, CancellationToken token, string language = "eng")
        {
            if (disposed || DateTime.UtcNow < retryAfter) return null;
            try {
                if (controller == null) {
                    Task open=OpenAsync(owner,++generation);
                    if (await Task.WhenAny(open,Task.Delay(8000,token)) != open) {
                        ObserveAbandonedOpen(open);
                        generation++;
                        token.ThrowIfCancellationRequested();
                        throw new TimeoutException("后台浏览器启动超时");
                    }
                    await open;
                }
                token.ThrowIfCancellationRequested();
                var current = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                pending = current;
                using (var bytes = new MemoryStream()) {
                    image.Save(bytes, ImageFormat.Png);
                    controller.CoreWebView2.PostWebMessageAsJson("{\"id\":" + (++ticket) +
                        ",\"lang\":\"" + language + "\",\"image\":\"data:image/png;base64," + Convert.ToBase64String(bytes.ToArray()) + "\"}");
                }
                if (await Task.WhenAny(current.Task, Task.Delay(10000, token)) != current.Task) {
                    token.ThrowIfCancellationRequested();
                    throw new TimeoutException("装备识别超时");
                }
                token.ThrowIfCancellationRequested();
                return OcrResult.ParsePaddle(await current.Task, image.Size);
            } catch (OperationCanceledException) { Close(); throw; }
            catch (Exception ex) {
                retryAfter = DateTime.UtcNow.AddSeconds(30);
                Program.LogRuntimeEvent("equipment-web-unavailable",System.Threading.Thread.CurrentThread.GetApartmentState()+" "+ex);
                Close(); return null;
            } finally { pending = null; }
        }
        private static async void ObserveAbandonedOpen(Task task)
        {
            try { await task; } catch (Exception) { }
        }
        private void Close() { if (controller != null) { controller.Close(); controller = null; } }
        public void Dispose() { disposed = true; if (pending != null) pending.TrySetCanceled(); Close(); }
    }
}
