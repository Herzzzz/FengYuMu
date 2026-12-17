using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace MapleOverlay
{
    internal sealed class FashionPage : Panel
    {
        private const string Origin = "https://fashion.fym.invalid";
        private const string Source = "https://msclassicfashion.com";
        private static readonly Regex PublicPath = new Regex(
            @"\A(?:/en|/assets/(?:index|domain)-[\w-]+\.js|/maple/characters/(?:index\.json|items/\d+-[a-f0-9]+\.json|atlases/[a-f0-9]+\.png|icons/\d+\.png))\z",
            RegexOptions.CultureInvariant);
        private readonly Button retry = new BlueGlassButton();
        private readonly SemaphoreSlim downloads = new SemaphoreSlim(6);
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly string profile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "时装试衣间");
        private readonly string cache = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "运行临时", "时装贴图");
        private CoreWebView2Controller controller;
        private bool opening;

        internal FashionPage()
        {
            retry.AutoSize = true;
            retry.Text = "加载时装试衣间";
            retry.Click += async delegate { await OpenAsync(); };
            Controls.Add(retry);
        }

        protected override async void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (controller != null) SetBrowserVisibility();
            else if (Visible && IsHandleCreated) await OpenAsync();
        }

        protected override async void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Visible) await OpenAsync();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (controller != null) controller.Bounds = ClientRectangle;
            if (retry != null) retry.Location = new Point(
                Math.Max(8, (Width - retry.Width) / 2), Math.Max(8, (Height - retry.Height) / 2));
        }

        private async Task OpenAsync()
        {
            if (opening || controller != null || IsDisposed || !IsHandleCreated) return;
            opening = true;
            retry.Enabled = false;
            retry.Text = "正在打开试衣间…";
            try
            {
                await EquipmentWebAssets.PrepareLoaderAsync();
                if (IsDisposed) return;
                var env = await CoreWebView2Environment.CreateAsync(null, profile, null);
                if (IsDisposed) return;
                var created = await env.CreateCoreWebView2ControllerAsync(Handle);
                if (IsDisposed) { created.Close(); return; }
                controller = created;
                controller.DefaultBackgroundColor = Color.FromArgb(238, 245, 255);
                controller.Bounds = ClientRectangle;
                var web = controller.CoreWebView2;
                web.Settings.AreHostObjectsAllowed = false;
                web.Settings.AreDevToolsEnabled = false;
                web.Settings.AreDefaultContextMenusEnabled = false;
                web.Settings.AreDefaultScriptDialogsEnabled = false;
                web.Settings.IsStatusBarEnabled = false;
                web.Settings.IsBuiltInErrorPageEnabled = false;
                web.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs args) { args.Handled = true; };
                web.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs args)
                {
                    args.Cancel = args.Uri != Origin + "/studio.html";
                };
                web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
                web.WebResourceRequested += async delegate(object sender, CoreWebView2WebResourceRequestedEventArgs args)
                {
                    var deferral = args.GetDeferral();
                    try { await ServeAsync(env, args); }
                    catch (Exception ex)
                    {
                        if (!IsDisposed)
                        {
                            Program.LogRuntimeEvent("fashion-resource", ex.GetType().Name + ": " + ex.Message);
                            args.Response = env.CreateWebResourceResponse(Stream.Null, 502, "Source unavailable", "");
                        }
                    }
                    finally { deferral.Complete(); }
                };
                web.NavigationCompleted += delegate { SetBrowserVisibility(); };
                web.ProcessFailed += delegate(object sender, CoreWebView2ProcessFailedEventArgs args)
                {
                    if (args.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited ||
                        args.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (IsDisposed || controller != created) return;
                            CloseBrowser();
                            retry.Enabled = retry.Visible = true;
                            retry.Text = "试衣间已关闭 · 重新打开";
                        }));
                    }
                };
                retry.Visible = false;
                controller.IsVisible = Visible;
                web.Navigate(Origin + "/studio.html");
            }
            catch (Exception ex)
            {
                CloseBrowser();
                if (!IsDisposed)
                {
                    Program.LogRuntimeEvent("fashion-browser", ex.ToString());
                    retry.Text = "试衣间加载失败 · 重试";
                }
            }
            finally
            {
                opening = false;
                if (!IsDisposed) retry.Enabled = true;
            }
        }

        private void SetBrowserVisibility()
        {
            if (controller == null || IsDisposed) return;
            controller.IsVisible = Visible;
            controller.CoreWebView2.PostWebMessageAsJson(Visible ? "true" : "false");
        }

        private async Task ServeAsync(CoreWebView2Environment env, CoreWebView2WebResourceRequestedEventArgs args)
        {
            Uri uri;
            if (args.Request.Method != "GET" || !Uri.TryCreate(args.Request.Uri, UriKind.Absolute, out uri) ||
                uri.GetLeftPart(UriPartial.Authority) != Origin || uri.Query.Length != 0)
            {
                args.Response = env.CreateWebResourceResponse(Stream.Null, 403, "Forbidden", "");
                return;
            }
            string path = uri.AbsolutePath;
            if (path == "/studio.html" || path == "/studio.js")
            {
                var stream = typeof(FashionPage).Assembly.GetManifestResourceStream("MapleOverlay.fashion-" + path.Substring(1));
                string type = path.EndsWith(".js", StringComparison.Ordinal) ? "application/javascript" : "text/html";
                const string policy = "default-src 'none'; style-src 'unsafe-inline'; script-src 'self'; img-src 'self' blob: data:; connect-src 'self'; base-uri 'none'; form-action 'none'";
                args.Response = env.CreateWebResourceResponse(stream, 200, "OK",
                    "Content-Type: " + type + "; charset=utf-8\r\nContent-Security-Policy: " + policy + "\r\nX-Content-Type-Options: nosniff");
                return;
            }
            if (!path.StartsWith("/source/", StringComparison.Ordinal) || !PublicPath.IsMatch(path.Substring(7)))
            {
                args.Response = env.CreateWebResourceResponse(Stream.Null, 404, "Not found", "");
                return;
            }
            path = path.Substring(7);
            bool image = path.EndsWith(".png", StringComparison.Ordinal);
            byte[] bytes = await ReadPublicAsync(path, image, lifetime.Token);
            if (IsDisposed) return;
            args.Response = env.CreateWebResourceResponse(new MemoryStream(bytes, false), 200, "OK",
                "Content-Type: " + (image ? "image/png" : "text/plain; charset=utf-8") +
                "\r\nCache-Control: " + (image ? "max-age=300" : "no-store") + "\r\nX-Content-Type-Options: nosniff");
        }

        private async Task<byte[]> ReadPublicAsync(string path, bool image, CancellationToken cancellation)
        {
            int limit = image ? 8 * 1024 * 1024 : 4 * 1024 * 1024;
            bool immutable = path.StartsWith("/maple/characters/items/", StringComparison.Ordinal) ||
                path.StartsWith("/maple/characters/atlases/", StringComparison.Ordinal);
            string file = immutable ? Path.Combine(cache, Path.GetFileName(path)) : null;
            await downloads.WaitAsync(cancellation).ConfigureAwait(false);
            try
            {
                return await Task.Run(async delegate
                {
                    if (file != null && File.Exists(file) && new FileInfo(file).Length <= limit)
                    {
                        var saved = File.ReadAllBytes(file);
                        if (saved.Length != 0) return saved;
                    }
                    var request = (HttpWebRequest)WebRequest.Create(Source + path);
                    request.AllowAutoRedirect = false;
                    request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                    request.UserAgent = "FengYuMu-Fashion/5.2 (+https://github.com/Herzzzz/FengYuMu)";
                    using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
                    {
                        timeout.CancelAfter(TimeSpan.FromSeconds(12));
                        using (timeout.Token.Register(request.Abort))
                        using (var response = (HttpWebResponse)await request.GetResponseAsync().ConfigureAwait(false))
                        using (var stream = response.GetResponseStream())
                        using (var output = new MemoryStream())
                        {
                            if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > limit)
                                throw new IOException("时装资源不可用");
                            var chunk = new byte[16384];
                            int count;
                            while ((count = await stream.ReadAsync(chunk, 0, chunk.Length, timeout.Token).ConfigureAwait(false)) > 0)
                            {
                                if (output.Length + count > limit) throw new IOException("时装资源超过大小限制");
                                output.Write(chunk, 0, count);
                            }
                            var bytes = output.ToArray();
                            if (image && (bytes.Length < 24 || bytes[0] != 137 || bytes[1] != 80 || bytes[2] != 78 || bytes[3] != 71))
                                throw new IOException("时装贴图格式无效");
                            if (immutable && bytes.Length > 0)
                            {
                                Directory.CreateDirectory(cache);
                                string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                                try
                                {
                                    File.WriteAllBytes(temporary, bytes);
                                    if (!File.Exists(file)) File.Move(temporary, file);
                                }
                                catch (IOException) { }
                                finally { if (File.Exists(temporary)) File.Delete(temporary); }
                            }
                            return bytes;
                        }
                    }
                }, cancellation).ConfigureAwait(false);
            }
            finally { downloads.Release(); }
        }

        private void CloseBrowser()
        {
            if (controller == null) return;
            controller.Close();
            controller = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed) { lifetime.Cancel(); CloseBrowser(); }
            base.Dispose(disposing);
        }
    }
}


namespace MapleOverlay
{
    internal sealed class FashionSitePage : Panel
    {
        private const string Host = "msclassicfashion.com";
        private const string ChineseHome = "https://" + Host + "/zh";
        private static readonly string[] Routes = {
            "", "/gallery", "/wardrobe", "/beauty", "/mystery", "/discoveries",
            "/guild-emblem", "/cash-shop-simulator", "/changelog"
        };
        private readonly Panel host = new Panel { Dock = DockStyle.Fill };
        private readonly ComboBox sections = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly Label status = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };
        private CoreWebView2Controller browser;
        private bool opening;
        private string requested = ChineseHome;

        internal FashionSitePage()
        {
            var toolbar = new TableLayoutPanel { Dock = DockStyle.Top, Height = 34, ColumnCount = 3, RowCount = 1 };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 66));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 66));
            sections.Items.AddRange(new object[] {
                "原站试衣间", "搭配广场", "我的衣橱", "发型与脸型", "神秘时装箱",
                "外观图鉴", "公会徽章", "商城试穿", "更新记录"
            });
            sections.SelectedIndex = 0;
            sections.SelectedIndexChanged += async delegate
            {
                requested = ChineseHome + Routes[sections.SelectedIndex];
                if (browser != null) browser.CoreWebView2.Navigate(requested);
                else await OpenAsync();
            };
            toolbar.Controls.Add(sections, 0, 0);
            var back = new BlueGlassButton { Dock = DockStyle.Fill, Text = "后退" };
            back.Click += delegate { if (browser != null && browser.CoreWebView2.CanGoBack) browser.CoreWebView2.GoBack(); };
            toolbar.Controls.Add(back, 1, 0);
            var refresh = new BlueGlassButton { Dock = DockStyle.Fill, Text = "刷新" };
            refresh.Click += async delegate
            {
                if (browser == null) await OpenAsync();
                else browser.CoreWebView2.Reload();
            };
            toolbar.Controls.Add(refresh, 2, 0);
            host.Controls.Add(status);
            host.Resize += delegate { if (browser != null) browser.Bounds = host.ClientRectangle; };
            Controls.Add(host);
            Controls.Add(toolbar);
        }

        protected override async void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (browser != null) browser.IsVisible = Visible;
            else if (Visible && IsHandleCreated) await OpenAsync();
        }

        protected override async void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Visible) await OpenAsync();
        }

        private async Task OpenAsync()
        {
            if (IsDisposed || opening || browser != null || !IsHandleCreated) return;
            opening = true;
            status.Text = "正在打开 MSClassicFashion…";
            try
            {
                await EquipmentWebAssets.PrepareLoaderAsync();
                if (IsDisposed) return;
                var folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "时装试衣间", "原站浏览器");
                var env = await CoreWebView2Environment.CreateAsync(null, folder, null);
                if (IsDisposed) return;
                var created = await env.CreateCoreWebView2ControllerAsync(host.Handle);
                if (IsDisposed) { created.Close(); return; }
                browser = created;
                browser.Bounds = host.ClientRectangle;
                browser.IsVisible = Visible;
                var web = browser.CoreWebView2;
                web.Settings.AreHostObjectsAllowed = false;
                web.Settings.IsWebMessageEnabled = false;
                web.Settings.AreDevToolsEnabled = false;
                web.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs args)
                {
                    if (IsSite(args.Uri)) return;
                    args.Cancel = true;
                    if (args.IsUserInitiated && !args.IsRedirected) OpenExternal(args.Uri);
                };
                web.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs args)
                {
                    args.Handled = true;
                    if (!args.IsUserInitiated) return;
                    if (IsSite(args.Uri)) web.Navigate(args.Uri);
                    else OpenExternal(args.Uri);
                };
                web.DownloadStarting += delegate(object sender, CoreWebView2DownloadStartingEventArgs args)
                {
                    string fileName = Path.GetFileName(args.ResultFilePath);
                    if (String.IsNullOrWhiteSpace(fileName)) return;
                    string extension = Path.GetExtension(fileName).ToLowerInvariant();
                    string location = extension == ".png" || extension == ".gif" || extension == ".webp" || extension == ".jpg"
                        ? @"D:\GPT\图片" : @"D:\GPT\文件";
                    if (Directory.Exists(location)) args.ResultFilePath = Path.Combine(location, fileName);
                };
                web.ProcessFailed += delegate(object sender, CoreWebView2ProcessFailedEventArgs args)
                {
                    if (args.ProcessFailedKind != CoreWebView2ProcessFailedKind.BrowserProcessExited &&
                        args.ProcessFailedKind != CoreWebView2ProcessFailedKind.RenderProcessExited) return;
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed || browser != created) return;
                        Close();
                        status.Text = "原站页面已关闭 · 点击刷新重开";
                    }));
                };
                web.Navigate(requested);
            }
            catch (Exception ex)
            {
                Close();
                if (!IsDisposed)
                {
                    status.Text = "原站加载失败 · 点击刷新重试";
                    Program.LogRuntimeEvent("fashion-official-site", ex.ToString());
                }
            }
            finally { opening = false; }
        }

        private static bool IsSite(string url)
        {
            Uri uri;
            return Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps &&
                uri.Host == Host && uri.IsDefaultPort && String.IsNullOrEmpty(uri.UserInfo);
        }

        private static void OpenExternal(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeMailto)) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
            catch (Exception ex) { Program.LogRuntimeEvent("fashion-external-link", ex.Message); }
        }

        private void Close()
        {
            if (browser == null) return;
            browser.Close();
            browser = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Close();
            base.Dispose(disposing);
        }
    }
}
