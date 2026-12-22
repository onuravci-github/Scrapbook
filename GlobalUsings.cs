global using System.IO;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using System.Windows.Input;
global using Scrapbook.Core;
global using Scrapbook.UI;
global using Scrapbook.Board;
#if !MAC
global using Drawn = System.Windows.FrameworkElement;   // base of elements that draw themselves (Mac\Wpf\Controls.cs)
#endif
global using Path = System.IO.Path;
global using Page = Scrapbook.Core.Page;
global using Section = Scrapbook.Core.Section;
