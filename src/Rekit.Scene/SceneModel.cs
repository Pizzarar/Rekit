namespace Rekit.Scene;

public enum Stage
{
    /// <summary>Capture window, nothing scanned yet.</summary>
    Idle,
    Scanning,
    /// <summary>Scanned: modules lie on the desk, waiting for your choices.</summary>
    Review,
    Packing,
    Packed,
    /// <summary>Restore window, before Start.</summary>
    Ready,
    Restoring,
    /// <summary>Windows is about to restart.</summary>
    Restarting,
    Done,
}

public readonly record struct Rect(double X, double Y, double W, double H)
{
    public double Right => X + W;
    public double Bottom => Y + H;
}

/// <summary>
/// What the crew is doing. It only follows the real work: <see cref="Begin"/> when a step starts and
/// <see cref="Finish"/> when it reports back. A module never reaches its place before its step has finished.
/// </summary>
public sealed class SceneModel
{
    /// <summary>More modules than this can't be told apart, so the rest are only counted.</summary>
    public const int MaxModules = 120;
    private const int MaxTeams = 4;
    internal const double BitScale = 1.1, HeldSize = 38;

    private readonly Random _rnd = new(7);
    private readonly List<SceneItem> _items = new();
    private readonly List<Job> _jobs = new();
    private readonly List<Bit> _bits = new();
    private readonly List<(string Text, bool? Ok)> _log = new();
    internal readonly List<Spark> Sparks = new();

    internal sealed class Spark { public double X, Y, R, Life, Vx, Vy; public Ink Color; }

    public IReadOnlyList<SceneItem> Items => _items;
    public int NotShown { get; private set; }
    public IReadOnlyList<(string Text, bool? Ok)> Log => _log;
    internal IReadOnlyList<Bit> Bits => _bits;
    internal IReadOnlyList<Job> Jobs => _jobs;

    public Stage Stage { get; private set; } = Stage.Idle;
    /// <summary>Work is running right now.</summary>
    public bool Busy { get; set; }
    public bool Night { get; set; }
    /// <summary>No animation: everything goes straight to its place.</summary>
    public bool Still { get; set; }
    public string Title { get; set; } = "";
    /// <summary>0 to 1, or null when there is no honest number.</summary>
    public double? Progress { get; set; }
    /// <summary>Something failed or the bundle is incomplete.</summary>
    public bool Trouble { get; set; }
    /// <summary>Somebody can see the window. The send-off waits for that, because the checklist opens on top of it.</summary>
    public bool Watched { get; set; } = true;
    /// <summary>The clipboard is on the lid right now.</summary>
    public bool Slapped => SendOff is { Down: >= 1 };
    /// <summary>The slap on the packed drive or the finished PC, while it lasts.</summary>
    internal SendOff? SendOff { get; private set; }
    public string PcLabel { get; set; } = "C:  Windows";
    public bool PcLabelBad { get; set; }
    public string DriveLabel { get; set; } = "RekitBundle";
    public double Time { get; private set; }
    public SceneItem? Hover { get; set; }
    /// <summary>Something is still moving, so another frame is worth drawing.</summary>
    public bool Lively => !Still;

    // ---- Layout, in scene units ---------------------------------------------------------------

    public double Width { get; private set; }
    public double Height { get; private set; }
    /// <summary>Pixels per scene unit.</summary>
    public double Zoom { get; private set; } = 1;
    /// <summary>Changes when the static background must be drawn again.</summary>
    public int LayoutVersion { get; private set; }
    internal double U, DeskY;
    internal Rect Pc, Board, Drive, Screen, Mat;
    internal int PcCols = 5, PcRows = 5, DriveCols = 6, DriveRows = 5;
    internal double BoardTop;
    private int _deskCols = 1, _deskRows = 1;

    public void Resize(double pixelWidth, double pixelHeight)
    {
        if (pixelWidth < 50 || pixelHeight < 50 || double.IsNaN(pixelWidth + pixelHeight)) return;
        Zoom = Math.Max(Math.Min(pixelHeight / 480, pixelWidth / 1050), pixelWidth / 1650);
        Width = pixelWidth / Zoom;
        Height = pixelHeight / Zoom;
        U = Math.Clamp(Width / 1150, .7, 1.12);
        DeskY = Math.Max(150, Height - 185);

        var ph = Math.Min(360 * U, DeskY - 30); // leaves headroom for the crew on the roof
        Pc = new Rect(Width * .025, DeskY + 20 - ph, Math.Min(320 * U, ph * 1.12), ph);
        Board = new Rect(Pc.X + 12, Pc.Y + 12, Pc.W - 62 * U, Pc.H - 26);
        BoardTop = Board.H * .2;
        var dh = Math.Min(225 * U, DeskY - 4);
        var dw = Math.Min(270 * U, dh * 1.25);
        Drive = new Rect(Width * .975 - dw, DeskY + 26 - dh, dw, dh);
        double a = Pc.Right + 56 * U, b = Drive.X - 26;
        var sw = Math.Min(Math.Min(b - a, 470), (DeskY - 44) / .56);
        Screen = new Rect((a + b) / 2 - sw / 2, DeskY - sw * .56 - 28, sw, sw * .56);
        Mat = new Rect(Pc.Right + 24, DeskY + 44, Drive.X - 14 - Pc.Right - 24, Height - DeskY - 52);

        FitGrids();
        if (_bits.Count == 0) Hire();
        foreach (var t in _bits)
        {
            if (t.Job is not null) continue;
            t.X = t.Tx = Math.Clamp(t.X, Pc.Right + 20, Drive.X - 8);
            t.Y = t.Ty = Math.Clamp(t.Y, DeskY + 26, Height - 12);
        }
        foreach (var j in _jobs.ToList()) Land(j);
        foreach (var i in _items) { if (i.Fly is { } f) { i.Fly = null; i.Spot = f.Then; } Rest(i); }
        LayoutVersion++;
    }

    private void FitGrids()
    {
        (PcCols, PcRows) = Grid(Math.Max(20, _items.Count), Board.W, Board.H - BoardTop - 36);
        (DriveCols, DriveRows) = Grid(Math.Max(24, _items.Count), Drive.W - 28, Drive.H - 54 * U);
        _deskCols = Math.Max(3, (int)(DeskArea.W / 54));
        _deskRows = 3;
    }

    private Rect DeskArea => new(Pc.Right + 66 * U, DeskY + 84, Drive.X - 30 - Pc.Right - 66 * U, Math.Max(20, Height - DeskY - 104));

    /// <summary>Fewest squeezed square cells that hold n modules in a w x h box.</summary>
    internal static (int Cols, int Rows) Grid(int n, double w, double h)
    {
        int bestC = 1, bestR = n;
        double best = 0;
        for (var c = 1; c <= n; c++)
        {
            var r = (n + c - 1) / c;
            var s = Math.Min(w / c, h / r);
            if (s > best + 1e-9) (best, bestC, bestR) = (s, c, r);
        }
        return (bestC, bestR);
    }

    internal (double X, double Y, double Size) PcSlot(int i)
    {
        double cw = Board.W / PcCols, ch = (Board.H - BoardTop - 36) / PcRows;
        return (Board.X + cw * (i % PcCols + .5), Board.Y + BoardTop + ch * (i / PcCols + 1), Math.Min(cw, ch) * .88);
    }

    internal (double X, double Y, double Size) DriveSlot(int i)
    {
        double cw = (Drive.W - 28) / DriveCols, ch = (Drive.H - 54 * U) / DriveRows;
        return (Drive.X + 14 + cw * (i % DriveCols + .5), Drive.Y + 12 + ch * (i / DriveCols + 1) - ch * .06, Math.Min(cw, ch) * .86);
    }

    /// <summary>How many modules fit on the desk at once.</summary>
    public int DeskRoom => _deskCols * _deskRows;

    /// <summary>The module's place on the desk, or null when the desk is full. It keeps the place until it leaves.</summary>
    private (double X, double Y)? DeskSpot(SceneItem item)
    {
        if (item.DeskSlot < 0 || item.DeskSlot >= DeskRoom)
        {
            var taken = _items.Where(i => i != item && i.DeskSlot >= 0).Select(i => i.DeskSlot).ToHashSet();
            var free = 0;
            while (taken.Contains(free)) free++;
            item.DeskSlot = free < DeskRoom ? free : -1;
        }
        if (item.DeskSlot < 0) return null;
        var a = DeskArea;
        return (a.X + (item.DeskSlot % _deskCols + .5) * a.W / _deskCols, a.Y + (item.DeskSlot / _deskCols) * a.H / Math.Max(1, _deskRows - 1));
    }

    internal static bool OnDesk(Spot s) => s is Spot.Desk or Spot.Failed or Spot.YourJob or Spot.Waiting;

    private void Rest(SceneItem i)
    {
        if (!OnDesk(i.Spot)) i.DeskSlot = -1;
        if (i.Spot == Spot.InPc) (i.X, i.Y, i.Size) = PcSlot(i.Index);
        else if (i.Spot == Spot.OnDrive) (i.X, i.Y, i.Size) = DriveSlot(i.Index);
        else if (OnDesk(i.Spot))
        {
            var p = DeskSpot(i);
            (i.X, i.Y, i.Size) = p is { } q ? (q.X, q.Y, HeldSize) : (0, 0, 0);
        }
    }

    // ---- What the windows call ----------------------------------------------------------------

    public void SetItems(IEnumerable<SceneItem> items, Func<SceneItem, Spot> where)
    {
        DropJobs();
        _items.Clear();
        NotShown = 0;
        foreach (var i in items)
        {
            if (_items.Count == MaxModules) { NotShown++; continue; }
            i.Index = _items.Count;
            i.Spot = where(i);
            i.DeskSlot = -1;
            _items.Add(i);
        }
        if (Width > 0) { FitGrids(); foreach (var i in _items) Rest(i); }
    }

    public SceneItem? Find(string id) => _items.FirstOrDefault(i => i.Id == id);

    public void Say(string text, bool? ok = null)
    {
        _log.Add((text, ok));
        if (_log.Count > 40) _log.RemoveAt(0);
    }

    public void ClearLog() => _log.Clear();

    public void GoTo(Stage s)
    {
        if (s == Stage) return;
        Stage = s;
        SendOff = null;
        if (s is Stage.Restarting or Stage.Done or Stage.Packed or Stage.Idle or Stage.Scanning) foreach (var j in _jobs.ToList()) Land(j);
    }

    /// <summary>Everything is on the drive, or back in the PC: the site manager gives it a slap and says these words. Not if anything failed.</summary>
    public void Send(string words)
    {
        if ((Stage is Stage.Packed or Stage.Done) && !Trouble && !Still && _items.All(i => i.Spot != Spot.Failed && i.Fly?.Then != Spot.Failed)) SendOff = new SendOff(words, Stage == Stage.Done);
    }

    /// <summary>The scan is in: every module hops out of the PC onto the desk.</summary>
    public void Unpack()
    {
        foreach (var i in _items) Hop(i, Spot.Desk, i.Index * .03);
    }

    /// <summary>The real step has started: a team fetches the module and brings it to the door.</summary>
    public void Begin(string id)
    {
        if (Find(id) is not { } i || i.Job is not null || i.Spot == (Packing ? Spot.OnDrive : Spot.InPc)) return;
        if (i.Fly is { } f) { i.Fly = null; i.Spot = f.Then; Rest(i); }
        if (Still || Width <= 0) return;
        var from = i.Spot == Spot.OnDrive ? DriveDoor : i.Size > 0 ? (i.X, i.Y) : ((Pc.Right + Drive.X) / 2, DeskY + 90);
        var j = new Job { Item = i, X = from.Item1, Y = from.Item2 };
        while (_jobs.Any(x => x.Lane == j.Lane)) j.Lane++;
        i.Job = j;
        _jobs.Add(j);
        // Never let the picture lag behind the work: the oldest finished team drops its load at once.
        while (_jobs.Count > MaxTeams && _jobs.FirstOrDefault(x => x.Result is not null) is { } old) Land(old);
        Staff(j);
    }

    /// <summary>The real step has reported back.</summary>
    public void Finish(string id, Result result)
    {
        if (Find(id) is not { } i) return;
        if (i.Job is { } j)
        {
            j.Result = result;
            if (j.Arrived || j.Team.Count == 0) Land(j);
            return;
        }
        Hop(i, Target(result), 0);
    }

    /// <summary>The step was stopped: the module goes back where it came from.</summary>
    public void Cancel(string id)
    {
        if (Find(id)?.Job is not { } j) return;
        Free(j);
        j.Item.Spot = Packing ? Spot.Desk : Spot.OnDrive;
        Rest(j.Item);
    }

    /// <summary>
    /// Puts a module where the saved state says it is, for example after a run ended or was stopped. A team that is
    /// already bringing it there finishes its walk.
    /// </summary>
    public void Settle(string id, Spot spot)
    {
        if (Find(id) is not { } i) return;
        if (i.Job is { Result: null } j) Free(j);
        else if (i.Job is not null) return;
        if (i.Fly is { } f && f.Then == spot) return;
        if (i.Spot == Spot.Held) i.Spot = Spot.Air;
        Hop(i, spot, 0);
    }

    /// <summary>What a click or the pointer is over, in pixels.</summary>
    public SceneItem? HitTest(double px, double py)
    {
        double x = px / Zoom, y = py / Zoom;
        return _items.LastOrDefault(i => i.Spot is not (Spot.Held or Spot.Air or Spot.Gone) && i.Size > 0 &&
                                         Math.Abs(i.X - x) < i.Size * .5 && y < i.Y + 2 && y > i.Y - i.Size);
    }

    /// <summary>A worker under the pointer answers.</summary>
    public bool Poke(double px, double py)
    {
        double x = px / Zoom, y = py / Zoom;
        var b = _bits.FirstOrDefault(b => Math.Abs(b.X - x) < 12 && y < b.Y + 3 && y > b.Y - 34);
        if (b is null) return false;
        b.Hello = 1.6;
        return true;
    }

    // ---- The work -----------------------------------------------------------------------------

    private bool Packing => Stage is Stage.Packing or Stage.Review or Stage.Packed;
    private Spot Target(Result r) => r switch
    {
        Result.Failed => Spot.Failed,
        Result.YourJob => Packing ? Spot.OnDrive : Spot.YourJob,
        Result.Waiting => Spot.Waiting,
        _ => Packing ? Spot.OnDrive : Spot.InPc,
    };

    internal (double X, double Y) PcDoor => (Pc.Right + 82 * U, DeskY + 52);
    internal (double X, double Y) DriveDoor => (Drive.X - 34, DeskY + 60);

    private static readonly (Crew Crew, int N)[] Roster =
        [(Crew.Drivers, 4), (Crew.App, 12), (Crew.Store, 4), (Crew.Folder, 8), (Crew.Portable, 4), (Crew.Settings, 8), (Crew.You, 1)];

    private void Hire()
    {
        var n = 0;
        foreach (var (crew, count) in Roster)
            for (var k = 0; k < count; k++)
            {
                var b = new Bit { N = n++, Crew = crew, Rest = _rnd.NextDouble() * 3 };
                (b.X, b.Y) = Wander();
                (b.Tx, b.Ty) = (b.X, b.Y);
                _bits.Add(b);
            }
    }

    private (double, double) Wander() =>
        (Pc.Right + 30 + _rnd.NextDouble() * Math.Max(10, Drive.X - Pc.Right - 40), DeskY + 34 + _rnd.NextDouble() * Math.Max(4, Height - DeskY - 52));

    private void Staff(Job j)
    {
        var need = j.Item.Crew == Crew.Folder ? 8 : j.Item.Crew == Crew.You ? 1 : 4;
        var free = _bits.Where(b => b.Crew == j.Item.Crew && b.Job is null)
            .OrderBy(b => Math.Pow(b.X - j.X, 2) + Math.Pow(b.Y - j.Y, 2)).Take(need).ToList();
        if (free.Count < need) return;
        var per = Math.Max(1, need / 2);
        for (var k = 0; k < free.Count; k++)
        {
            var b = free[k];
            b.Job = j;
            b.Hello = 0;
            b.Ox = (k % per - (per - 1) / 2.0) * (need > 4 ? 17 : 21);
            b.Oy = need > 1 && k >= per ? -9 : 0;
        }
        j.Team = free;
    }

    private void Free(Job j)
    {
        foreach (var b in j.Team)
        {
            b.Job = null;
            b.Rest = .5;
            (b.Tx, b.Ty) = Wander();
        }
        j.Team.Clear();
        j.Item.Job = null;
        _jobs.Remove(j);
    }

    private void DropJobs()
    {
        foreach (var j in _jobs.ToList()) Free(j);
    }

    /// <summary>Ends a job now. Without a result (the window moved on) the module goes back to rest.</summary>
    private void Land(Job j)
    {
        var i = j.Item;
        var r = j.Result;
        var lift = j.Carrying;
        Free(j);
        if (lift) (i.X, i.Y, i.Size) = (j.X, j.Y - Crews.Height(i.Crew) * BitScale, HeldSize);
        if (r is { } done) { if (i.Spot == Spot.Held) i.Spot = Spot.Air; Hop(i, Target(done), 0); }
        else { i.Spot = Packing ? Spot.Desk : Spot.OnDrive; Rest(i); }
    }

    private void Hop(SceneItem i, Spot to, double delay)
    {
        if (i.Spot == to && i.Fly is null) return;
        double x = i.X, y = i.Y, s = i.Size;
        i.Spot = to;
        i.Fly = null;
        if (Width <= 0) return;
        Rest(i);
        if (Still || i.Size <= 0) return;
        if (s <= 0) (x, y, s) = (i.X, i.Y - 60, i.Size);
        i.Fly = new Flight(x, y, s, i.X, i.Y, i.Size, to, .55) { T = -delay };
        (i.X, i.Y, i.Size) = (x, y, s);
        i.Spot = Spot.Air;
    }

    private bool Walk(Bit b, double dt, double speed)
    {
        double dx = b.Tx - b.X, dy = b.Ty - b.Y, d = Math.Sqrt(dx * dx + dy * dy), m = speed * dt;
        if (d <= m) { b.X = b.Tx; b.Y = b.Ty; b.Moving = false; return true; }
        b.X += dx / d * m;
        b.Y += dy / d * m;
        b.Moving = true;
        b.Phase += m * .13;
        if (Math.Abs(dx) > 1) b.Facing = dx > 0 ? 1 : -1;
        return false;
    }

    private void Puff(double x, double y, Ink color, int n = 4)
    {
        for (var k = 0; k < n && Sparks.Count < 80; k++)
            Sparks.Add(new Spark { X = x, Y = y - 4, R = 1 + _rnd.NextDouble() * 1.5, Life = .25 + _rnd.NextDouble() * .3, Vx = (_rnd.NextDouble() - .5) * 150, Vy = -50 - _rnd.NextDouble() * 80, Color = color });
    }

    /// <summary>Moves everything on by dt seconds.</summary>
    public void Tick(double dt)
    {
        if (Width <= 0 || Still || !(dt > 0)) return;
        dt = Math.Min(dt, .1);
        Time += dt;

        foreach (var i in _items)
        {
            if (i.Fly is not { } f) continue;
            f.T += dt;
            var k = Math.Clamp(f.T / f.Seconds, 0, 1);
            i.X = f.X0 + (f.X1 - f.X0) * k;
            i.Y = f.Y0 + (f.Y1 - f.Y0) * k - Math.Sin(k * Math.PI) * 60;
            i.Size = f.S0 + (f.S1 - f.S0) * k;
            if (k < 1) continue;
            i.Fly = null;
            i.Spot = f.Then;
            Rest(i);
            if (Stage is not Stage.Review) Puff(i.X, i.Y, f.Then == Spot.Failed ? "#d62f1f" : "#ffb27a");
        }

        foreach (var j in _jobs.ToList()) Work(j, dt);

        if (SendOff is { } bye) Slap(bye, dt);

        if (Stage != Stage.Restarting)
            foreach (var b in _bits)
            {
                b.Hello = Math.Max(0, b.Hello - dt);
                if (SendOff is { Seen: > LookFor } && b.Crew == Crew.You) continue;
                if (b.Job is not null || !Walk(b, dt, 52)) continue;
                if ((b.Rest -= dt) > 0) continue;
                b.Rest = 1.5 + _rnd.NextDouble() * 4;
                b.Tx = Math.Clamp(b.X + (_rnd.NextDouble() - .5) * 240, Pc.Right + 20, Drive.X - 8);
                // Stay behind the modules while you are choosing, so they are easy to read and click.
                b.Ty = Stage == Stage.Review ? DeskY + 28 + _rnd.NextDouble() * 16 : DeskY + 34 + _rnd.NextDouble() * Math.Max(4, Height - DeskY - 52);
            }

        for (var k = Sparks.Count - 1; k >= 0; k--)
        {
            var p = Sparks[k];
            p.Life -= dt;
            p.X += p.Vx * dt;
            p.Vy += 420 * dt;
            p.Y += p.Vy * dt;
            if (p.Life <= 0) Sparks.RemoveAt(k);
        }
    }

    /// <summary>Long enough for the checklist to have opened if it is going to cover the window.</summary>
    private const double LookFor = 2;

    /// <summary>What gets the slap, its edge next to the site manager, and which way that is.</summary>
    internal (Rect Box, double Edge, int Side) Lid(SendOff s) => s.Pc ? (Pc, Pc.Right, -1) : (Drive, Drive.X, 1);

    private void Slap(SendOff s, double dt)
    {
        var b = _bits.First(b => b.Crew == Crew.You);
        if (s.Seen <= LookFor)
        {
            s.Seen = Watched ? s.Seen + dt : 0;
            return;
        }
        var (lid, edge, side) = Lid(s);
        (b.Tx, b.Ty) = (edge - side * 24, DeskY + 48);
        foreach (var o in _bits)
            if (o != b && Math.Abs(o.Tx - b.Tx) < 34) (o.Tx, o.Rest) = (b.Tx - side * (60 + o.N * 3), 2); // makes room
        if (!s.There)
        {
            if (!Walk(b, dt, 150)) return;
            s.T = 0;
        }
        (b.X, b.Y, b.Facing, b.Moving) = (b.Tx, b.Ty, side, false); // stays put when the window is resized
        var before = s.T;
        s.T += dt;
        if (before < SendOff.Hit && s.T >= SendOff.Hit)
        {
            Puff(edge + side * 24, lid.Y + 4, "#d9d2c2", 14);
            foreach (var o in _bits) if (o != b) o.Hello = 1.2; // the crew tips its hats
        }
        if (!s.Over) return;
        SendOff = null;
        b.Rest = 1;
    }

    private void Work(Job j, double dt)
    {
        if (j.Team.Count == 0)
        {
            Staff(j);
            if (j.Team.Count == 0) return; // everyone in this crew is busy
        }
        if (!j.Carrying)
        {
            var ready = true;
            foreach (var b in j.Team)
            {
                (b.Tx, b.Ty) = (j.X + b.Ox, j.Y + b.Oy);
                ready &= Walk(b, dt, 170);
            }
            if (!ready) return;
            j.Carrying = true;
            j.Item.Spot = Spot.Held;
            Puff(j.X, j.Y, "#ffb27a", 3);
            return;
        }
        var (tx, ty) = Packing ? DriveDoor : PcDoor;
        tx += (Packing ? -1 : 1) * 62 * Math.Min(j.Lane, MaxTeams); // teams wait side by side
        double dx = tx - j.X, dy = ty - j.Y, d = Math.Sqrt(dx * dx + dy * dy), m = 105 * dt;
        if (d > m)
        {
            j.X += dx / d * m;
            j.Y += dy / d * m;
            foreach (var b in j.Team)
            {
                (b.X, b.Y) = (j.X + b.Ox, j.Y + b.Oy);
                b.Moving = true;
                b.Phase += dt * 12;
                b.Facing = dx > 0 ? 1 : -1;
            }
            return;
        }
        if (!j.Arrived)
        {
            j.Arrived = true;
            foreach (var b in j.Team) b.Moving = false;
        }
        if (j.Result is not null) Land(j);
    }
}
