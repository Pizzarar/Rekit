using System.Security.Cryptography;
using System.Text.Json;
using Rekit.Core.Abstractions;
using Rekit.Core.Manifest;
using Rekit.Core.Secure;
using Rekit.Engine.Browsers;
using Rekit.Engine.Bundle;
using Rekit.Engine.Capture;
using Rekit.Engine.Docs;
using Rekit.Engine.Priority;
using Rekit.Engine.Restore;
using Rekit.Engine.Restore.Steps;
using Rekit.Inventory.Scanners;
using Rekit.Tests.Fakes;

namespace Rekit.Tests;

/// <summary>Tonight's additions: install-first list, encrypted Firefox backup, sign-in order, Steam first run.</summary>
public class M6Tests
{
    // ---------- encrypted stream ----------

    private static byte[] Encrypt(byte[] data, string pw, int chunk = 64)
    {
        var ms = new MemoryStream();
        using (var enc = new EncryptingStream(ms, pw, rounds: 1000, chunkSize: chunk, leaveOpen: true))
        {
            // odd write sizes cross chunk boundaries
            for (var i = 0; i < data.Length; i += 37) enc.Write(data, i, Math.Min(37, data.Length - i));
        }
        return ms.ToArray();
    }

    private static byte[] Decrypt(byte[] file, string pw)
    {
        using var dec = new DecryptingStream(new MemoryStream(file), pw);
        var outp = new MemoryStream();
        dec.CopyTo(outp);
        return outp.ToArray();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(192)]
    [InlineData(1000)]
    public void Encrypted_stream_round_trips_any_length(int length)
    {
        var data = RandomNumberGenerator.GetBytes(length);
        Assert.Equal(data, Decrypt(Encrypt(data, "correct horse"), "correct horse"));
    }

    [Fact]
    public void Wrong_password_is_reported_as_such()
    {
        var file = Encrypt(RandomNumberGenerator.GetBytes(500), "right one");
        Assert.Throws<WrongPasswordException>(() => Decrypt(file, "wrong one"));
    }

    [Fact]
    public void Cut_short_tampered_or_padded_files_are_refused()
    {
        var file = Encrypt(RandomNumberGenerator.GetBytes(300), "pw-12345");
        var cut = file[..^30];
        Assert.Throws<InvalidDataException>(() => Decrypt(cut, "pw-12345"));

        var flipped = (byte[])file.Clone();
        flipped[SecretFormat.HeaderLength + 4 + 64 + 16 + 4 + 3] ^= 1; // a byte inside the second chunk
        Assert.Throws<InvalidDataException>(() => Decrypt(flipped, "pw-12345"));

        var padded = file.Concat(new byte[] { 1, 2, 3 }).ToArray();
        Assert.Throws<InvalidDataException>(() => Decrypt(padded, "pw-12345"));

        // Dropping a whole middle chunk (length + 64 + tag) must fail too.
        var chunk = 4 + 64 + 16;
        var dropped = file[..SecretFormat.HeaderLength].Concat(file[(SecretFormat.HeaderLength + chunk)..]).ToArray();
        Assert.ThrowsAny<CryptographicException>(() => Decrypt(dropped, "pw-12345"));
    }

    [Fact]
    public void Ciphertext_holds_neither_the_data_nor_the_password()
    {
        var secret = System.Text.Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("session-cookie=abc123;", 20)));
        var file = Encrypt(secret, "my-master-pass");
        var text = System.Text.Encoding.Latin1.GetString(file);
        Assert.DoesNotContain("session-cookie", text);
        Assert.DoesNotContain("my-master-pass", text);
        Assert.StartsWith("REKITSEC", text);
    }

    [Fact]
    public void Not_a_rekit_file_is_refused()
    {
        Assert.Throws<InvalidDataException>(() => Decrypt(new byte[100], "x"));
    }

    // ---------- profile archive ----------

    private const string Ff = @"C:\Users\aub\AppData\Roaming\Mozilla\Firefox";
    private const string Prof = Ff + @"\Profiles\abcd1234.default-release";

    private static void FirefoxProfile(TestRestore t, bool installSection = true)
    {
        t.Fs.File(Ff + @"\profiles.ini", "[Profile1]\r\nName=default\r\nIsRelative=1\r\nPath=Profiles/zzzz.default\r\nDefault=1\r\n\r\n"
            + "[Profile0]\r\nName=default-release\r\nIsRelative=1\r\nPath=Profiles/abcd1234.default-release\r\n\r\n[General]\r\nStartWithLastProfile=1\r\nVersion=2\r\n"
            + (installSection ? "\r\n[Install308046B0AF4A39CB]\r\nDefault=Profiles/abcd1234.default-release\r\nLocked=1\r\n" : ""));
        t.Fs.File(Ff + @"\installs.ini", "[308046B0AF4A39CB]\r\nDefault=Profiles/abcd1234.default-release\r\nLocked=1\r\n");
        t.Fs.Dir(Ff + @"\Profiles\zzzz.default");
        t.Fs.File(Prof + @"\cookies.sqlite", "session-cookie=abc123");
        t.Fs.File(Prof + @"\logins.json", "{\"logins\":[]}");
        t.Fs.File(Prof + @"\key4.db", "nss");
        t.Fs.File(Prof + @"\sessionstore-backups\recovery.jsonlz4", "tabs");
        t.Fs.File(Prof + @"\compatibility.ini", "[Compatibility]\r\nLastPlatformDir=C:\\Program Files\\Mozilla Firefox\r\n");
        t.Fs.File(Prof + @"\cache2\entries\X", "cache");
        t.Fs.File(Prof + @"\parent.lock", "");
        t.Fs.File(Prof + @"\storage\default\https+++example.com\ls\data.sqlite", "local storage");
    }

    [Fact]
    public void Firefox_default_profile_comes_from_the_install_section()
    {
        var t = new TestRestore();
        FirefoxProfile(t);
        var p = FirefoxProfiles.Default(t.Fs, t.Sys)!;
        Assert.Equal(Prof, p.Dir);
        Assert.Equal("default-release", p.Name);
    }

    [Fact]
    public void Firefox_default_falls_back_to_Default_1_without_install_sections()
    {
        var t = new TestRestore();
        FirefoxProfile(t, installSection: false);
        Assert.Equal(Ff + @"\Profiles\zzzz.default", FirefoxProfiles.Default(t.Fs, t.Sys)!.Dir);
    }

    [Fact]
    public void Profile_archive_round_trips_and_skips_caches_and_locks()
    {
        var t = new TestRestore();
        FirefoxProfile(t);
        var ms = new MemoryStream();
        var r = ProfileArchive.Write(t.Fs, Prof, ms);
        Assert.Equal(6, r.Files);
        ms.Position = 0;
        var n = ProfileArchive.Extract(t.Fs, ms, @"C:\Restore");
        Assert.Equal(6, n);
        Assert.Equal("session-cookie=abc123", t.Fs.ReadAllText(@"C:\Restore\cookies.sqlite"));
        Assert.True(t.Fs.FileExists(@"C:\Restore\storage\default\https+++example.com\ls\data.sqlite"));
        Assert.False(t.Fs.FileExists(@"C:\Restore\cache2\entries\X"));
        Assert.False(t.Fs.FileExists(@"C:\Restore\parent.lock"));
    }

    [Fact]
    public void Locked_profile_files_are_listed_not_fatal()
    {
        var t = new TestRestore();
        FirefoxProfile(t);
        t.Fs.Locked.Add(Prof + @"\key4.db");
        var r = ProfileArchive.Write(t.Fs, Prof, new MemoryStream());
        Assert.Equal(["key4.db"], r.Unreadable);
        Assert.Equal(5, r.Files);
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("a/../../evil.txt")]
    [InlineData("/etc/passwd")]
    [InlineData("C:/Windows/evil.dll")]
    [InlineData("a/b:c")]
    public void Unsafe_archive_names_are_refused(string name) => Assert.Null(ProfileArchive.SafeRelative(name));

    [Fact]
    public void Safe_archive_names_map_to_windows_paths() => Assert.Equal(@"storage\default\x.sqlite", ProfileArchive.SafeRelative("storage/default/x.sqlite"));

    // ---------- Firefox capture and restore ----------

    private static async Task<TestRestore> CapturedFirefox(string pw = "tonight-pass")
    {
        var t = new TestRestore();
        FirefoxProfile(t);
        var ctx = t.BundleContext(new BundleOptions { FirefoxPassword = pw });
        await new FirefoxPart().RunAsync(ctx, default);
        return t;
    }

    [Fact]
    public async Task Firefox_capture_writes_one_encrypted_file_and_records_it()
    {
        var t = await CapturedFirefox();
        var info = t.Manifest.Bundle!.Firefox!;
        Assert.Equal(@"secure\firefox-profile.rekitsec", info.File);
        Assert.Equal(6, info.Files);
        Assert.Equal("default-release", info.ProfileName);
        var bytes = t.Fs.ReadAllBytes(t.Layout.FirefoxBackup);
        Assert.DoesNotContain("session-cookie", System.Text.Encoding.Latin1.GetString(bytes));
        Assert.False(t.Fs.FileExists(t.Layout.FirefoxBackup + ".partial"));
        // The password never lands in the bundle.
        foreach (var f in t.Fs.AllFiles(TestRestore.Root))
            Assert.DoesNotContain("tonight-pass", System.Text.Encoding.Latin1.GetString(t.Fs.ReadAllBytes(f)));
        Assert.DoesNotContain(t.Log, l => l.Contains("tonight-pass"));
    }

    [Fact]
    public async Task Firefox_capture_refuses_while_firefox_is_open()
    {
        var t = new TestRestore();
        FirefoxProfile(t);
        t.Platform.Running.Add("firefox.exe");
        var ctx = t.BundleContext(new BundleOptions { FirefoxPassword = "pw-123456" });
        await new FirefoxPart().RunAsync(ctx, default);
        Assert.Null(ctx.Info.Firefox);
        Assert.False(t.Fs.FileExists(t.Layout.FirefoxBackup));
        Assert.Contains(ctx.Info.Problems, p => p.Severity == "error" && p.Message.Contains("Close Firefox"));
    }

    [Fact]
    public void Firefox_capture_is_off_without_a_password()
    {
        var t = new TestRestore();
        Assert.False(new FirefoxPart().Enabled(t.BundleContext()));
    }

    /// <summary>The same bundle, "after the reinstall": the old profile is gone, Firefox has made a fresh one.</summary>
    private static void FreshInstall(TestRestore t, bool firefoxRan = true)
    {
        foreach (var f in t.Fs.AllFiles(Ff).ToList()) t.Fs.DeleteFile(f);
        if (firefoxRan)
            t.Fs.File(Ff + @"\profiles.ini", "[Profile0]\r\nName=default-release\r\nIsRelative=1\r\nPath=Profiles/new1.default-release\r\n\r\n[General]\r\nStartWithLastProfile=1\r\nVersion=2\r\n\r\n[InstallABCDEF]\r\nDefault=Profiles/new1.default-release\r\nLocked=1\r\n");
    }

    private static RestoreContext WithPasswords(TestRestore t, params string?[] answers)
    {
        var q = new Queue<string?>(answers);
        var asked = new List<SecretRequest>();
        return new RestoreContext
        {
            Bundle = t.Layout, Manifest = t.Manifest, Fs = t.Fs, Reg = t.Reg, Proc = t.Proc, Sys = t.Sys, Platform = t.Platform, Nvidia = t.Nvidia,
            LogSink = t.Log.Add, Delay = (_, _) => Task.CompletedTask,
            AskSecret = r => q.Count > 0 ? q.Dequeue() : null,
        };
    }

    [Fact]
    public async Task Firefox_restore_unpacks_into_a_new_default_profile()
    {
        var t = await CapturedFirefox();
        FreshInstall(t);
        var o = await new FirefoxRestoreStep().RunAsync(WithPasswords(t, "tonight-pass"), default);
        Assert.Equal(StepStatus.Done, o.Status);
        Assert.Equal("session-cookie=abc123", t.Fs.ReadAllText(Ff + @"\Profiles\rekit.restored\cookies.sqlite"));
        var ini = IniFile.Parse(t.Fs.ReadAllText(Ff + @"\profiles.ini"));
        var mine = ini.Sections.Single(s => s.Get("Path") == FirefoxProfiles.RestoredRelPath);
        Assert.Equal("1", mine.Get("Default"));
        Assert.Equal(FirefoxProfiles.RestoredRelPath, ini.Find("InstallABCDEF")!.Get("Default"));
        Assert.Null(ini.Find("Profile0")!.Get("Default"));
        Assert.True(t.Fs.FileExists(Ff + @"\profiles.ini.rekit-bak"));
        Assert.Equal(StepStatus.Skipped, (await new FirefoxRestoreStep().RunAsync(WithPasswords(t, "tonight-pass"), default)).Status);
    }

    [Fact]
    public async Task Firefox_restore_works_when_firefox_never_ran()
    {
        var t = await CapturedFirefox();
        FreshInstall(t, firefoxRan: false);
        var o = await new FirefoxRestoreStep().RunAsync(WithPasswords(t, "tonight-pass"), default);
        Assert.Equal(StepStatus.Done, o.Status);
        var ini = IniFile.Parse(t.Fs.ReadAllText(Ff + @"\profiles.ini"));
        Assert.Equal("1", ini.Find("General")!.Get("StartWithLastProfile"));
        Assert.Equal("1", ini.Sections.Single(s => s.Get("Name") == FirefoxProfiles.RestoredName).Get("Default"));
    }

    [Fact]
    public async Task Firefox_restore_asks_again_after_a_wrong_password()
    {
        var t = await CapturedFirefox();
        FreshInstall(t);
        var o = await new FirefoxRestoreStep().RunAsync(WithPasswords(t, "nope", "tonight-pass"), default);
        Assert.Equal(StepStatus.Done, o.Status);
    }

    [Fact]
    public async Task Firefox_restore_stops_after_three_wrong_passwords_or_a_cancel()
    {
        var t = await CapturedFirefox();
        FreshInstall(t);
        var o = await new FirefoxRestoreStep().RunAsync(WithPasswords(t, "a", "b", "c", "tonight-pass"), default);
        Assert.Equal(StepStatus.NeedsUser, o.Status);
        Assert.Contains("wrong 3 times", o.Message);
        Assert.False(FirefoxProfiles.IsRegistered(t.Fs.ReadAllText(Ff + @"\profiles.ini")));

        o = await new FirefoxRestoreStep().RunAsync(WithPasswords(t, (string?)null), default);
        Assert.Equal(StepStatus.NeedsUser, o.Status);
        Assert.Contains("No password typed", o.Message);
    }

    [Fact]
    public async Task Firefox_restore_without_a_window_waits_for_the_user()
    {
        var t = await CapturedFirefox();
        FreshInstall(t);
        var o = await new FirefoxRestoreStep().RunAsync(t.Context(), default);
        Assert.Equal(StepStatus.NeedsUser, o.Status);
        Assert.Contains("--firefox-restore", o.Message);
    }

    [Fact]
    public async Task Firefox_restore_runs_last_so_its_password_box_holds_nothing_up()
    {
        var t = await CapturedFirefox();
        t.App("Mozilla.Firefox", "Firefox");
        var steps = t.Engine().Steps;
        Assert.Equal(FirefoxRestoreStep.StepId, steps[^1].Id);
    }

    [Fact]
    public void Config_suggester_never_offers_the_firefox_profile_or_browser_secrets()
    {
        Assert.True(RecipeSuggester.IsExcluded("cookies.sqlite"));
        Assert.True(RecipeSuggester.IsExcluded("logins.json"));
        Assert.True(RecipeSuggester.IsExcluded("key4.db"));
        Assert.True(RecipeSuggester.IsExcluded("SkeletonUILock-9a1b2c"));
        Assert.True(RecipeSuggester.IsExcluded("Login Data"));
    }

    // ---------- install-first list ----------

    [Fact]
    public void Steam_and_Bitwarden_install_first_even_when_the_scan_missed_them()
    {
        var t = new TestRestore();
        t.App("Mozilla.Firefox", "Firefox");
        t.App("Microsoft.VCRedist.2015+.x64", "VC++", category: "runtime");
        var ids = t.Engine().Steps.Select(s => s.Id).ToList();
        Assert.Equal(["preflight", "winget:Valve.Steam", "winget:Bitwarden.Bitwarden", "winget:Microsoft.VCRedist.2015+.x64", "winget:Mozilla.Firefox"], ids);
    }

    [Fact]
    public void A_scanned_app_on_the_list_moves_up_instead_of_installing_twice()
    {
        var t = new TestRestore();
        t.App("Git.Git", "Git");
        t.App("Valve.Steam", "Steam");
        var steps = t.Engine().Steps;
        Assert.Single(steps, s => s.Id == "winget:Valve.Steam");
        Assert.Equal(Phases.Priority, steps.Single(s => s.Id == "winget:Valve.Steam").Phase);
    }

    [Fact]
    public void An_edited_priority_list_sets_the_order()
    {
        var t = new TestRestore();
        t.App("Git.Git", "Git");
        t.Fs.File(t.Layout.Priority, """
            // my order
            { "apps": [ { "id": "Discord.Discord", "name": "Discord" }, { "id": "Git.Git" }, { "id": "valve.steam", "name": "Steam" }, ] }
            """);
        var ids = t.Engine().Steps.Select(s => s.Id).ToList();
        Assert.Equal(["preflight", "winget:Discord.Discord", "winget:Git.Git", "winget:valve.steam"], ids);
    }

    [Fact]
    public void A_broken_priority_list_falls_back_to_the_defaults()
    {
        var t = new TestRestore();
        t.Fs.File(t.Layout.Priority, "{ not json");
        var ids = t.Engine().Steps.Select(s => s.Id).ToList();
        Assert.Equal(["preflight", "winget:Valve.Steam", "winget:Bitwarden.Bitwarden"], ids);
        Assert.Contains(t.Log, l => l.Contains("priority.json couldn't be read"));
    }

    [Fact]
    public async Task Priority_file_is_written_once_and_edits_are_kept()
    {
        var t = new TestRestore();
        var ctx = t.BundleContext();
        await new PriorityPart().RunAsync(ctx, default);
        var apps = PriorityList.Parse(t.Fs.ReadAllText(t.Layout.Priority));
        Assert.Equal(["Valve.Steam", "Bitwarden.Bitwarden"], apps.Select(a => a.Id));
        t.Fs.File(t.Layout.Priority, "{\"apps\":[{\"id\":\"Bitwarden.Bitwarden\"}]}");
        await new PriorityPart().RunAsync(ctx, default);
        Assert.Single(PriorityList.Parse(t.Fs.ReadAllText(t.Layout.Priority)));
        Assert.Equal("priority.json", ctx.Info.PriorityFile);
    }

    // ---------- Steam first run ----------

    private const string SteamDir = @"C:\Program Files (x86)\Steam";

    [Fact]
    public async Task Steam_library_starts_steam_once_then_relinks_with_the_library_own_id()
    {
        var t = new TestRestore();
        t.Fs.File(SteamDir + @"\steam.exe", "exe");
        t.Fs.File(@"D:\SteamLibrary\libraryfolder.vdf", "\"libraryfolder\"\n{\n\t\"contentid\"\t\t\"4242424242\"\n\t\"label\"\t\t\"Games\"\n}\n");
        t.Fs.File(@"D:\SteamLibrary\steamapps\appmanifest_730.acf", "x");
        t.Fs.File(@"D:\SteamLibrary\steamapps\appmanifest_570.acf", "x");
        t.Platform.OnStart = (file, args) =>
        {
            if (file == "explorer.exe" && !t.Fs.FileExists(SteamDir + @"\steamapps\libraryfolders.vdf"))
            {
                t.Platform.Running.Add("steam.exe");
                t.Fs.File(SteamDir + @"\steamapps\libraryfolders.vdf", "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"C:\\\\Program Files (x86)\\\\Steam\"\n\t}\n}\n");
            }
            if (args == "-shutdown") t.Platform.Running.Remove("steam.exe");
        };
        var ctx = new RestoreContext
        {
            Bundle = t.Layout, Manifest = t.Manifest, Fs = t.Fs, Reg = t.Reg, Proc = t.Proc, Sys = t.Sys, Platform = t.Platform, Nvidia = t.Nvidia,
            LogSink = t.Log.Add, Delay = (_, _) => Task.CompletedTask,
        };
        var o = await new SteamLibraryStep(new ManifestLibrary { Launcher = "steam", Path = @"D:\SteamLibrary", GameCount = 2 }).RunAsync(ctx, default);
        Assert.Equal(StepStatus.Done, o.Status);
        Assert.Contains("2 installed game(s)", o.Message);
        var vdf = t.Fs.ReadAllText(SteamDir + @"\steamapps\libraryfolders.vdf");
        Assert.Contains("4242424242", vdf);
        Assert.Contains("\"Games\"", vdf);
        Assert.Contains(t.Platform.StartedWith, s => s.Args == "-shutdown");
        Assert.Equal(2, t.Platform.StartedWith.Count(s => s.File == "explorer.exe")); // opened to set up, and again after
        Assert.DoesNotContain("close steam.exe", t.Platform.Events); // closed cleanly, not forced
    }

    // ---------- sign-in order ----------

    [Fact]
    public void Sign_in_list_goes_bitwarden_browsers_steam_discord_then_launchers()
    {
        var t = new TestRestore();
        t.App("Google.Chrome", "Google Chrome");
        t.App("Discord.Discord", "Discord");
        t.App("EpicGames.EpicGamesLauncher", "Epic Games Launcher");
        t.App("RuneLite.RuneLite", "RuneLite");
        t.Manifest.Libraries.Add(new ManifestLibrary { Launcher = "battlenet", Path = @"D:\Games" });
        var list = SignInList.Build(t.Manifest);
        var order = list.Select(l => l.Split(':')[0]).ToList();
        Assert.Equal(["Bitwarden", "Chrome", "Steam", "Discord", "Epic Games Launcher", "Battle.net", "RuneLite / Jagex Launcher"], order);
        Assert.Contains("extension", list[0]);
    }

    [Fact]
    public async Task Sign_in_list_says_firefox_came_back_when_it_was_backed_up()
    {
        var t = await CapturedFirefox();
        t.App("Mozilla.Firefox", "Mozilla Firefox");
        var list = SignInList.Build(t.Manifest);
        Assert.Contains(list, l => l.StartsWith("Firefox: your profile 'default-release' came back"));
    }

    [Fact]
    public async Task Restore_report_opens_with_the_sign_in_order()
    {
        var t = new TestRestore().NoPriority();
        await t.Engine().RunAsync(new RestoreRunOptions());
        var md = t.Fs.ReadAllText(t.Layout.RestoreReportMd);
        Assert.Contains("Sign back in, in this order", md);
        Assert.True(md.IndexOf("Sign back in", StringComparison.Ordinal) < md.IndexOf("## Pre-flight", StringComparison.Ordinal));
    }

    // ---------- build ----------

    [Fact]
    public async Task Build_warns_when_browsers_are_open()
    {
        var t = new TestRestore();
        t.Platform.Running.Add("firefox.exe");
        t.Platform.Running.Add("chrome.exe");
        var ctx = t.BundleContext();
        await BundleBuilder.BuildAsync(ctx, []);
        Assert.Contains(ctx.Info.Problems, p => p.Message.StartsWith("Firefox, Chrome were open"));
    }

    [Fact]
    public async Task Power_plan_export_retries_through_temp_when_the_bundle_path_fails()
    {
        var t = new TestRestore();
        t.Extra = (f, a) =>
        {
            if (f != "powercfg.exe") return null;
            if (a[0] == "/getactivescheme") return TestRestore.Ok("Power Scheme GUID: 11111111-2222-3333-4444-555555555555  (My Custom Plan 1)");
            if (a[0] == "/export" && a[1].StartsWith(TestRestore.Root)) return new ProcessResult(1, "", "An unexpected error condition has occurred.", false);
            if (a[0] == "/export") { t.Fs.File(a[1], "pow"); return TestRestore.Ok(""); }
            return null;
        };
        var ctx = t.BundleContext();
        await new SettingsPart().RunAsync(ctx, default);
        var cap = JsonSerializer.Deserialize<Rekit.Core.Settings.SettingsCapture>(t.Fs.ReadAllText(t.Layout.SettingsFile), SettingsPart.Json)!;
        Assert.Equal(@"settings\powerplan.pow", cap.Power!.ExportFile);
        Assert.Empty(ctx.Info.Problems);
    }
}
