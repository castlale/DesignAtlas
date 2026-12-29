using System.IO;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace DesignAtlas;

// Single-use WebView. Only reviewed study documents in the assembly may run JavaScript.
// An Eagle document is always treated as inert HTML inside an isolated frame.
internal sealed class StudyPreview : IDisposable
{
    private readonly Grid host;
    private readonly WebView2 view;
    private readonly Action<string, bool> status;
    private readonly CancellationTokenSource lifetime = new();
    private bool disposed;

    internal StudyPreview(Grid parent, Action<string, bool> showStatus)
    {
        host = parent;
        status = showStatus;
        view = new WebView2
        {
            DefaultBackgroundColor = System.Drawing.Color.FromArgb(252, 251, 247),
            Visibility = Visibility.Hidden
        };
        host.Children.Add(view);
    }

    private static string Wrap(string source)
    {
        // Chromium inherits the embedding policy for srcdoc. The empty sandbox also
        // prevents forms, downloads, new windows, access to the parent and scripts.
        return "<!doctype html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\">" +
            "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; " +
            "script-src 'none'; base-uri 'none'; form-action 'none'; object-src 'none'; " +
            "style-src 'unsafe-inline'; img-src data:; frame-src 'self'; connect-src 'none'\">" +
            "<style>html,body,iframe{width:100%;height:100%;border:0;margin:0;display:block}" +
            "body{overflow:hidden;background:#fff}</style></head>" +
            "<body><iframe title=\"HTML 与 CSS 画面\" tabindex=\"-1\" sandbox=\"\" " +
            "referrerpolicy=\"no-referrer\" srcdoc=\"" +
            WebUtility.HtmlEncode("<!doctype html><html inert>" + source) + "\"></iframe></body></html>";
    }

    internal async Task StartAsync(string folder, StudyExample? packaged, string? external,
        ComponentSheet? sheet = null, MaterialSheet? material = null)
    {
        if (disposed) return;
        try
        {
            bool local = packaged != null && ReaderIndex.Examples.Any(x => ReferenceEquals(x, packaged));
            bool gallery = ReferenceEquals(packaged, ReaderIndex.Bootstrap);
            bool collection = ReferenceEquals(packaged, ReaderIndex.Materials);
            if (local == (external != null) || (packaged != null && !local) ||
                (sheet != null && (!gallery || !ComponentSheet.All.Contains(sheet))) ||
                collection != (material != null) || material != null && !MaterialSheet.All.Contains(material))
                throw new InvalidDataException("预览来源不明确");
            string html = local ? material?.Document ?? sheet?.Document ?? packaged!.Document : Wrap(external!);
            bool exhibition = ReferenceEquals(packaged, ReaderIndex.Exhibition);
            if (gallery || exhibition || collection)
                html = html.Replace("data-host=\"web\"", "data-host=\"reader\"");
            if (Encoding.UTF8.GetByteCount(html) >= 2 * 1024 * 1024)
            {
                Fail("文档过大，无法生成预览。");
                return;
            }
            AutomationProperties.SetName(view, local ? material?.Name ?? sheet?.Name ?? packaged!.Name : "Eagle 只读画面，脚本已禁用");
            view.Focusable = local;
            status("正在打开预览…", false);
            var token = lifetime.Token;
            var limit = TimeSpan.FromSeconds(16);
            var env = await CoreWebView2Environment.CreateAsync(null, folder).WaitAsync(limit, token);
            if (disposed) return;
            await view.EnsureCoreWebView2Async(env).WaitAsync(limit, token);
            if (disposed) return;
            view.AllowExternalDrop = false;
            var core = view.CoreWebView2;
            var settings = core.Settings;
            settings.IsScriptEnabled = local && (ReferenceEquals(packaged, ReaderIndex.Crossing) ||
                ReferenceEquals(packaged, ReaderIndex.Fare) || gallery || exhibition || collection);
            settings.AreHostObjectsAllowed = false;
            settings.IsWebMessageEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDefaultScriptDialogsEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsBuiltInErrorPageEnabled = false;
            var navigation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            string? expected = "data:text/html;charset=utf-8;base64," +
                Convert.ToBase64String(Encoding.UTF8.GetBytes(html));
            ulong? active = null;
            core.NavigationStarting += (_, e) =>
            {
                if (disposed || expected == null || e.Uri != expected || e.IsUserInitiated || e.IsRedirected)
                { e.Cancel = true; return; }
                active = e.NavigationId;
                expected = null;
            };
            core.NavigationCompleted += (_, e) =>
            {
                if (active == e.NavigationId) navigation.TrySetResult(e.IsSuccess);
            };
            bool frameExpected = !local;
            core.FrameNavigationStarting += (_, e) =>
            {
                if (!frameExpected || e.Uri != "about:srcdoc" || e.IsRedirected || e.IsUserInitiated)
                { e.Cancel = true; return; }
                frameExpected = false;
            };
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, e) =>
            {
                if (!e.Request.Uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                    e.Response = env.CreateWebResourceResponse(Stream.Null, 403, "Local preview only", "");
            };
            core.ProcessFailed += (_, e) =>
            {
                if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited
                    or CoreWebView2ProcessFailedKind.RenderProcessExited)
                    host.Dispatcher.InvokeAsync(() => Fail("预览进程已退出。"));
            };
            core.NavigateToString(html);
            if (!await navigation.Task.WaitAsync(TimeSpan.FromSeconds(9), token))
                throw new InvalidDataException("无法加载预览");
            if (disposed) return;
            status("", false);
            view.Visibility = Visibility.Visible;
        }
        catch (OperationCanceledException) when (disposed) { }
        catch (WebView2RuntimeNotFoundException) { Fail("未找到 Microsoft Edge WebView2 运行时。"); }
        catch (TimeoutException) { Fail("打开预览超时。"); }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine(e.GetType().Name);
            Fail("暂时无法显示效果。");
        }
    }

    private void Fail(string message)
    {
        if (disposed) return;
        Dispose();
        status(message, true);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        lifetime.Cancel();
        lifetime.Dispose();
        host.Children.Remove(view);
        view.Dispose();
    }

#if DEBUG
    internal CoreWebView2? Browser => disposed ? null : view.CoreWebView2;
    internal bool Settled => disposed || view.Visibility == Visibility.Visible;
#endif
}
