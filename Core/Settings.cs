using System.Text.Json;

namespace Scrapbook.Core;

/// <summary>
/// User settings, stored as %APPDATA%\Creaps\Scrapbook\settings.json.
/// Ids from the older Defter app (theme, background) and its settings file name are converted on load (see LegacyNames).
/// </summary>
public sealed class Settings
{
    public string Theme { get; set; } = "night";
    public bool Motion { get; set; } = true;
    public bool WheelZoom { get; set; }
    public bool ShowMap { get; set; } = true;
    /// <summary>0.0.3: the mini map became on by default; turned on once for existing settings too.</summary>
    public bool MapDefault003 { get; set; }
    public double SideW { get; set; } = 276;
    public bool SideHidden { get; set; }
    public double PreviewW { get; set; } = 560;
    public double X { get; set; } = double.NaN;
    public double Y { get; set; } = double.NaN;
    public double W { get; set; } = 1440;
    public double H { get; set; } = 900;
    public bool Max { get; set; } = true;
    public string NewPageBg { get; set; } = "cream";
    public string NewPagePaper { get; set; } = "lines";
    public bool Tray { get; set; } = true;          // keep running in the tray when the window is closed
    public bool AutoStart { get; set; } = true;     // start in the tray when Windows starts
    public bool Sound { get; set; } = true;         // reminder sound
    public double ChimeVolume { get; set; } = 0.5;
    public double BgIntensity { get; set; } = 0.5;  // background visibility
    public List<string> CustomPapers { get; set; } = new();
    public bool TrayHintShown { get; set; }
    public string Language { get; set; }            // "en" | "tr" | null (= follow the Windows language)
    public bool CheckForUpdatesAutomatically { get; set; } = true;
    public DateTime LastUpdateCheckUtc { get; set; } = DateTime.MinValue;
    public string SkippedVersion { get; set; }
    // ---- 0.0.4: encrypted backups
    public bool BackupToFolder { get; set; }
    public string BackupFolder { get; set; }
    public bool BackupToDrive { get; set; }
    /// <summary>The connected Google account (shown in the app only).</summary>
    public string DriveEmail { get; set; }
    public bool BackupVideos { get; set; }
    /// <summary>"off" | "regular" (0.0.4's "daily"/"close" become "regular")</summary>
    public string BackupAuto { get; set; } = BackupPolicy.Regular;
    /// <summary>Regular backups: minutes between checks (10, 30 or 60).</summary>
    public int BackupIntervalMinutes { get; set; } = 10;
    /// <summary>Fingerprint of the notebook at the last successful backup (no new backup without a change).</summary>
    public string LastBackupHash { get; set; }
    public DateTime LastBackupUtc { get; set; } = DateTime.MinValue;
    /// <summary>The last automatic backup could not finish (offline): try again later.</summary>
    public bool BackupPending { get; set; }

    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
    public static string FilePath => Path.Combine(Store.AppDataDir, "settings.json");
    static string LegacyPath => Path.Combine(Store.AppDataDir, LegacyNames.SettingsFile);
    public static bool ReadOnly;   // test mode: settings are never written

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath)) return (JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Opt) ?? new()).Upgrade();
            if (File.Exists(LegacyPath))
            {
                // the field names were already English; only the file name changes. The old file is kept.
                var s = (JsonSerializer.Deserialize<Settings>(File.ReadAllText(LegacyPath), Opt) ?? new()).Upgrade();
                s.Save();
                Store.Log("settings migrated: " + LegacyNames.SettingsFile + " -> settings.json");
                return s;
            }
        }
        catch (Exception e) { Store.Log("settings: " + e.Message); }
        return new();
    }

    /// <summary>Old Defter ids → English ids.</summary>
    Settings Upgrade()
    {
        if (!MapDefault003) { ShowMap = true; MapDefault003 = true; }
        if (BackupAuto is "daily" or "close") { BackupAuto = BackupPolicy.Regular; BackupIntervalMinutes = 10; }
        if (BackupAuto != BackupPolicy.Off) BackupAuto = BackupPolicy.Regular;
        if (!BackupPolicy.Intervals.Contains(BackupIntervalMinutes)) BackupIntervalMinutes = 10;
        Theme = LegacyNames.Theme(Theme);
        NewPageBg = LegacyNames.Backdrop(NewPageBg);
        return this;
    }

    public void Save()
    {
        if (ReadOnly) return;
        try
        {
            Directory.CreateDirectory(Store.AppDataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Opt));
        }
        catch (Exception e) { Store.Log("could not write settings: " + e.Message); }
    }
}
