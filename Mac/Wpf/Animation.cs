using System.Runtime.CompilerServices;
using Avalonia;

namespace System.Windows
{
    public readonly struct Duration(TimeSpan t) { public TimeSpan TimeSpan { get; } = t; public static implicit operator Duration(TimeSpan t) => new(t); }
}

namespace System.Windows.Media.Animation
{
    public enum EasingMode { EaseIn, EaseOut }
    public abstract class Ease { public EasingMode EasingMode { get; set; } = EasingMode.EaseOut; protected abstract int Power { get; } public double At(double t) => EasingMode == EasingMode.EaseIn ? Math.Pow(t, Power) : 1 - Math.Pow(1 - t, Power); }
    public sealed class QuadraticEase : Ease { protected override int Power => 2; }
    public sealed class CubicEase : Ease { protected override int Power => 3; }

    public readonly struct RepeatBehavior(double count) { public double Count { get; } = count; public static RepeatBehavior Forever => new(double.PositiveInfinity); }
    public readonly struct KeyTime { public double? Percent { get; init; } public TimeSpan Time { get; init; } public static KeyTime FromPercent(double p) => new() { Percent = p }; public static KeyTime FromTimeSpan(TimeSpan t) => new() { Time = t }; }
    public sealed record LinearDoubleKeyFrame(double Value, KeyTime KeyTime);

    public abstract class Timeline
    {
        public Duration Duration { get; set; }
        public RepeatBehavior RepeatBehavior { get; set; } = new(1);
        public Hook<EventHandler> Completed { get => new(f => done += f); set { } }
        EventHandler done;
        internal void Done() => done?.Invoke(this, EventArgs.Empty);
        internal abstract double At(double from, double k);
    }

    public sealed class DoubleAnimation : Timeline
    {
        readonly double? from; readonly double to;
        public Ease EasingFunction { get; set; }
        public DoubleAnimation(double to, Duration d) { this.to = to; Duration = d; }
        public DoubleAnimation(double from, double to, Duration d) : this(to, d) => this.from = from;
        internal override double At(double start, double k) { double a = from ?? start; return a + (to - a) * (EasingFunction?.At(k) ?? k); }
    }

    public sealed class DoubleAnimationUsingKeyFrames : Timeline
    {
        public List<LinearDoubleKeyFrame> KeyFrames { get; } = new();
        internal override double At(double start, double k)
        {
            double T(KeyTime t) => t.Percent ?? t.Time / Duration.TimeSpan;
            LinearDoubleKeyFrame a = null;
            foreach (var b in KeyFrames)
            {
                if (T(b.KeyTime) >= k) { double t0 = a == null ? 0 : T(a.KeyTime), v0 = a?.Value ?? start, t1 = T(b.KeyTime); return t1 <= t0 ? b.Value : v0 + (b.Value - v0) * (k - t0) / (t1 - t0); }
                a = b;
            }
            return a?.Value ?? start;
        }
    }

    /// <summary>Runs WPF-style animations of a number property; the timer only lives while something moves.</summary>
    public static class Animator
    {
        sealed class Run { public AvaloniaObject O; public StyledProperty<double> P; public Timeline A; public double From; public Diagnostics.Stopwatch Clock = Diagnostics.Stopwatch.StartNew(); }
        static readonly List<Run> runs = new();
        static Avalonia.Threading.DispatcherTimer timer;

        public static void BeginAnimation(this AvaloniaObject o, StyledProperty<double> p, Timeline a)
        {
            runs.RemoveAll(r => r.O == o && r.P == p);
            if (a == null) return;
            runs.Add(new Run { O = o, P = p, A = a, From = o.GetValue(p) });
            if (timer == null) { timer = new(Avalonia.Threading.DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) }; timer.Tick += (_, _) => Tick(); }
            timer.Start();
        }

        static void Tick()
        {
            foreach (var r in runs.ToList())
            {
                double rounds = r.A.Duration.TimeSpan > TimeSpan.Zero ? r.Clock.Elapsed / r.A.Duration.TimeSpan : double.PositiveInfinity;
                bool end = rounds >= r.A.RepeatBehavior.Count;
                r.O.SetValue(r.P, r.A.At(r.From, end ? 1 : rounds % 1));
                if (end && runs.Remove(r)) r.A.Done();
            }
            if (runs.Count == 0) timer.Stop();
        }
    }
}

namespace System.Windows.Media
{
    /// <summary>A callback for every frame while somebody listens.</summary>
    public static class CompositionTarget
    {
        static readonly Avalonia.Threading.DispatcherTimer timer = Make();
        static EventHandler frame;
        static Avalonia.Threading.DispatcherTimer Make() { var t = new Avalonia.Threading.DispatcherTimer(Avalonia.Threading.DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) }; t.Tick += (_, _) => frame?.Invoke(null, EventArgs.Empty); return t; }
        public static event EventHandler Rendering
        {
            add { frame += value; timer.Start(); }
            remove { frame -= value; if (frame == null) timer.Stop(); }
        }
    }
}

namespace System.Windows.Threading
{
    public static class DispatcherPriority
    {
        public static Avalonia.Threading.DispatcherPriority Background => Avalonia.Threading.DispatcherPriority.Background;
        public static Avalonia.Threading.DispatcherPriority Loaded => Avalonia.Threading.DispatcherPriority.Loaded;
        public static Avalonia.Threading.DispatcherPriority Input => Avalonia.Threading.DispatcherPriority.Input;
        public static Avalonia.Threading.DispatcherPriority Render => Avalonia.Threading.DispatcherPriority.Render;
        public static Avalonia.Threading.DispatcherPriority ApplicationIdle => Avalonia.Threading.DispatcherPriority.ApplicationIdle;
    }

    public sealed class DispatcherTimer : Avalonia.Threading.DispatcherTimer
    {
        public DispatcherTimer() { }
        public DispatcherTimer(Avalonia.Threading.DispatcherPriority p) : base(p) { }
        public DispatcherTimer(TimeSpan every, Avalonia.Threading.DispatcherPriority p, EventHandler tick, Avalonia.Threading.Dispatcher _) : base(p) { Interval = every; Tick += tick; Start(); }
    }

    /// <summary>Posted work: an exception reaches the app's error handler instead of vanishing in a task.</summary>
    public static class DispatcherExtensions
    {
        public static Task BeginInvoke(this Avalonia.Threading.Dispatcher d, Action a) => d.BeginInvoke(a, Avalonia.Threading.DispatcherPriority.Normal);
        public static Task BeginInvoke(this Avalonia.Threading.Dispatcher d, Action a, Avalonia.Threading.DispatcherPriority p) { d.Post(a, p); return Task.CompletedTask; }
        public static Task BeginInvoke(this Avalonia.Threading.Dispatcher d, Func<Task> a) => d.BeginInvoke(a, Avalonia.Threading.DispatcherPriority.Normal);
        public static Task BeginInvoke(this Avalonia.Threading.Dispatcher d, Func<Task> a, Avalonia.Threading.DispatcherPriority p) => d.BeginInvoke(async void () => await a(), p);
    }
}
