using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SPath = System.Windows.Shapes.Path;

namespace Scrapbook;

/// <summary>
/// The Google Drive pill in the top bar (left of the Look button): "Connect to Drive" or "Drive · 2 min ago",
/// a small spinner while backing up and a red dot after a failed backup. Click: the "Encryption and backup" window.
/// </summary>
public sealed partial class MainWindow
{
    Button drivePill;
    TextBlock drivePillText;
    FrameworkElement drivePillSpin, drivePillIcon;
    Ellipse drivePillDot;
    System.Windows.Threading.DispatcherTimer drivePillTimer;

    /// <summary>Tests: pretend a Drive connection (screenshots without a Google account).</summary>
    public static bool? TestDriveConnected;
    public static string TestDriveEmail;

    public bool DriveConnected => TestDriveConnected ?? (GoogleDrive.Available && GoogleDrive.Connected);
    public string DriveEmail => TestDriveConnected != null ? TestDriveEmail : Cfg.DriveEmail;

    FrameworkElement BuildDrivePill()
    {
        drivePillText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = U.Sz(12.5, 13), TextTrimming = TextTrimming.CharacterEllipsis };
        var icon = Icons.Get("cloud", 16, 2);
        ((FrameworkElement)icon).Margin = new Thickness(0, 0, 7, 0);
        ((FrameworkElement)icon).VerticalAlignment = VerticalAlignment.Center;
        // spinner: an arc that turns only while a backup runs
        var arc = new SPath { Data = Geometry.Parse("M8,1 A7,7 0 0 1 15,8"), StrokeThickness = 2, Width = 16, Height = 16, Stretch = Stretch.None, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        arc.SetResourceReference(Shape.StrokeProperty, "C.Accent");
        arc.RenderTransform = new RotateTransform(0, 8, 8);
        drivePillSpin = new Grid { Width = 16, Height = 16, Margin = new Thickness(0, 0, 7, 0), Visibility = Visibility.Collapsed, Children = { arc } };
        drivePillDot = new Ellipse { Width = 7, Height = 7, Fill = Pal.Br("#E5483F"), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        var dp = new DockPanel { LastChildFill = true };
        drivePillIcon = (FrameworkElement)icon;
        DockPanel.SetDock(icon, Dock.Left); dp.Children.Add(icon);
        DockPanel.SetDock(drivePillSpin, Dock.Left); dp.Children.Add(drivePillSpin);
        DockPanel.SetDock(drivePillDot, Dock.Right); dp.Children.Add(drivePillDot);
        dp.Children.Add(drivePillText);

#if MAC
        drivePill = new Button { Style = U.S("PillBtn") };
#else
        var t = new ControlTemplate(typeof(Button));
        var f = new FrameworkElementFactory(typeof(Border), "b");
        f.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        f.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        f.SetValue(Border.PaddingProperty, new Thickness(11, 0, 11, 0));
        f.SetResourceReference(Border.BackgroundProperty, "C.Field");
        f.SetResourceReference(Border.BorderBrushProperty, "C.FieldLine");
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        f.AppendChild(cp);
        t.VisualTree = f;
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("C.Accent"), "b"));
        t.Triggers.Add(hover);
        drivePill = new Button { Template = t };
#endif
        drivePill.Content = dp; drivePill.Width = U.Sz(160, 172); drivePill.Height = 32; drivePill.Cursor = Cursors.Hand; drivePill.Focusable = false; drivePill.Margin = new Thickness(0, 0, 8, 0); drivePill.VerticalAlignment = VerticalAlignment.Center;
        drivePill.SetResourceReference(ForegroundProperty, "C.Ink");
        drivePill.Click += (s, e) => { OpenSecurity(); UpdateDrivePill(); };
        drivePillTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        drivePillTimer.Tick += (s, e) => { if (IsVisible && WindowState != WindowState.Minimized) UpdateDrivePill(); };
        drivePillTimer.Start();
        UpdateDrivePill();
        return drivePill;
    }

    /// <summary>Refreshes the pill text, spinner and error dot.</summary>
    public void UpdateDrivePill()
    {
        if (drivePill == null) return;
        drivePill.Visibility = GoogleDrive.Available || TestDriveConnected != null ? Visibility.Visible : Visibility.Collapsed;
        bool on = DriveConnected;
        bool failed = on && (Cfg.BackupPending || LastBackupResult == "failed");
        string text, tip;
        if (backupBusy) { text = Loc.T("pill.backingUp"); tip = Loc.T("backup.running"); }
        else if (!on) { text = Loc.T("pill.connect"); tip = Loc.T("drive.pitch"); }
        else if (Cfg.LastBackupUtc == DateTime.MinValue) { text = Loc.T("pill.noBackup"); tip = DriveEmail ?? Loc.T("drive.connectedShort"); }
        else { text = Loc.F("pill.drive", Txt.Ago(Cfg.LastBackupUtc.ToLocalTime())); tip = BackupPolicy.LastText(Cfg.LastBackupUtc, DateTime.Now); }
        if (failed && !backupBusy) tip = Loc.T("pill.failed");
        drivePillText.Text = text;
        drivePill.ToolTip = tip;
        drivePillDot.Visibility = failed && !backupBusy ? Visibility.Visible : Visibility.Collapsed;
        bool spin = backupBusy && SystemParameters.ClientAreaAnimation;
        drivePillSpin.Visibility = backupBusy ? Visibility.Visible : Visibility.Collapsed;
        drivePillIcon.Visibility = backupBusy ? Visibility.Collapsed : Visibility.Visible;   // the spinner takes the icon's place
        var rt = (RotateTransform)((SPath)((Grid)drivePillSpin).Children[0]).RenderTransform;
        if (spin) rt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever });
        else rt.BeginAnimation(RotateTransform.AngleProperty, null);   // no animation when idle
    }

    public string DrivePillText => drivePillText?.Text;

    /// <summary>Tests: show the pill as if a backup were running.</summary>
    public void TestPillBusy(bool busy) { backupBusy = busy; UpdateDrivePill(); }
}
