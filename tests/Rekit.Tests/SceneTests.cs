using Rekit.Engine.Bundle;
using Rekit.Engine.Restore;
using Rekit.Scene;

namespace Rekit.Tests;

public class SceneTests
{
    private static readonly string[] Apps = ["Steam", "Bitwarden", "Firefox", "Discord", "VLC", "7-Zip", "Spotify", "OBS Studio", "Notepad++", "NVIDIA App", "Playnite", "WinMerge"];

    private static List<SceneItem> Restore() =>
    [
        SceneMap.ForStep("preflight", "Check admin rights, network and winget", Phases.Preflight),
        .. Apps.Select(a => SceneMap.ForStep("winget:" + a, "Install " + a, Phases.Apps)),
        SceneMap.ForStep("winget:9NBLGGH4NNS1", "Install Store thing", Phases.Apps),
        SceneMap.ForStep("portable:x", "Put back CPU-Z", Phases.Portable),
        SceneMap.ForStep("userdata:Documents", "Copy back Documents", Phases.UserFolders),
        SceneMap.ForStep("userdata:Pictures", "Copy back Pictures", Phases.UserFolders),
        SceneMap.ForStep("config:obs", "Restore OBS settings", Phases.Configs),
        SceneMap.ForStep("settings", "Apply Windows settings", Phases.Settings),
    ];

    private static SceneModel Model(Stage s, double w = 1200, double h = 560)
    {
        var m = new SceneModel();
        m.Resize(w, h);
        m.GoTo(s);
        m.SetItems(Restore(), _ => s == Stage.Review ? Spot.Desk : Spot.OnDrive);
        return m;
    }

    private static void Run(SceneModel m, double seconds)
    {
        for (var t = 0.0; t < seconds; t += 1 / 30.0) m.Tick(1 / 30.0);
    }

    private static SvgCanvas Draw(SceneModel m, string? name = null, int w = 1200, int h = 560)
    {
        var c = new SvgCanvas();
        ScenePainter.Background(c, m);
        Assert.Equal(0, c.Depth);
        ScenePainter.Frame(c, m);
        Assert.Equal(0, c.Depth);
        // Set REKIT_SCENE_OUT to a folder to look at the pictures.
        if (name is not null && Environment.GetEnvironmentVariable("REKIT_SCENE_OUT") is { Length: > 0 } dir) File.WriteAllText(Path.Combine(dir, name + ".svg"), c.Save(w, h));
        return c;
    }

    [Fact]
    public void A_module_never_arrives_before_the_real_step_has_finished()
    {
        var m = Model(Stage.Restoring);
        m.Begin("winget:Steam");
        Run(m, 60);
        Assert.Equal(Spot.Held, m.Find("winget:Steam")!.Spot);
        m.Finish("winget:Steam", Result.Placed);
        Run(m, 1);
        Assert.Equal(Spot.InPc, m.Find("winget:Steam")!.Spot);
    }

    [Theory]
    [InlineData(Result.Placed, Spot.InPc)]
    [InlineData(Result.Failed, Spot.Failed)]
    [InlineData(Result.YourJob, Spot.YourJob)]
    [InlineData(Result.Waiting, Spot.Waiting)]
    public void A_finished_step_ends_up_where_its_result_says(Result r, Spot expected)
    {
        var m = Model(Stage.Restoring);
        m.Begin("settings");
        m.Finish("settings", r);
        Run(m, 20);
        Assert.Equal(expected, m.Find("settings")!.Spot);
        Assert.Empty(m.Jobs);
    }

    [Fact]
    public void Two_hundred_quick_steps_never_leave_the_picture_far_behind()
    {
        var m = new SceneModel();
        m.Resize(1200, 560);
        m.GoTo(Stage.Restoring);
        m.SetItems(Enumerable.Range(0, 200).Select(i => SceneMap.ForStep("winget:a" + i, "Install App " + i, Phases.Apps)), _ => Spot.OnDrive);
        Assert.Equal(SceneModel.MaxModules, m.Items.Count);
        Assert.Equal(80, m.NotShown);
        for (var i = 0; i < 200; i++)
        {
            m.Begin("winget:a" + i);
            m.Finish("winget:a" + i, Result.Placed);
            m.Tick(.033);
            Assert.True(m.Jobs.Count <= 4, $"{m.Jobs.Count} teams out");
        }
        Run(m, 20);
        Assert.All(m.Items, i => Assert.Equal(Spot.InPc, i.Spot));
        Draw(m, "many");
    }

    [Fact]
    public void A_retry_brings_a_failed_module_back_from_the_desk()
    {
        var m = Model(Stage.Restoring);
        m.Finish("winget:VLC", Result.Failed);
        Run(m, 2);
        m.Begin("winget:VLC");
        Run(m, 3);
        m.Finish("winget:VLC", Result.Placed);
        Run(m, 15);
        Assert.Equal(Spot.InPc, m.Find("winget:VLC")!.Spot);
    }

    [Fact]
    public void Stopping_puts_the_module_back_on_the_drive()
    {
        var m = Model(Stage.Restoring);
        m.Begin("winget:Steam");
        Run(m, 1);
        m.Cancel("winget:Steam");
        Assert.Equal(Spot.OnDrive, m.Find("winget:Steam")!.Spot);
        Assert.Empty(m.Jobs);
    }

    [Fact]
    public void Without_animation_everything_goes_straight_to_its_place()
    {
        var m = Model(Stage.Restoring);
        m.Still = true;
        m.Begin("winget:Steam");
        Assert.Equal(Spot.OnDrive, m.Find("winget:Steam")!.Spot);
        m.Finish("winget:Steam", Result.Placed);
        Assert.Equal(Spot.InPc, m.Find("winget:Steam")!.Spot);
        Draw(m);
    }

    [Fact]
    public void Packing_goes_to_the_drive_and_unticked_modules_stay()
    {
        var m = Model(Stage.Review);
        m.Find("winget:VLC")!.On = false;
        m.GoTo(Stage.Packing);
        m.Begin("winget:Steam");
        Run(m, 2);
        m.Finish("winget:Steam", Result.Placed);
        Run(m, 20);
        Assert.Equal(Spot.OnDrive, m.Find("winget:Steam")!.Spot);
        Assert.Equal(Spot.Desk, m.Find("winget:VLC")!.Spot);
    }

    [Fact]
    public void Resizing_in_the_middle_of_a_job_loses_nothing()
    {
        var m = Model(Stage.Restoring);
        m.Begin("winget:Steam");
        Run(m, 1);
        m.Resize(800, 420);
        m.Finish("winget:Steam", Result.Placed);
        m.Resize(1600, 700);
        Run(m, 2);
        Assert.Equal(Spot.InPc, m.Find("winget:Steam")!.Spot);
    }

    [Fact]
    public void A_module_can_be_found_under_the_pointer()
    {
        var m = Model(Stage.Review);
        var hits = m.Items.Where(i => i.Size > 0).Count(i => m.HitTest(i.X * m.Zoom, (i.Y - i.Size / 2) * m.Zoom) == i);
        Assert.Equal(m.Items.Count(i => i.Size > 0), hits);
        Assert.True(hits > 10);
    }

    [Fact]
    public void Every_build_part_is_known_to_the_scene_or_is_paperwork()
    {
        string[] paperwork = ["Copy Rekit.exe into the bundle", "Identify the Windows disk", "Back up the Firefox profile (encrypted)", "Write the install-first list (priority.json)", "Write autounattend.xml", "List what isn't in the bundle", "Record file hashes for Verify"];
        foreach (var p in BundleBuilder.DefaultParts())
            Assert.True(SceneMap.CrewsFor(p.Name).Length > 0 || paperwork.Contains(p.Name), p.Name);
    }

    [Theory]
    [InlineData(1200, 420)]
    [InlineData(1200, 560)]
    [InlineData(820, 340)]
    [InlineData(1900, 620)]
    [InlineData(700, 900)]
    [InlineData(60, 60)]
    public void Every_stage_draws_at_every_size(int w, int h)
    {
        foreach (var s in Enum.GetValues<Stage>())
            foreach (var night in new[] { false, true })
            {
                var m = Model(s, w, h);
                m.Night = night;
                m.Busy = true;
                m.Begin("winget:Steam");
                m.Begin("userdata:Documents");
                Run(m, 1.5);
                Assert.True(Draw(m).Shapes > 200);
            }
    }

    private static SceneModel Packed(double w = 1200, double h = 560, bool pc = false)
    {
        var m = Model(pc ? Stage.Restoring : Stage.Packing, w, h);
        foreach (var i in m.Items) m.Finish(i.Id, Result.Placed);
        m.GoTo(pc ? Stage.Done : Stage.Packed);
        return m;
    }

    [Theory]
    [InlineData(1200, 560, "slap")]
    [InlineData(1008, 263, "slap-low")]
    [InlineData(1900, 620, "slap-wide")]
    [InlineData(1200, 560, "pc")]
    [InlineData(1008, 263, "pc-low")]
    [InlineData(1900, 620, "pc-wide")]
    public void The_drive_or_the_PC_gets_one_slap_on_the_lid(int w, int h, string name)
    {
        var m = Packed(w, h, name.StartsWith("pc"));
        m.Night = name.EndsWith("low");
        m.Send("She's good to go!");
        var slaps = 0;
        for (var (t, was) = (0.0, false); t < 25; t += 1 / 30.0)
        {
            m.Tick(1 / 30.0);
            if (m.SendOff is { T: > 0 } s)
                foreach (var at in new[] { .9, 1.95, 2.3 })
                    if (s.T >= at && s.T < at + 1 / 30.0) Draw(m, $"{name}-{at}", w, h);
            if (m.Slapped && !was) slaps++;
            was = m.Slapped;
        }
        Assert.Equal(1, slaps);
        Assert.Null(m.SendOff);
    }

    [Fact]
    public void The_slap_waits_until_somebody_is_looking()
    {
        var m = Packed();
        m.Watched = false;
        m.Send("She's good to go!");
        Run(m, 60);
        Assert.False(m.SendOff!.There);
        m.Watched = true;
        for (var t = 0; t < 30 * 20 && !m.Slapped; t++) m.Tick(1 / 30.0);
        Assert.True(m.Slapped);
    }

    [Fact]
    public void No_slap_when_something_failed_or_the_bundle_is_incomplete()
    {
        var m = Packed();
        m.Trouble = true;
        m.Send("no");
        Assert.Null(m.SendOff);
        m = Model(Stage.Packing);
        m.Finish("winget:VLC", Result.Failed);
        m.GoTo(Stage.Packed);
        m.Send("no");
        Assert.Null(m.SendOff);
    }

    [Fact]
    public void Packing_again_ends_the_slap()
    {
        var m = Packed();
        m.Send("She's good to go!");
        while (!m.Slapped) m.Tick(1 / 30.0);
        m.GoTo(Stage.Packing);
        Assert.Null(m.SendOff);
        Draw(m);
    }

    [Fact]
    public void Pictures()
    {
        Pic("1-idle", Stage.Idle, false, _ => { });
        Pic("2-review", Stage.Review, false, m => { m.Find("winget:VLC")!.On = false; m.Hover = m.Find("winget:Discord"); m.Title = "Pick what comes along"; });
        Pic("3-packing", Stage.Packing, true, m =>
        {
            foreach (var i in m.Items.Take(6)) m.Finish(i.Id, Result.Placed);
            m.Begin("userdata:Documents"); m.Begin("winget:Discord"); m.Begin("settings");
            m.Title = "Packing: Copy user folders"; m.Progress = .4;
        });
        Pic("4-restoring", Stage.Restoring, false, m =>
        {
            foreach (var i in m.Items.Take(8)) m.Finish(i.Id, i.Name == "VLC" ? Result.Failed : i.Name == "Discord" ? Result.YourJob : Result.Placed);
            m.Begin("userdata:Documents"); m.Begin("winget:Playnite"); m.PcLabel = "Online"; m.Trouble = true;
            m.Title = "Rebuilding"; m.Progress = .45; foreach (var a in Apps) m.Say("winget install " + a, a != "VLC");
        });
        Pic("5-done", Stage.Done, true, m => { foreach (var i in m.Items) m.Finish(i.Id, Result.Placed); m.Title = "All back in place"; m.Progress = 1; m.PcLabel = "Online"; });

        void Pic(string name, Stage s, bool night, Action<SceneModel> set)
        {
            var m = Model(s);
            m.Night = night;
            m.Busy = s is Stage.Packing or Stage.Restoring;
            set(m);
            Run(m, 3.2);
            Assert.Contains(m.Title, Draw(m, name).Texts);
        }
    }
}
