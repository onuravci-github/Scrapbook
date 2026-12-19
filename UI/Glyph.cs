using System.Windows.Controls.Primitives;

namespace Scrapbook.UI;

/// <summary>Page/section icon: either a line icon name or a color emoji.</summary>
public static class Glyph
{
    public static bool IsEmoji(string s) => !string.IsNullOrEmpty(s) && !Icons.Has(s);

    public static FrameworkElement Make(string icon, double size, Brush brush = null)
    {
        if (IsEmoji(icon))
            return new Emoji.Wpf.TextBlock { Text = icon, FontSize = size * 0.92, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false, Margin = new Thickness(0, -2, 0, 0) };
        return Icons.Get(string.IsNullOrEmpty(icon) ? "page" : icon, size, 1.9, brush);
    }

    static readonly (string key, string list)[] EmojiSets =
    {
        ("frequent", "📝 📌 ⭐ ❤️ 🔥 ✨ 💡 🎯 ✅ 📚 🎬 🎵 🎮 ☕ 🍕 ✈️ 🏠 💼 🛒 🎁 💪 🌱 🐱 🌙 ☀️ 🌈 🍂 🎨 📷 💰"),
        ("faces", "😀 😄 😁 😆 😅 😂 😊 😇 🙂 😉 😌 😍 🥰 😘 😋 😜 🤪 😎 🤩 🥳 😏 😔 😟 🙁 😣 😫 🥺 😢 😭 😤 😡 🤯 😳 😱 😰 🤗 🤔 🤭 🤫 😐 😑 🙄 😴 🤒 🤕"),
        ("heartsSymbols", "❤️ 🧡 💛 💚 💙 💜 🖤 🤍 🤎 💔 💕 💖 💯 ✔️ ❌ ❗ ❓ ⚠️ 💤 💭 💬 ➡️ 🔴 🟠 🟡 🟢 🔵 🟣 ⚫ ⚪"),
        ("nature", "🐶 🐱 🐰 🦊 🐻 🐼 🐨 🐯 🦁 🐸 🐵 🐧 🐦 🦋 🐝 🌸 🌹 🌻 🌷 🌱 🌿 🍀 🍁 🍂 🌈 ⛅ 🌧️ ❄️ 🌊 🌙 ⭐"),
        ("food", "🍎 🍌 🍉 🍇 🍓 🍒 🍑 🥑 🥕 🌽 🍞 🧀 🍳 🍔 🍟 🍕 🌮 🍝 🍜 🍣 🍰 🎂 🍪 🍫 🍩 🍿 ☕ 🍵 🥤 🍷"),
        ("activities", "⚽ 🏀 🎾 🎮 🎲 🎯 🎬 🎥 📺 🎧 🎸 🎹 🎨 📚 📖 ✏️ 📝 📎 📅 ⏰ 💻 📱 📷 🎁 🛒 💼 🚗 ✈️ 🏖️ 🗺️ 🏆 🎉 🎈 🔑 💊 🏋️"),
    };

    /// <summary>Icon picker popup: emoji or line icon. Picking null reverts to the default.</summary>
    public static void Pick(FrameworkElement at, string current, Action<string> picked, string[] lineIcons)
    {
        Popup pop = null;
        var holder = new ContentControl { Focusable = false };
        bool emojiTab = true;   // always opens on the color emoji tab
        void Build()
        {
            var sp = new StackPanel { Width = 330 };
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            ToggleButton Tab(string t, bool on, Action a)
            {
                var b = new ToggleButton { Style = U.S("IconToggle"), Width = double.NaN, Height = 28, IsChecked = on, Margin = new Thickness(0, 0, 6, 0), Content = new TextBlock { Text = t, Margin = new Thickness(12, 0, 12, 0) }, Focusable = false };
                b.Click += (s, e) => a();
                tabs.Children.Add(b);
                return b;
            }
            Tab(Loc.T("glyph.tabEmoji"), emojiTab, () => { emojiTab = true; Build(); });
            Tab(Loc.T("glyph.tabIcon"), !emojiTab, () => { emojiTab = false; Build(); });
            var reset = new Button { Style = U.S("MenuRow"), Padding = new Thickness(8, 4, 8, 4), Content = new TextBlock { Text = Loc.T("glyph.remove"), FontSize = 12 }, HorizontalAlignment = HorizontalAlignment.Right };
            reset.Click += (s, e) => { pop.IsOpen = false; picked(null); };
            var head = new DockPanel();
            DockPanel.SetDock(reset, Dock.Right);
            head.Children.Add(reset);
            head.Children.Add(tabs);
            sp.Children.Add(head);
            var inner = new StackPanel();
            if (emojiTab)
            {
                foreach (var (key, list) in EmojiSets)
                {
                    var h = U.T(Loc.T("glyph.set." + key), 11.5, "Sub", FontWeights.SemiBold); h.Margin = new Thickness(2, 6, 0, 2);
                    inner.Children.Add(h);
                    var wp = new WrapPanel();
                    foreach (var e in list.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var em = e;
                        var b = new Button { Style = U.S("IconBtn"), Width = 36, Height = 36, Focusable = false, Content = new Emoji.Wpf.TextBlock { Text = em, FontSize = 20, IsHitTestVisible = false } };
                        if (current == em) b.SetResourceReference(Control.BackgroundProperty, "C.Tint");
                        b.Click += (s, a) => { pop.IsOpen = false; picked(em); };
                        wp.Children.Add(b);
                    }
                    inner.Children.Add(wp);
                }
            }
            else
            {
                var wp = new WrapPanel();
                foreach (var ic in lineIcons)
                {
                    var name = ic;
                    var b = new Button { Style = U.S("IconBtn"), Width = 38, Height = 38, Focusable = false, Content = Icons.Get(name, 19) };
                    if (current == name) b.SetResourceReference(Control.BackgroundProperty, "C.Tint");
                    b.Click += (s, a) => { pop.IsOpen = false; picked(name); };
                    wp.Children.Add(b);
                }
                inner.Children.Add(wp);
            }
            sp.Children.Add(new ScrollViewer { Content = inner, MaxHeight = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            holder.Content = sp;
        }
        Build();
        pop = U.Pop(at, holder);
        pop.IsOpen = true;
    }

    public static readonly string[] PageIcons = { "page", "note", "sticky", "list", "book", "calendar", "cloud", "bulb", "check", "film", "music", "heart", "star", "chat", "home", "work", "plane", "cart", "game", "leaf", "coffee", "camera", "user", "target", "pin", "sparkle", "image", "link", "mic", "tag", "map", "clock", "alarm", "palette", "gear", "folder" };
}
