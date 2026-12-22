using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using Creaps.Updates;

namespace Scrapbook.Core;

/// <summary>
/// Updates from the same GitHub releases as the Windows app (Scrapbook-&lt;version&gt;-Mac-&lt;arch&gt;.zip + .sha256). A release that has
/// no Mac file yet is simply not offered. The new version is checked with SHA-256, swapped in after Scrapbook has closed, and opened again.
/// </summary>
public static class MacUpdate
{
    const string Repo = "onuravci-github/Scrapbook";
    static readonly string Agent = "Creaps-" + AppPaths.Name + "/" + Version;

    public static string Version => typeof(MacUpdate).Assembly.GetName().Version.ToString(3);
    static string Arch => RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64";

    /// <summary>Quits the app (saving everything); set by the app, called on the thread that awaits <see cref="Install"/>.</summary>
    public static Action Quit { get; set; }

    /// <summary>"/Applications/Scrapbook.app", or null when not running from an installed app package.</summary>
    static string Bundle => LoginItem.Installed ? LoginItem.Bundle : null;

    /// <summary>True for an installed copy; the update button and setting are shown only then.</summary>
    public static bool CanUpdate => Bundle != null;

    /// <summary>Asks GitHub for the latest release. Never throws; the result's Status says how it went.</summary>
    public static Task<UpdateInfo> Check() => Check(Version, Arch);

    internal static async Task<UpdateInfo> Check(string current, string arch)
    {
        static UpdateInfo Say(UpdateStatus s, string message) => new() { Status = s, Message = message };
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd(Agent);
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await http.GetAsync($"{UpdateCheck.ApiBase.TrimEnd('/')}/repos/{Repo}/releases/latest");
            if (resp.StatusCode == HttpStatusCode.NotFound) return Say(UpdateStatus.NotFound, "404: no release.");
            if (resp.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests) return Say(UpdateStatus.RateLimited, (int)resp.StatusCode + ": GitHub rate limit.");
            if (!resp.IsSuccessStatusCode) return Say(UpdateStatus.Failed, "HTTP " + (int)resp.StatusCode + ".");

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var rel = doc.RootElement;
            var info = new UpdateInfo { Version = rel.GetProperty("tag_name").GetString().TrimStart('v'), Title = rel.TryGetProperty("name", out var n) ? n.GetString() : null };
            if (UpdateCheck.CompareVersions(info.Version, current) <= 0) return Say(UpdateStatus.UpToDate, "Latest release " + info.Version + " is not newer than " + current + ".");
            info.SetupName = $"{AppPaths.Name}-{info.Version}-Mac-{arch}.zip";
            foreach (var a in rel.GetProperty("assets").EnumerateArray())
            {
                var name = a.GetProperty("name").GetString();
                if (name == info.SetupName) { info.SetupUrl = a.GetProperty("browser_download_url").GetString(); info.SetupSize = a.GetProperty("size").GetInt64(); }
                else if (name == info.SetupName + ".sha256") info.ShaUrl = a.GetProperty("browser_download_url").GetString();
            }
            if (info.SetupUrl == null || info.ShaUrl == null) return Say(UpdateStatus.UpToDate, "Release " + info.Version + " has no Mac version (yet).");
            if (!UpdateCheck.BelongsToRepo(info.SetupUrl, Repo) || !UpdateCheck.BelongsToRepo(info.ShaUrl, Repo)) return Say(UpdateStatus.Failed, "Asset URL is not a release download of " + Repo + ".");
            var body = (rel.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "").Replace("\r\n", "\n");
            int i = body.IndexOf("## Türkçe", StringComparison.Ordinal);
            info.NotesEnglish = (i < 0 ? body : body[..i]).Trim();
            info.NotesTurkish = i < 0 ? null : body[(i + 9)..].Trim();
            info.Status = UpdateStatus.Available;
            info.Message = "Release " + info.Version + " found.";
            return info;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return Say(UpdateStatus.Offline, e.Message); }
        catch (Exception e) { return Say(UpdateStatus.Failed, e.Message); }
    }

    /// <summary>The release page, for when the app can't be replaced from inside.</summary>
    public const string Page = "https://github.com/" + Repo + "/releases/latest";

    static string PendingFile => Path.Combine(AppPaths.Data, "update-pending.txt");
    /// <summary>What the helper had to say the last time.</summary>
    static string HelperLog => Path.Combine(AppPaths.Logs, "update.log");

    /// <summary>
    /// Downloads and checks the new version, then quits the app through <see cref="Quit"/>; a small helper swaps the app and
    /// opens it again. Throws (and changes nothing) when something is wrong; UnauthorizedAccessException, before anything is
    /// downloaded, when this user may not replace the app (a standard account and an app an administrator installed).
    /// </summary>
    public static async Task Install(UpdateInfo info)
    {
        var bundle = Bundle ?? throw new InvalidOperationException("not an installed app");
        if (!Native.CanWrite(bundle) || !Native.CanWrite(Path.GetDirectoryName(bundle))) throw new UnauthorizedAccessException("no right to replace " + bundle);
        var dir = Directory.CreateTempSubdirectory("scrapbook-update-").FullName;
        try
        {
            var fresh = await Fetch(info, dir);
            Directory.CreateDirectory(AppPaths.Logs);
            File.WriteAllText(PendingFile, info.Version);
            Swap(Environment.ProcessId, bundle, fresh, dir, HelperLog, reopen: true);
        }
        catch { try { File.Delete(PendingFile); Directory.Delete(dir, true); } catch { } throw; }
        Quit?.Invoke();
    }

    /// <summary>At the start: the version that should have been installed before it but wasn't (told once), otherwise null.</summary>
    public static string FailedVersion()
    {
        try
        {
            if (!File.Exists(PendingFile)) return null;
            var want = File.ReadAllText(PendingFile).Trim(); File.Delete(PendingFile);
            if (UpdateCheck.CompareVersions(Version, want) >= 0) { Store.Log("updated to " + Version); return null; }
            Store.Log("update to " + want + " did not work: " + (File.Exists(HelperLog) ? File.ReadAllText(HelperLog).Trim() : "no helper log"));
            return want;
        }
        catch (Exception e) { Store.Log("update result: " + e.Message); return null; }
    }

    /// <summary>Downloads, verifies and unpacks; returns the path of the new Scrapbook.app.</summary>
    internal static async Task<string> Fetch(UpdateInfo info, string dir)
    {
        string zip = Path.Combine(dir, info.SetupName), sha = zip + ".sha256";
        await Task.Run(() =>
        {
            UpdateCheck.Download(info.ShaUrl, sha, Agent, null, null);
            UpdateCheck.Download(info.SetupUrl, zip, Agent, null, null);
        });
        var want = UpdateCheck.ExpectedHash(File.ReadAllText(sha), info.SetupName);
        if (want == null || want != UpdateCheck.HexSha256(zip)) throw new InvalidDataException("SHA-256 mismatch");
        var (exit, output) = await Task.Run(() => Native.Tool("/usr/bin/ditto", Timeout.Infinite, "-x", "-k", zip, dir));
        var fresh = Path.Combine(dir, AppPaths.Name + ".app");
        if (exit != 0 || !File.Exists(Path.Combine(fresh, "Contents", "MacOS", AppPaths.Name))) throw new InvalidDataException("bad update package: " + output);
        return fresh;
    }

    // $1 the app's process, $2 the installed app, $3 the new app, $4 the download folder, $5 the log, $6 open afterwards?
    // Paths are arguments, never part of this text. The copy is made next to the old version first, so the change itself is two
    // renames; if anything fails, the old version stays or comes back.
    const string Helper = """
        (: >"$5") 2>/dev/null && exec >"$5" 2>&1
        n=0
        while kill -0 "$1" 2>/dev/null; do
          n=$((n+1)); if [ $n -gt 600 ]; then echo "the app did not close"; rm -rf "$4"; exit 1; fi
          sleep 0.2
        done
        rm -rf "$2.new" "$2.old"
        if [ -e "$2.new" ] || [ -e "$2.old" ]; then echo "files of an earlier update are in the way"
        elif /usr/bin/ditto "$3" "$2.new" && mv "$2" "$2.old"; then
          if mv "$2.new" "$2"; then rm -rf "$2.old"; else mv "$2.old" "$2"; fi
        fi
        rm -rf "$2.new" "$4"
        [ "$6" = 1 ] && { /usr/bin/open "$2" || { sleep 2; /usr/bin/open "$2"; }; }
        """;

    /// <summary>Starts the helper that waits until the process has ended, puts the new app in place, opens it and cleans up.</summary>
    internal static void Swap(int pid, string bundle, string fresh, string dir, string log, bool reopen) =>
        Native.SpawnDetached("/bin/sh", "-c", Helper.Replace("\r", ""), "scrapbook-update", pid.ToString(), bundle, fresh, dir, log, reopen ? "1" : "0");
}
