using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace System.Windows.Input;

[Flags] public enum ModifierKeys { None = 0, Alt = 1, Control = 2, Shift = 4 }
public enum MouseButton { Left, Middle, Right, Other }
public enum MouseButtonState { Released, Pressed }

public delegate void MouseEventHandler(object sender, MouseEventArgs e);
public delegate void MouseButtonEventHandler(object sender, MouseButtonEventArgs e);
public delegate void MouseWheelEventHandler(object sender, MouseWheelEventArgs e);
public delegate void KeyboardFocusChangedEventHandler(object sender, KeyboardFocusChangedEventArgs e);

/// <summary>Lets "element.MouseEnter += handler" be written for a WPF event that is attached to an Avalonia element from outside.</summary>
public readonly struct Hook<T>(Action<T> add, Action<T> remove = null) where T : Delegate
{
    readonly Action<T> add = add, remove = remove;
    public static Hook<T> operator +(Hook<T> h, T f) { h.add(f); return h; }
    public static Hook<T> operator -(Hook<T> h, T f) { h.remove?.Invoke(f); return h; }
}

public class MouseEventArgs(PointerEventArgs e)
{
    public PointerEventArgs Source { get; } = e;
    public bool Handled { get => Source.Handled; set => Source.Handled = value; }
    public object OriginalSource => Source.Source;
    public Point GetPosition(Avalonia.Visual to) => Source.GetPosition(to);
    public MouseButtonState LeftButton => Source.Properties.IsLeftButtonPressed ? MouseButtonState.Pressed : MouseButtonState.Released;
}

public sealed class MouseButtonEventArgs(PointerEventArgs e) : MouseEventArgs(e)
{
    public int ClickCount => (Source as PointerPressedEventArgs)?.ClickCount ?? 1;
    public MouseButton ChangedButton => Mouse.ButtonOf(Source);
}

public sealed class MouseWheelEventArgs(PointerWheelEventArgs e) : MouseEventArgs(e)
{
    /// <summary>120 = one notch of a mouse wheel (WPF); fractions from a trackpad.</summary>
    public double Delta => e.Delta.Y * 120;

    /// <summary>How far the page moves: a trackpad gives exact pixels, a wheel notch counts 96.</summary>
    public double PanX => Pan(v => v.X);
    public double PanY => Pan(v => v.Y);
    double Pan(Func<Avalonia.Vector, double> axis) => e.PlatformDeltaInfo is { Unit: Avalonia.Input.Raw.PointerWheelPlatformDeltaUnit.Pixels } exact ? axis(exact.Value) : axis(e.Delta) * 96;
}

public sealed class KeyboardFocusChangedEventArgs(FocusChangedEventArgs e)
{
    public object NewFocus => e.NewFocusedElement;
}

public static class Mouse
{
    internal static PointerEventArgs Last;
    internal static PointerPressedEventArgs LastPress;
    static MouseButton pressed;

    public static MouseButtonState LeftButton => Last is { } e && e.Properties.IsLeftButtonPressed ? MouseButtonState.Pressed : MouseButtonState.Released;
    public static object Captured => Last?.Pointer.Captured;
    public static Point GetPosition(Avalonia.Visual to) => Last == null ? default : Last.GetPosition(to);

    /// <summary>Control + click is the Mac's right click.</summary>
    internal static MouseButton ButtonOf(PointerEventArgs e)
    {
        var kind = e.Properties.PointerUpdateKind;
        if (kind is PointerUpdateKind.LeftButtonPressed) return pressed = OperatingSystem.IsMacOS() && (e.KeyModifiers & KeyModifiers.Control) != 0 ? MouseButton.Right : MouseButton.Left;
        return kind switch
        {
            PointerUpdateKind.LeftButtonReleased => pressed == MouseButton.Right ? MouseButton.Right : MouseButton.Left,
            PointerUpdateKind.RightButtonPressed or PointerUpdateKind.RightButtonReleased => MouseButton.Right,
            PointerUpdateKind.MiddleButtonPressed or PointerUpdateKind.MiddleButtonReleased => MouseButton.Middle,
            _ => MouseButton.Other
        };
    }

    /// <summary>Follows pointer, keys and focus of every window (called once at start-up).</summary>
    internal static void Init()
    {
        const RoutingStrategies first = RoutingStrategies.Tunnel;
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((_, e) => { Last = LastPress = e; Keyboard.Set(e.KeyModifiers); }, first, true);
        InputElement.PointerMovedEvent.AddClassHandler<TopLevel>((_, e) => { Last = e; Keyboard.Set(e.KeyModifiers); }, first, true);
        InputElement.PointerReleasedEvent.AddClassHandler<TopLevel>((_, e) => { Last = e; Keyboard.Set(e.KeyModifiers); }, first, true);
        InputElement.PointerWheelChangedEvent.AddClassHandler<TopLevel>((_, e) => { Last = e; Keyboard.Set(e.KeyModifiers); }, first, true);
        InputElement.KeyDownEvent.AddClassHandler<TopLevel>((_, e) => Keyboard.Down(e), first, true);
        InputElement.KeyUpEvent.AddClassHandler<TopLevel>((_, e) => Keyboard.Up(e), first, true);
        InputElement.GotFocusEvent.AddClassHandler<InputElement>((_, e) => Keyboard.FocusedElement = e.Source, handledEventsToo: true);
        InputElement.LostFocusEvent.AddClassHandler<InputElement>((_, e) => { if (Keyboard.FocusedElement == e.Source) Keyboard.FocusedElement = null; }, handledEventsToo: true);
    }
}

public static class Keyboard
{
    static KeyModifiers mods;
    static readonly HashSet<Key> down = new();
    internal static bool Repeating;

    /// <summary>⌘ plays the part of Ctrl on a Mac.</summary>
    public static ModifierKeys Modifiers
    {
        get
        {
            var command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
            return ((mods & command) != 0 ? ModifierKeys.Control : 0) | ((mods & KeyModifiers.Shift) != 0 ? ModifierKeys.Shift : 0) | ((mods & KeyModifiers.Alt) != 0 ? ModifierKeys.Alt : 0);
        }
    }

    public static object FocusedElement { get; internal set; }
    public static void Focus(Control c) => c?.Focus();

    internal static void Set(KeyModifiers m) => mods = m;
    internal static void Down(KeyEventArgs e) { mods = e.KeyModifiers; Repeating = !down.Add(e.Key); }
    internal static void Up(KeyEventArgs e)
    {
        mods = e.KeyModifiers; down.Remove(e.Key);
        if (e.Key is Key.LWin or Key.RWin) down.Clear();   // macOS reports no key-up while ⌘ is held
    }
    /// <summary>After a key that came from the menu at the top of the screen: nobody holds it down.</summary>
    internal static void Release(Key k) { down.Remove(k); mods = 0; }
    internal static void Reset() { down.Clear(); mods = 0; }
}

public static class Cursors
{
    static readonly Dictionary<StandardCursorType, Cursor> made = new();
    static Cursor C(StandardCursorType t) { if (!made.TryGetValue(t, out var c)) made[t] = c = new Cursor(t); return c; }
    /// <summary>The Windows version shows the hand over everything that can be pressed; a Mac keeps the arrow there.</summary>
    public static Cursor Hand => C(StandardCursorType.Arrow);
    public static Cursor Link => C(StandardCursorType.Hand);
    public static Cursor IBeam => C(StandardCursorType.Ibeam);
    public static Cursor Cross => C(StandardCursorType.Cross);
    public static Cursor Pen => C(StandardCursorType.Cross);
    public static Cursor ScrollAll => C(StandardCursorType.SizeAll);
    public static Cursor SizeWE => C(StandardCursorType.SizeWestEast);
    public static Cursor SizeNS => C(StandardCursorType.SizeNorthSouth);
    public static Cursor SizeNWSE => C(StandardCursorType.BottomRightCorner);
}

/// <summary>The WPF input events and members of elements.</summary>
public static class InputExtensions
{
    static Hook<MouseButtonEventHandler> Button(Control c, RoutedEvent ev, RoutingStrategies how, MouseButton? only) =>
        new(f => c.AddHandler(ev, (object s, RoutedEventArgs a) => { var e = new MouseButtonEventArgs((PointerEventArgs)a); if (only == null || e.ChangedButton == only) f(s, e); }, how));
    static Hook<MouseEventHandler> Move(Control c, RoutedEvent ev, RoutingStrategies how) =>
        new(f => c.AddHandler(ev, (object s, RoutedEventArgs a) => f(s, new MouseEventArgs((PointerEventArgs)a)), how));
    static Hook<MouseWheelEventHandler> Wheel(Control c, RoutingStrategies how) =>
        new(f => c.AddHandler(InputElement.PointerWheelChangedEvent, (object s, PointerWheelEventArgs a) => f(s, new MouseWheelEventArgs(a)), how));

    const RoutingStrategies Up = RoutingStrategies.Bubble, First = RoutingStrategies.Tunnel;

    extension(Control c)
    {
        public Hook<MouseButtonEventHandler> MouseLeftButtonDown { get => Button(c, InputElement.PointerPressedEvent, Up, MouseButton.Left); set { } }
        public Hook<MouseButtonEventHandler> MouseLeftButtonUp { get => Button(c, InputElement.PointerReleasedEvent, Up, MouseButton.Left); set { } }
        public Hook<MouseButtonEventHandler> PreviewMouseDown { get => Button(c, InputElement.PointerPressedEvent, First, null); set { } }
        public Hook<MouseButtonEventHandler> PreviewMouseUp { get => Button(c, InputElement.PointerReleasedEvent, First, null); set { } }
        public Hook<MouseButtonEventHandler> PreviewMouseLeftButtonDown { get => Button(c, InputElement.PointerPressedEvent, First, MouseButton.Left); set { } }
        public Hook<MouseButtonEventHandler> PreviewMouseLeftButtonUp { get => Button(c, InputElement.PointerReleasedEvent, First, MouseButton.Left); set { } }
        public Hook<MouseEventHandler> MouseMove { get => Move(c, InputElement.PointerMovedEvent, Up); set { } }
        public Hook<MouseEventHandler> PreviewMouseMove { get => Move(c, InputElement.PointerMovedEvent, First); set { } }
        public Hook<MouseEventHandler> MouseEnter { get => Move(c, InputElement.PointerEnteredEvent, RoutingStrategies.Direct); set { } }
        public Hook<MouseEventHandler> MouseLeave { get => Move(c, InputElement.PointerExitedEvent, RoutingStrategies.Direct); set { } }
        public Hook<MouseWheelEventHandler> MouseWheel { get => Wheel(c, Up); set { } }
        public Hook<MouseWheelEventHandler> PreviewMouseWheel { get => Wheel(c, First); set { } }
        public Hook<MouseButtonEventHandler> MouseDoubleClick { get => new(f => c.AddHandler(InputElement.PointerPressedEvent, (object s, PointerPressedEventArgs a) => { if (a.ClickCount == 2) f(s, new MouseButtonEventArgs(a)); }, Up, true)); set { } }
        public Hook<EventHandler> LostMouseCapture { get => new(f => c.AddHandler(InputElement.PointerCaptureLostEvent, (object s, PointerCaptureLostEventArgs _) => f(s, EventArgs.Empty), Up | RoutingStrategies.Direct)); set { } }
        public Hook<EventHandler<KeyEventArgs>> PreviewKeyDown { get => new(f => c.AddHandler(InputElement.KeyDownEvent, f, First)); set { } }
        public Hook<EventHandler<KeyEventArgs>> PreviewKeyUp { get => new(f => c.AddHandler(InputElement.KeyUpEvent, f, First)); set { } }
        public Hook<KeyboardFocusChangedEventHandler> LostKeyboardFocus { get => new(f => c.LostFocus += (s, e) => f(s, new KeyboardFocusChangedEventArgs(e))); set { } }

        public bool IsMouseOver => c.IsPointerOver;
        public bool IsKeyboardFocused => c.IsFocused;
        public bool IsMouseCaptured => Mouse.Captured == c;
        public void CaptureMouse() => Mouse.Last?.Pointer.Capture(c);
        public void ReleaseMouseCapture() { if (Mouse.Captured == c) Mouse.Last.Pointer.Capture(null); }
    }

    extension(KeyEventArgs e)
    {
        public Key SystemKey => e.Key;
        public bool IsRepeat => Keyboard.Repeating;
    }
}
