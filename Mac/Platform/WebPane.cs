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
        NativeWebView web;
        readonly DispatcherTimer poll;
        string title;
        Uri wanted, shown;
        bool settled = true;   // false while the page asked for with Source is on its way
        int quiet;

        /// <summary>The page's title has changed (UI thread).</summary>
        public event Action<string> TitleChanged;
        /// <summary>The page could not be shown (UI thread).</summary>
        public event Action Failed;

        public WebPane()
        {
            poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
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
            web.NavigationCompleted += (_, _) => { settled = true; Look(); };
            web.AdapterDestroyed += (_, _) => Released = true;
            poll.Tick += (_, _) => Look();
            Child = web;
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
                settled = false; quiet = 0;
                web.Navigate(value);   // before the pane is on screen: remembered and opened then
                poll.Start();
            }
        }

        public bool CanGoBack => web?.CanGoBack == true;
        public void GoBack() => web?.GoBack();

        /// <summary>Title and address can change without a page load (YouTube…), and a failed load is not reported: ask the web view.</summary>
        void Look()
        {
            if (web == null) return;
            var view = (web.TryGetPlatformHandle() as Avalonia.Platform.IAppleWKWebViewPlatformHandle)?.WKWebView ?? IntPtr.Zero;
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
            // nothing loading any more (or no web view at all after 10 s), and the page never arrived
            if (settled || web == null) return;
            quiet = loading ? 0 : quiet + 1;
            if (quiet >= (view == IntPtr.Zero ? 25 : 4)) { settled = true; Store.Log("preview: the page did not load"); Failed?.Invoke(); }
        }

        /// <summary>Closes the page and releases the web view.</summary>
        public void Dispose()
        {
            poll.Stop();
            web = null;
            Child = null;   // leaving the window destroys the native view
        }
    }
}
