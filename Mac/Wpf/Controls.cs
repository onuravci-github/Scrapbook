using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using A = Avalonia.Controls;

namespace System.Windows
{
    public enum Visibility { Visible, Hidden, Collapsed }
    public enum WindowStyle { None, SingleBorderWindow }
    public enum ResizeMode { NoResize, CanResize }

    public static class FontWeights
    {
        public static FontWeight Normal => FontWeight.Normal;
        public static FontWeight SemiBold => FontWeight.SemiBold;
        public static FontWeight Bold => FontWeight.Bold;
        public static FontWeight Black => FontWeight.Black;
    }

    public static class SystemParameters
    {
        /// <summary>The usable part of the main screen (without menu bar and Dock), in window units.</summary>
        public static Rect WorkArea
        {
            get
            {
                var s = Window.Any?.Screens.Primary ?? Window.Any?.Screens.All.FirstOrDefault();
                if (s == null) return new Rect(0, 0, 1440, 900);
                var r = s.WorkingArea; double k = Window.Any.DesktopScaling;
                return new Rect(r.X / k, r.Y / k, r.Width / k, r.Height / k);
            }
        }
        /// <summary>False when "Reduce motion" is on.</summary>
        public static bool ClientAreaAnimation => !Native.ReduceMotion;
    }

    /// <summary>WPF members of elements that Avalonia names differently.</summary>
    public static class ElementExtensions
    {
        extension(Control c)
        {
            public Visibility Visibility { get => c.IsVisible ? Visibility.Visible : Visibility.Collapsed; set => c.IsVisible = value == Visibility.Visible; }
            public double ActualWidth => c.Bounds.Width;
            public double ActualHeight => c.Bounds.Height;
            public Style Style { set => c.Theme = value; }
            public object ToolTip { get => A.ToolTip.GetTip(c); set => A.ToolTip.SetTip(c, value); }
            public bool AllowDrop { get => DragDrop.Allowed(c); set => DragDrop.Allow(c, value); }
            public bool SnapsToDevicePixels { set { } }
            public Style FocusVisualStyle { set => c.FocusAdorner = null; }
            public static AvaloniaProperty BackgroundProperty => A.Primitives.TemplatedControl.BackgroundProperty;
            public static AvaloniaProperty ForegroundProperty => A.Primitives.TemplatedControl.ForegroundProperty;

            /// <summary>Follows a theme color while the element is shown.</summary>
            public void SetResourceReference(AvaloniaProperty p, string key) => c.Bind(p, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension(key));
            public bool IsAncestorOf(Visual v) => v != c && c.IsVisualAncestorOf(v);
        }

        extension(A.Panel)
        {
            public static void SetZIndex(Visual v, int z) => v.ZIndex = z;
        }

        extension(PlacementMode)
        {
            public static PlacementMode MousePoint => PlacementMode.Pointer;
            /// <summary>Offsets count from the top left corner of the target.</summary>
            public static PlacementMode Relative => PlacementMode.AnchorAndGravity;
        }

        extension(Application a)
        {
            public IReadOnlyList<A.Window> Windows => (a.ApplicationLifetime as A.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.Windows ?? Window.Shown;
            public void Shutdown()
            {
                if (Scrapbook.MacApp.Ending) return;
                Scrapbook.MacApp.Ending = true;
                Scrapbook.Core.Native.EndWithin(15_000);   // everything is saved by now
                // after the window that is just closing has closed
                Avalonia.Threading.Dispatcher.UIThread.Post(() => (a.ApplicationLifetime as A.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.Shutdown());
            }
        }
    }

    /// <summary>Waits for a dialog or a system answer without freezing the window (a nested message loop, like WPF's ShowDialog).</summary>
    public static class Modal
    {
        public static T Wait<T>(Task<T> t) { Wait((Task)t); return t.GetAwaiter().GetResult(); }
        public static void Wait(Task t)
        {
            if (!t.IsCompleted)
            {
                var frame = new Avalonia.Threading.DispatcherFrame();
                t.ContinueWith(_ => Avalonia.Threading.Dispatcher.UIThread.Post(() => frame.Continue = false));
                Avalonia.Threading.Dispatcher.UIThread.PushFrame(frame);
            }
            t.GetAwaiter().GetResult();
        }
    }

    public class Window : A.Window
    {
        protected override Type StyleKeyOverride => typeof(A.Window);
        internal static readonly List<A.Window> Shown = new();
        internal static A.Window Any => Shown.OfType<Scrapbook.MainWindow>().FirstOrDefault() ?? Shown.FirstOrDefault();
        bool fit, fitWidth;

        public Window()
        {
            Shown.Add(this);
            Closed += (_, _) => Shown.Remove(this);
            Opened += (_, _) => { SourceInitialized?.Invoke(this, EventArgs.Empty); Avalonia.Threading.Dispatcher.UIThread.Post(() => ContentRendered?.Invoke(this, EventArgs.Empty), Avalonia.Threading.DispatcherPriority.Background); };
            Deactivated += (_, _) => Keyboard.Reset();
        }

        /// <summary>Inside a window "Theme" means the notebook theme, not Avalonia's control theme.</summary>
        protected new Scrapbook.UI.Theme Theme => Scrapbook.UI.Theme.Current;

        public event EventHandler SourceInitialized, ContentRendered, StateChanged;
        public WindowStyle WindowStyle { set => WindowDecorations = value == WindowStyle.None ? A.WindowDecorations.None : A.WindowDecorations.Full; }
        public ResizeMode ResizeMode { set => CanResize = value == ResizeMode.CanResize; }
        public bool AllowsTransparency { set => TransparencyLevelHint = value ? new[] { A.WindowTransparencyLevel.Transparent } : Array.Empty<A.WindowTransparencyLevel>(); }
        public double ActualWidth => Bounds.Width;
        public double ActualHeight => Bounds.Height;
        public double Left { get => Position.X / DesktopScaling; set => Position = new PixelPoint((int)Math.Round(value * DesktopScaling), Position.Y); }
        public double Top { get => Position.Y / DesktopScaling; set => Position = new PixelPoint(Position.X, (int)Math.Round(value * DesktopScaling)); }
        public new A.Window Owner { get; set; }

        /// <summary>The size follows the content. Measured here: Avalonia's own SizeToContent is unreliable for borderless windows.</summary>
        public new SizeToContent SizeToContent { set { fit = value != SizeToContent.Manual; fitWidth = value == SizeToContent.WidthAndHeight; } }

        void Fit()
        {
            if (Content is not Control c) return;
            c.Measure(new Avalonia.Size(fitWidth ? double.PositiveInfinity : Width, double.PositiveInfinity));
            if (fitWidth) Width = Math.Ceiling(c.DesiredSize.Width);
            Height = Math.Ceiling(c.DesiredSize.Height);
        }

        void Prepare()
        {
            if (!fit) return;
            Fit();
            Opened += (_, _) => { UpdateLayout(); Refit(); };   // some parts only know their size once they are in a window
            LayoutUpdated += (_, _) =>
            {
                if (Content is not Control c) return;
                double h = Math.Ceiling(c.DesiredSize.Height);
                if (h > 0 && Math.Abs(h - Height) >= 1) Avalonia.Threading.Dispatcher.UIThread.Post(Refit);
            };
        }

        /// <summary>The content changed its height (an error line appeared, a longer page was shown).</summary>
        void Refit()
        {
            if (Content is not Control c || !IsVisible) return;
            double w = Width, h = Height; Fit();
            if (Math.Abs(w - Width) < 1 && Math.Abs(h - Height) < 1) return;
            if (WindowStartupLocation != WindowStartupLocation.Manual) { Left += (w - Width) / 2; Top += (h - Height) / 2; }
            c.InvalidateMeasure();
        }

        public override void Show() { Prepare(); base.Show(); }

        /// <summary>A full-screen window has a Space of its own, which would stay behind black and empty: leave it first.</summary>
        public override void Hide()
        {
            if (WindowState != WindowState.FullScreen) { base.Hide(); return; }
            WindowState = WindowState.Normal;
            leaving = true;
            Avalonia.Threading.DispatcherTimer.RunOnce(() => { if (leaving) base.Hide(); leaving = false; }, TimeSpan.FromSeconds(1.2));   // macOS animates the way back
        }
        bool leaving;
        /// <summary>Wanted in front again before it was hidden.</summary>
        public void KeepShown() => leaving = false;

        /// <summary>Shows the window and returns when it is closed.</summary>
        public void ShowDialog()
        {
            Prepare();
            var closed = new TaskCompletionSource();
            Closed += (_, _) => closed.TrySetResult();
            if (Owner is { IsVisible: true }) _ = base.ShowDialog(Owner); else base.Show();
            Activate();
            Modal.Wait(closed.Task);
        }

        public void DragMove() { if (Mouse.LastPress != null) BeginMoveDrag(Mouse.LastPress); }
        public static Window GetWindow(Visual v) => A.TopLevel.GetTopLevel(v) as Window;

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == WindowStateProperty) StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}

namespace System.Windows.Controls
{
    /// <summary>Base of elements that draw themselves (WPF: FrameworkElement with OnRender).</summary>
    public abstract class Drawn : Control
    {
        protected Drawn()
        {
            this.MouseLeftButtonDown += (_, e) => OnMouseLeftButtonDown(e);
            this.MouseMove += (_, e) => OnMouseMove(e);
            this.MouseLeftButtonUp += (_, e) => OnMouseLeftButtonUp(e);
            this.MouseWheel += (_, e) => OnMouseWheel(e);
        }

        public double ActualWidth => Bounds.Width;
        public double ActualHeight => Bounds.Height;
        protected bool IsMouseCaptured => InputExtensions.get_IsMouseCaptured(this);
        protected void CaptureMouse() => InputExtensions.CaptureMouse(this);
        protected void ReleaseMouseCapture() => InputExtensions.ReleaseMouseCapture(this);
        public object ToolTip { get => A.ToolTip.GetTip(this); set => A.ToolTip.SetTip(this, value); }

        public sealed override void Render(DrawingContext dc) => OnRender(dc);
        protected abstract void OnRender(DrawingContext dc);
        protected virtual void OnMouseLeftButtonDown(MouseButtonEventArgs e) { }
        protected virtual void OnMouseMove(MouseEventArgs e) { }
        protected virtual void OnMouseLeftButtonUp(MouseButtonEventArgs e) { }
        protected virtual void OnMouseWheel(MouseWheelEventArgs e) { }

        protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); InvalidateVisual(); }
    }

    public class Grid : A.Grid
    {
        /// <summary>Inside a card or the board "Theme" means the notebook theme, not Avalonia's control theme.</summary>
        protected new Scrapbook.UI.Theme Theme => Scrapbook.UI.Theme.Current;
        public double ActualWidth => Bounds.Width;
        public double ActualHeight => Bounds.Height;
        public bool AllowDrop { set => DragDrop.Allow(this, value); }
        protected bool IsMouseOver => IsPointerOver;
        public void CaptureMouse() => InputExtensions.CaptureMouse(this);
        public void ReleaseMouseCapture() => InputExtensions.ReleaseMouseCapture(this);
        protected virtual void OnMouseEnter(MouseEventArgs e) { }
        protected virtual void OnMouseLeave(MouseEventArgs e) { }
        protected override void OnPointerEntered(Avalonia.Input.PointerEventArgs e) { base.OnPointerEntered(e); OnMouseEnter(new MouseEventArgs(e)); }
        protected override void OnPointerExited(Avalonia.Input.PointerEventArgs e) { base.OnPointerExited(e); OnMouseLeave(new MouseEventArgs(e)); }
    }

    public enum CharacterCasing { Normal, Upper }

    public class TextBox : A.TextBox
    {
        protected override Type StyleKeyOverride => typeof(A.TextBox);
        public new string Text { get => base.Text ?? ""; set => base.Text = value; }
        /// <summary>Raised at once, not later like Avalonia's own event.</summary>
        public new event EventHandler TextChanged;
        public int SelectionLength => Math.Abs(SelectionEnd - SelectionStart);
        public CharacterCasing CharacterCasing;
        bool strike;
        /// <summary>A line through the text (checked list items).</summary>
        public Avalonia.Media.TextDecorationCollection TextDecorations { set { strike = value != null; InvalidateVisual(); } }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property != TextProperty) return;
            if (CharacterCasing == CharacterCasing.Upper && Text != Text.ToUpperInvariant()) { int at = CaretIndex; Text = Text.ToUpperInvariant(); CaretIndex = at; return; }
            TextChanged?.Invoke(this, EventArgs.Empty);
            if (strike) InvalidateVisual();
        }

        public override void Render(DrawingContext dc)
        {
            base.Render(dc);
            if (!strike || this.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is not { } tp || tp.TranslatePoint(default, this) is not { } at) return;
            var pen = new Pen(Foreground, Math.Max(1, FontSize / 14));
            double y = at.Y;
            foreach (var line in tp.TextLayout.TextLines)
            {
                double my = y + line.Baseline - FontSize * 0.27;
                if (line.WidthIncludingTrailingWhitespace > 0) dc.DrawLine(pen, new Avalonia.Point(at.X + line.Start, my), new Avalonia.Point(at.X + line.Start + line.Width, my));
                y += line.Height;
            }
        }
    }

    public sealed class PasswordBox : TextBox
    {
        public PasswordBox() { PasswordChar = '•'; }
        public string Password => Text;
    }

    public class ContextMenu : A.ContextMenu
    {
        protected override Type StyleKeyOverride => typeof(A.ContextMenu);
        public new bool IsOpen
        {
            get => base.IsOpen;
            set
            {
                if (!value) { Close(); return; }
                PlacementAnchor = A.Primitives.PopupPositioning.PopupAnchor.TopLeft; PlacementGravity = A.Primitives.PopupPositioning.PopupGravity.BottomRight;
                Placement = Popup.Like(Placement);
                base.Open(PlacementTarget);
            }
        }
        public double ActualWidth => Bounds.Width;
    }

    public class MenuItem : A.MenuItem
    {
        protected override Type StyleKeyOverride => typeof(A.MenuItem);
        public static readonly AttachedProperty<string> GestureProperty = AvaloniaProperty.RegisterAttached<MenuItem, A.MenuItem, string>("Gesture");
        public static string GetGesture(A.MenuItem m) => m.GetValue(GestureProperty);
        public static void SetGesture(A.MenuItem m, string s) => m.SetValue(GestureProperty, s);
        /// <summary>The shortcut shown at the end of the row, in Mac notation on a Mac.</summary>
        public string InputGestureText { set => SetGesture(this, Scrapbook.MacText.Keys(value)); }
    }
}

namespace System.Windows.Controls.Primitives
{
    public enum PopupAnimation { None, Fade }

    public class UniformGrid : A.Primitives.UniformGrid { }

    public class Popup : A.Primitives.Popup
    {
        static readonly List<Popup> open = new();

        public Popup()
        {
            Opened += (_, _) => open.Add(this);
            Closed += (_, _) => open.Remove(this);
        }

        /// <summary>Esc: closes the popup that lies on top (not the ones that only show something, like the copy of a dragged row).</summary>
        public static bool CloseTop()
        {
            if (open.LastOrDefault(p => p.IsLightDismissEnabled) is not { } top) return false;
            top.IsOpen = false;
            return true;
        }

        public bool StaysOpen { set => IsLightDismissEnabled = !value; }
        public bool AllowsTransparency { set { } }
        public PopupAnimation PopupAnimation { set { } }

        public new bool IsOpen
        {
            get => base.IsOpen;
            set
            {
                if (value && !base.IsOpen)
                {
                    WindowManagerAddShadowHint = false;
                    PlacementAnchor = A.Primitives.PopupPositioning.PopupAnchor.TopLeft; PlacementGravity = A.Primitives.PopupPositioning.PopupGravity.BottomRight;
                    Placement = Like(Placement);
                    // theme colors and events reach the popup through its target
                    if (Parent == null && PlacementTarget != null) ((ISetLogicalParent)this).SetParent(PlacementTarget);
                }
                base.IsOpen = value;
            }
        }

        /// <summary>WPF aligns a popup with the edge of its target, Avalonia centers it.</summary>
        internal static PlacementMode Like(PlacementMode m) => m switch
        {
            PlacementMode.Bottom => PlacementMode.BottomEdgeAlignedLeft,
            PlacementMode.Top => PlacementMode.TopEdgeAlignedLeft,
            PlacementMode.Right => PlacementMode.RightEdgeAlignedTop,
            _ => m
        };
    }
}
