namespace System.Windows.Controls
{
    public enum MediaState { Manual, Stop }

    /// <summary>WPF's video element on top of <see cref="VideoPlayer"/>: shows the pictures of the running video.</summary>
    public sealed class MediaElement : Avalonia.Controls.Image
    {
        VideoPlayer player;
        Uri source;

        public MediaState LoadedBehavior { set { } }
        public MediaState UnloadedBehavior { set { } }
        public bool IsMuted { set { } }
        public bool ScrubbingEnabled { set { } }
        public event EventHandler MediaOpened, MediaEnded, MediaFailed;

        public new Uri Source
        {
            get => source;
            set
            {
                Close();
                source = value;
                player = new VideoPlayer(value.LocalPath);
                player.Opened += () => MediaOpened?.Invoke(this, EventArgs.Empty);
                player.Ended += () => MediaEnded?.Invoke(this, EventArgs.Empty);
                player.Failed += () => { Close(); MediaFailed?.Invoke(this, EventArgs.Empty); };
                player.FrameReady += () => { base.Source = player?.Frame; InvalidateVisual(); };
            }
        }

        public (bool HasTimeSpan, TimeSpan TimeSpan) NaturalDuration => player is { Duration: > 0 } p ? (true, TimeSpan.FromSeconds(p.Duration)) : default;
        public TimeSpan Position { get => TimeSpan.FromSeconds(player?.Position ?? 0); set { if (player != null) player.Position = value.TotalSeconds; } }
        public void Play() => player?.Play();
        public void Pause() => player?.Pause();
        public void Stop() => player?.Stop();
        public void Close() { base.Source = null; source = null; player?.Dispose(); player = null; }
    }
}
