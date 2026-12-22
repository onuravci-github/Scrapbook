using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Scrapbook.UI
{
    using DispatcherTimer = Avalonia.Threading.DispatcherTimer;
    using Dispatcher = Avalonia.Threading.Dispatcher;
    using NativeWebView = Avalonia.Controls.NativeWebView;

    /// <summary>
    /// The web page in the link preview panel: macOS' own WebKit through Avalonia's NativeWebView (package Avalonia.Controls.WebView, MIT).
    /// Links that want a new window open in the pane. Dispose() releases the web view and its processes.
    /// It is a native view: Avalonia content can't be drawn over it. On other systems it stays empty and raises Failed.
    /// </summary>
    public sealed class WebPane : Avalonia.Controls.Decorator, IDisposable
    {
        /// <summary>A page that hasn't begun to arrive after this time counts as failed (WebKit itself waits for a minute); it is still shown if it comes.</summary>
        const int Patience = 20_000;

        NativeWebView web;
        readonly DispatcherTimer poll;
        readonly Avalonia.Controls.Panel box = new();
        Avalonia.Controls.Control message;
        IntPtr view;
        string title;
        Uri wanted, shown;
        bool settled = true;   // false while the page asked for is on its way
        long since;
        int quiet, visit;

        /// <summary>The page's title has changed (UI thread).</summary>
        public event Action<string> TitleChanged;
        /// <summary>The page could not be shown (UI thread).</summary>
        public event Action Failed;

        public WebPane()
        {
            poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            Child = box;
            if (!OperatingSystem.IsMacOS()) return;
            web = new NativeWebView { Background = Avalonia.Media.Brushes.White };
            web.EnvironmentRequested += (_, e) =>
            {
                if (e is not Avalonia.Platform.AppleWKWebViewEnvironmentRequestedEventArgs a) return;
                a.NonPersistentDataStore = AppPaths.IsTest;   // otherwise WebKit's store of this app (~/Library/WebKit/Creaps.Scrapbook), not Safari's
                a.ApplicationNameForUserAgent = "Version/18.0 Safari/605.1.15";   // some sites refuse a browser without a name
            };
            web.NewWindowRequested += (_, e) => { e.Handled = true; if (IsPage(e.Request)) web?.Navigate(e.Request); };
            web.NavigationStarted += (_, e) => { if (!IsPage(e.Request)) e.Cancel = true; };   // no other apps started by a page
            web.NavigationCompleted += (_, _) => { Arrived(finished: true); Look(); };
            web.ProcessTerminated += (_, _) => Fail("the page's process ended");   // the page is blank now
            web.AdapterCreated += (_, _) => Look();   // listen before the first page can fail
            web.AdapterDestroyed += (_, _) => { if (view != IntPtr.Zero) panes.TryRemove(view, out _); Released = true; };
            poll.Tick += (_, _) => Look();
            box.Children.Add(web);
        }

        static bool IsPage(Uri u) => u?.Scheme is "https" or "http" or "about" or "data" or "blob" or "file";

        /// <summary>Tests: the native web view has been destroyed.</summary>
        internal bool Released { get; private set; }

        /// <summary>The address shown; setting it opens a page.</summary>
        public Uri Source
        {
            get => shown ?? wanted;
            set
            {
                wanted = value; shown = null; title = null;
                if (web == null) { Dispatcher.UIThread.Post(() => Failed?.Invoke()); return; }
                Expect();
                web.Navigate(value);   // before the pane is on screen: remembered and opened then
                poll.Start();
            }
        }

        public bool CanGoBack => web?.CanGoBack == true;
        public void GoBack() { if (!CanGoBack) return; Expect(); web.GoBack(); }

        /// <summary>Tests: what the web view reported since the page was asked for.</summary>
        internal string Trace { get; private set; } = "";

        void Expect() { settled = false; quiet = 0; visit++; since = Environment.TickCount64; Trace = ""; HideMessage(); }

        bool FromTheWeb => wanted?.Scheme is "http" or "https";

        /// <summary>
        /// A page has begun to arrive or is complete. Not every one is a page: for an address WebKit refuses (a blocked port) it can report
        /// an arrival too, of an empty document. Taken at its word, the pane stays blank without a message.
        /// </summary>
        void Arrived(bool finished)
        {
            if (web == null) return;
            string at = null;
            if (view != IntPtr.Zero) using (new ObjC.Pool()) { var url = ObjC.Send(view, "URL"); if (url != IntPtr.Zero) at = ObjC.Text(ObjC.Send(url, "absoluteString")); }
            Trace += (finished ? " complete" : " arrives") + (string.IsNullOrEmpty(at) ? " without address" : at.StartsWith("about:") ? " " + at : "");
            if (view != IntPtr.Zero && FromTheWeb && (string.IsNullOrEmpty(at) || at.StartsWith("about:"))) { if (!settled) Fail("refused by WebKit"); return; }
            settled = true; HideMessage();
            if (finished && FromTheWeb) _ = LookForContent(visit);
        }

        /// <summary>Nothing at all in the document (also: a server error without a text) counts as a page that could not be opened.</summary>
        async Task LookForContent(int page)
        {
            const string empty = "(()=>{const d=document.documentElement;return !d||(!document.title&&[...d.childNodes].every(n=>!n.childNodes.length&&(n.nodeName=='HEAD'||n.nodeName=='BODY')))?'empty':'page'})()";
            string found = null;
            try { found = await web.InvokeScript(empty); } catch { }   // a PDF or picture has no script: it is something to see
            if (page != visit || web == null) return;
            Trace += " " + found;
            if (found?.Contains("empty") == true) Fail("an empty page");
        }

        void Fail(string why)
        {
            if (web == null) return;
            settled = true;
            Trace += " failed: " + why;
            Store.Log("preview: the page could not be shown: " + why);   // never the address
            Failed?.Invoke();
        }

        /// <summary>Title and address can change without a page load (YouTube…): ask the web view. Also notices a page that never comes.</summary>
        void Look()
        {
            if (web == null) return;
            if (view == IntPtr.Zero) { view = (web.TryGetPlatformHandle() as Avalonia.Platform.IAppleWKWebViewPlatformHandle)?.WKWebView ?? IntPtr.Zero; if (view != IntPtr.Zero) Listen(); }
            string t = null;
            bool loading = false;
            if (view != IntPtr.Zero)
            {
                using var pool = new ObjC.Pool();
                t = ObjC.Text(ObjC.Send(view, "title"));
                loading = ObjC.SendBool(view, "isLoading");
                var url = ObjC.Send(view, "URL");
                if (url != IntPtr.Zero && Uri.TryCreate(ObjC.Text(ObjC.Send(url, "absoluteString")), UriKind.Absolute, out var u)) shown = u;
            }
            if (!string.IsNullOrEmpty(t) && t != title) { title = t; TitleChanged?.Invoke(t); }
            // nothing loading any more, or nothing has come for a long time
            if (settled || web == null) return;
            quiet = loading || view == IntPtr.Zero ? 0 : quiet + 1;
            if (quiet >= 4) Fail("it stopped loading");
            else if (Environment.TickCount64 - since > Patience) Fail("no answer");
        }

        // ---------------------------------------------------------------- failed loads
        // The package reports only pages that have arrived. WebKit tells its navigation delegate about the others, so the package's
        // delegate class gets the missing methods here.

        static readonly ConcurrentDictionary<IntPtr, WeakReference<WebPane>> panes = new();
        static IntPtr taught;

        [DllImport("/usr/lib/libobjc.A.dylib")] static extern IntPtr object_getClass(IntPtr o);
        [DllImport("/usr/lib/libobjc.A.dylib")] static extern IntPtr sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
        [DllImport("/usr/lib/libobjc.A.dylib")] static extern byte class_addMethod(IntPtr cls, IntPtr sel, IntPtr imp, [MarshalAs(UnmanagedType.LPUTF8Str)] string types);

        unsafe void Listen()
        {
            try
            {
                panes[view] = new(this);
                using var pool = new ObjC.Pool();
                var d = ObjC.Send(view, "navigationDelegate");
                if (d == IntPtr.Zero) return;
                var cls = object_getClass(d);
                if (taught != cls)
                {
                    IntPtr fail = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)&DidFail, commit = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&DidCommit;
                    class_addMethod(cls, sel_registerName("webView:didFailProvisionalNavigation:withError:"), fail, "v@:@@@");
                    class_addMethod(cls, sel_registerName("webView:didFailNavigation:withError:"), fail, "v@:@@@");
                    class_addMethod(cls, sel_registerName("webView:didCommitNavigation:"), commit, "v@:@@");
                    taught = cls;
                }
                // WebKit asks a delegate only once, when it is set, which methods it has
                ObjC.Send(view, "setNavigationDelegate:", IntPtr.Zero); ObjC.Send(view, "setNavigationDelegate:", d);
            }
            catch (Exception e) { Store.Log("preview: " + e.Message); }
        }

        static WebPane Of(IntPtr view) => panes.TryGetValue(view, out var r) && r.TryGetTarget(out var p) ? p : null;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void DidCommit(IntPtr self, IntPtr sel, IntPtr view, IntPtr navigation)
        {
            try { if (Of(view) is { } p) Dispatcher.UIThread.Post(() => p.Arrived(finished: false)); } catch { }
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void DidFail(IntPtr self, IntPtr sel, IntPtr view, IntPtr navigation, IntPtr error)
        {
            // nothing may be thrown into native code
            try
            {
                const long Cancelled = -999, Interrupted = 102;   // another page was asked for meanwhile (the second one is WebKit's own code)
                if (error != IntPtr.Zero && (ObjC.Send(error, "code") == (IntPtr)Cancelled || ObjC.Send(error, "code") == (IntPtr)Interrupted && ObjC.Text(ObjC.Send(error, "domain")) == "WebKitErrorDomain")) return;
                var why = error == IntPtr.Zero ? "unknown error" : ObjC.Text(ObjC.Send(error, "domain")) + " " + ObjC.Send(error, "code");
                if (Of(view) is { } p) Dispatcher.UIThread.Post(() => { if (!p.settled) p.Fail(why); });
            }
            catch { }
        }

        // ---------------------------------------------------------------- instead of the page

        /// <summary>Shows a text and a button in place of the page, until another one is opened or this one arrives after all.</summary>
        public void ShowMessage(string head, string text, string button, Action act)
        {
            HideMessage();
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 320, Margin = new Thickness(24) };
            TextBlock Line(string s, double size, string color, FontWeight? w = null) { var t = U.T(s, size, color, w); t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center; return t; }
            sp.Children.Add(Line(head, 17, "Ink", FontWeights.SemiBold));
            var sub = Line(text, 13, "Sub"); sub.Margin = new Thickness(0, 6, 0, 16); sp.Children.Add(sub);
            var b = U.TextBtn(button, null, act, true); b.HorizontalAlignment = HorizontalAlignment.Center; sp.Children.Add(b);
            box.Children.Add(message = sp);
            if (web != null) web.IsVisible = false;   // nothing can be drawn over a native view
        }

        void HideMessage()
        {
            if (message == null) return;
            box.Children.Remove(message); message = null;
            if (web != null) web.IsVisible = true;
        }

        /// <summary>Closes the page and releases the web view.</summary>
        public void Dispose()
        {
            poll.Stop();
            web = null; message = null;
            box.Children.Clear();   // leaving the window destroys the native view
        }
    }
}
