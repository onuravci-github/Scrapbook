using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using A = Avalonia.Input;

namespace System.Windows
{
    public static class DataFormats
    {
        public const string FileDrop = "FileDrop", UnicodeText = "UnicodeText", Bitmap = "Bitmap", Html = "HTML Format";
    }

    public interface IDataObject
    {
        bool GetDataPresent(string format);
        object GetData(string format);
    }

    /// <summary>Data of our own (cards, a dragged page or section): a text form for other apps plus private formats.</summary>
    public sealed class DataObject : IDataObject
    {
        internal readonly Dictionary<string, object> Values = new();
        public DataObject() { }
        public DataObject(string format, object value) => Values[format] = value;
        public void SetData(string format, object value) => Values[format] = value;
        public void SetText(string s) => Values[DataFormats.UnicodeText] = s;
        public void SetImage(BitmapSource b) => Values[DataFormats.Bitmap] = b;
        public bool GetDataPresent(string format) => Values.ContainsKey(format);
        public object GetData(string format) => Values.GetValueOrDefault(format);
    }

    /// <summary>What the clipboard or a drop from another app holds, read when the drop arrives.</summary>
    sealed class SystemData : IDataObject
    {
        static readonly DataFormat<string> MacHtml = DataFormat.CreateStringPlatformFormat("public.html"), WinHtml = DataFormat.CreateStringPlatformFormat("HTML Format");
        static DataFormat<string> HtmlFormat => OperatingSystem.IsMacOS() ? MacHtml : WinHtml;
        internal static DataFormat<string> Own(string name) => DataFormat.CreateStringApplicationFormat(name);

        readonly HashSet<string> formats;
        readonly Func<string, object> read;
        SystemData(IEnumerable<DataFormat> f, Func<string, object> read)
        {
            this.read = read;
            formats = f.Select(x => x.Equals(DataFormat.File) ? DataFormats.FileDrop : x.Equals(DataFormat.Text) ? DataFormats.UnicodeText : x.Equals(DataFormat.Bitmap) ? DataFormats.Bitmap : x.Equals(HtmlFormat) ? DataFormats.Html : x.Identifier).ToHashSet();
        }

        static string[] Paths(IEnumerable<IStorageItem> items) => items?.Select(i => i.TryGetLocalPath()).Where(p => p != null).ToArray();

        public static SystemData From(IDataTransfer t) => new(t.Formats, f => f switch
        {
            DataFormats.FileDrop => Paths(t.TryGetFiles()),
            DataFormats.UnicodeText => t.TryGetText(),
            DataFormats.Bitmap => t.TryGetBitmap(),
            DataFormats.Html => t.TryGetValue(HtmlFormat),
            _ => t.TryGetValue(Own(f))
        });

        public static SystemData From(IClipboard c) => new(Modal.Wait(c.GetDataFormatsAsync()), f => f switch
        {
            DataFormats.FileDrop => Paths(Modal.Wait(c.TryGetFilesAsync())),
            DataFormats.UnicodeText => Modal.Wait(c.TryGetTextAsync()),
            DataFormats.Bitmap => Modal.Wait(c.TryGetBitmapAsync()),
            DataFormats.Html => Modal.Wait(c.TryGetValueAsync(HtmlFormat)),
            _ => Modal.Wait(c.TryGetValueAsync(Own(f)))
        });

        public bool GetDataPresent(string format) => formats.Contains(format);
        public object GetData(string format) { if (!formats.Contains(format)) return null; try { return read(format); } catch (Exception e) { Store.Log("read " + format + ": " + e.Message); return null; } }
    }

    public static class Clipboard
    {
        static IClipboard Sys => Window.Any?.Clipboard;
        public static IDataObject GetDataObject() => Sys == null ? null : SystemData.From(Sys);
        public static bool ContainsText() => GetDataObject()?.GetDataPresent(DataFormats.UnicodeText) == true;
        public static string GetText() => Sys == null ? "" : Modal.Wait(Sys.TryGetTextAsync()) ?? "";
        public static void SetText(string s) { if (Sys != null) Modal.Wait(Sys.SetTextAsync(s)); }
        public static void SetDataObject(DataObject d, bool copy)
        {
            var item = new DataTransferItem();
            foreach (var (k, v) in d.Values)
                if (k == DataFormats.UnicodeText) item.SetText((string)v);
                else if (k == DataFormats.Bitmap) item.SetBitmap((BitmapSource)v);
                else item.Set(SystemData.Own(k), (string)v);
            var t = new DataTransfer(); t.Add(item);
            if (Sys != null) Modal.Wait(Sys.SetDataAsync(t));
        }
    }

    public delegate void DragEventHandler(object sender, DragEventArgs e);
    public delegate void GiveFeedbackEventHandler(object sender, EventArgs e);

    public sealed class DragEventArgs(IDataObject data, Func<Avalonia.Visual, Point> pos)
    {
        public IDataObject Data => data;
        public DragDropEffects Effects { get; set; } = DragDropEffects.Copy;
        public bool Handled { get; set; }
        public Point GetPosition(Avalonia.Visual v) => pos(v);
    }

    /// <summary>
    /// Drops from other apps come through Avalonia. Dragging a page or section inside the sidebar never leaves the app, so it
    /// follows the pointer itself: no system drag session, same behaviour everywhere.
    /// </summary>
    public static class DragDrop
    {
        sealed class Target { public DragEventHandler Over, Leave, Drop; public bool Wired; }
        static readonly ConditionalWeakTable<Control, Target> targets = new();

        internal static bool Allowed(Control c) => A.DragDrop.GetAllowDrop(c);
        internal static void Allow(Control c, bool on)
        {
            A.DragDrop.SetAllowDrop(c, on);
            var t = targets.GetOrCreateValue(c);
            if (!on || t.Wired) return;
            t.Wired = true;
            void Go(DragEventHandler h, A.DragEventArgs a)
            {
                if (h == null) return;
                var e = new DragEventArgs(SystemData.From(a.DataTransfer), v => a.GetPosition(v));
                h(c, e); a.DragEffects = e.Effects; a.Handled = e.Handled;
            }
            A.DragDrop.AddDragOverHandler(c, (_, a) => Go(t.Over, a));
            A.DragDrop.AddDragLeaveHandler(c, (_, a) => Go(t.Leave, a));
            A.DragDrop.AddDropHandler(c, (_, a) => Go(t.Drop, a));
        }

        extension(Control c)
        {
            public Hook<DragEventHandler> DragOver { get => new(f => targets.GetOrCreateValue(c).Over += f); set { } }
            public Hook<DragEventHandler> DragLeave { get => new(f => targets.GetOrCreateValue(c).Leave += f); set { } }
            public Hook<DragEventHandler> Drop { get => new(f => targets.GetOrCreateValue(c).Drop += f); set { } }
        }

        /// <summary>Drags until the button is released (returns then, like WPF). <paramref name="feedback"/> runs on every move.</summary>
        public static void DoDragDrop(Control source, DataObject data, Action feedback)
        {
            if (TopLevel.GetTopLevel(source) is not { } top) return;
            var frame = new Avalonia.Threading.DispatcherFrame();
            (Control c, Target t) over = default;
            DragEventArgs Args() => new(data, v => Mouse.GetPosition(v));
            void Move()
            {
                feedback();
                (Control, Target) now = default;
                for (var v = top.InputHitTest(Mouse.GetPosition(top)) as Avalonia.Visual; v != null; v = v.GetVisualParent())
                    if (v is Control c && targets.TryGetValue(c, out var t) && t.Over != null) { now = (c, t); break; }
                if (over.c != null && over.c != now.Item1) over.t.Leave?.Invoke(over.c, Args());
                over = now;
                if (over.c != null) over.t.Over(over.c, Args());
            }
            void OnMove(object s, PointerEventArgs e) { Move(); e.Handled = true; }
            void OnUp(object s, PointerReleasedEventArgs e) { e.Handled = true; frame.Continue = false; }
            void OnKey(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; Leave(); frame.Continue = false; } }
            void Leave() { if (over.c != null) over.t.Leave?.Invoke(over.c, Args()); over = default; }
            top.AddHandler(InputElement.PointerMovedEvent, OnMove, RoutingStrategies.Tunnel, true);
            top.AddHandler(InputElement.PointerReleasedEvent, OnUp, RoutingStrategies.Tunnel, true);
            top.AddHandler(InputElement.KeyDownEvent, OnKey, RoutingStrategies.Tunnel, true);
            try { Avalonia.Threading.Dispatcher.UIThread.PushFrame(frame); }
            finally
            {
                top.RemoveHandler(InputElement.PointerMovedEvent, OnMove);
                top.RemoveHandler(InputElement.PointerReleasedEvent, OnUp);
                top.RemoveHandler(InputElement.KeyDownEvent, OnKey);
            }
            if (over.c != null) over.t.Drop?.Invoke(over.c, Args());
        }
    }
}

namespace Microsoft.Win32
{
    /// <summary>The system's file dialogs with the members of the Windows ones.</summary>
    public abstract class FileDialogBase
    {
        public string Title, InitialDirectory, FileName = "", Filter = "";

        protected static IStorageProvider Files => System.Windows.Window.Any.StorageProvider;
        protected IStorageFolder Start => string.IsNullOrEmpty(InitialDirectory) ? null : System.Windows.Modal.Wait(Files.TryGetFolderFromPathAsync(InitialDirectory));

        /// <summary>"Images|*.png;*.jpg|All files|*.*"</summary>
        protected List<FilePickerFileType> Types()
        {
            var p = Filter.Split('|'); var l = new List<FilePickerFileType>();
            for (int i = 0; i + 1 < p.Length; i += 2) l.Add(p[i + 1] == "*.*" ? new FilePickerFileType(p[i]) { Patterns = new[] { "*" }, AppleUniformTypeIdentifiers = new[] { "public.item" } } : new FilePickerFileType(p[i]) { Patterns = p[i + 1].Split(';') });
            return l;
        }
    }

    public sealed class OpenFileDialog : FileDialogBase
    {
        public bool Multiselect;
        public string[] FileNames = Array.Empty<string>();
        public bool? ShowDialog(Avalonia.Controls.Window owner)
        {
            var r = System.Windows.Modal.Wait(Files.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = Multiselect, Title = Title, FileTypeFilter = Types(), SuggestedStartLocation = Start }));
            FileNames = r.Select(f => f.TryGetLocalPath()).Where(f => f != null).ToArray();
            FileName = FileNames.FirstOrDefault() ?? "";
            return FileNames.Length > 0;
        }
    }

    public sealed class SaveFileDialog : FileDialogBase
    {
        public bool? ShowDialog(Avalonia.Controls.Window owner)
        {
            var types = Types();
            var r = System.Windows.Modal.Wait(Files.SaveFilePickerAsync(new FilePickerSaveOptions { Title = Title, SuggestedFileName = System.IO.Path.GetFileNameWithoutExtension(FileName), DefaultExtension = System.IO.Path.GetExtension(FileName).TrimStart('.'), FileTypeChoices = types, ShowOverwritePrompt = true, SuggestedStartLocation = Start }));
            FileName = r?.TryGetLocalPath() ?? "";
            return FileName.Length > 0;
        }
    }

    public sealed class OpenFolderDialog : FileDialogBase
    {
        public string FolderName;
        public bool? ShowDialog(Avalonia.Controls.Window owner)
        {
            var r = System.Windows.Modal.Wait(Files.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Title, SuggestedStartLocation = Start }));
            FolderName = r.FirstOrDefault()?.TryGetLocalPath();
            return FolderName != null;
        }
    }
}
