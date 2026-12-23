namespace SmartSidebar;

public readonly record struct ItemSize(double W, double H);

/// <summary>U = distance from the screen edge, V = distance down the screen.</summary>
public readonly record struct MousePoint(double U, double V);

public sealed class Item(ItemSize bubble, double y)
{
    public ItemSize Bubble = bubble;
    /// <summary>Turned on in the settings, and for Claude and Codex also running.</summary>
    public bool Available = true;
    public readonly Spring Y = new(y), Show = new(0), Size = new(1);
}

public enum Alert { None, Done, Ask, High, Out, Timer }

/// <summary>The colored pill inside the widened bar. U is its middle, measured from the screen edge.</summary>
public readonly record struct Pill(double U, double Thick, double Top, double Length, double DrainTop, double DrainLength, double TrackOpacity, double DrainOpacity, Alert Alert);

/// <summary>
/// Everything that moves, ported from sense(), senseFile(), place(), physics() and draw() in mockup/mockup.js. No UI code in here.
/// </summary>
public sealed class Motion
{
    // The test bench's defaults
    const double Stiffness = 340, Bounce = 0.3, OpenDelay = 0.040, CloseDelay = 0.220;
    const double PillLength = 44, PillWidth = 10, HopSpeed = 310, Hump = 58, HumpRound = 64, QuietAfter = 15;
    const int ClaudeItem = (int)ItemId.Claude, ShelfItem = (int)ItemId.Shelf, TimerItem = (int)ItemId.Timer;
    const double Pitch = 86, Pad = 20, Margin = 40, GearRoom = 82, Tick = 1.0 / 240;
    public const double Curve = 36, Strip = 68, GearU = Strip / 2; // GearU: gear center to the edge, and the radius of the curve around it
    public const double Reach = 400; // widest bubble plus the strip, with room for the bounce
    public static readonly ItemSize SettingsSize = new(340, 436), PocketSize = new(124, 130);

    double height, up;
    readonly Spring[] springs;
    double now;
    double? enterTime, leaveTime, eatTime, ringTime, claudeTime; // NaN = starts with the next frame
    MousePoint? ringMouse; // where the mouse was when the timer started ringing
    bool missed; // the timer rang while the bar was hidden
    (double W, double A, double B)? grace; // where a bubble was before it shrank away from under the mouse
    double? lockV; // opened by an alert: stay on its bubble until the mouse really moves
    Alert message, warning; // from Claude: finished or needs you, and the limits
    bool hidden, settings, big, full;
    double settingsAt, pocketV, ballX, ballV, ballRest, gulp = -1;
    int kicks;

    public readonly Spring StripW = new(0), Top = new(0), Bottom = new(0);
    public readonly Spring BubbleW = new(0), BubbleTop = new(0), BubbleBottom = new(0);
    public readonly Spring GearCurve = new(0); // 1 = the last fillet is the gear's nest
    public readonly Spring Grow = new(0); // 0 = small music bubble, 1 = big
    public readonly Spring Inset = new(Strip); // gap between a bubble and the edge, closes when a pinned bubble is alone
    public readonly Spring Round = new(Curve); // corner radius, grows while the bar humps toward a file
    public readonly Spring SettingsFade = new(0); // 1 while the settings cover the bar, keeps the pill off them
    public readonly Item[] Items;
    /// <summary>The strip from top to bottom, as indexes into <see cref="Items"/>.</summary>
    public int[] Order;

    /// <summary>Null when the mouse isn't on this monitor.</summary>
    public MousePoint? Mouse;
    public bool Open { get; private set; }
    public int? Hover { get; private set; }
    public int? Pinned { get; private set; }
    public bool Pocket { get; private set; }
    /// <summary>The closed bar.</summary>
    public double BarWidth = SmartSidebar.Settings.DefaultBarWidth, BarLength = SmartSidebar.Settings.DefaultBarLength;
    /// <summary>A slider in the settings is being dragged: they don't move until it's let go.</summary>
    public bool HoldSettings { get => holdSettings; set { holdSettings = value; Place(); } }
    bool holdSettings;
    public bool TimerRunning;
    /// <summary>How much of the timer is left, 1 to 0.</summary>
    public double TimerLeft = 1;
    /// <summary>0 = until hovered.</summary>
    public double RingSeconds = 15;
    /// <summary>A file is being dragged somewhere on the screen.</summary>
    public bool Carrying;
    /// <summary>Something is being dragged out of a bubble, so don't close it.</summary>
    public bool Hold;
    /// <summary>The ringing timer landed and wants to be heard.</summary>
    public event Action? Chime;

    public Motion(ItemSize[] bubbles, double height, double up)
    {
        (this.height, this.up) = (height, up);
        Items = [.. bubbles.Select(b => new Item(b, height / 2))];
        Order = [.. Enumerable.Range(0, Items.Length)];
        springs = [StripW, Top, Bottom, BubbleW, BubbleTop, BubbleBottom, GearCurve, Grow, Inset, Round, SettingsFade, .. Items.SelectMany(i => new[] { i.Y, i.Show, i.Size })];
        Place();
        foreach (var s in springs) s.Snap(s.Target);
        UpdateGear();
    }

    // ---------- what the app can do to it ----------

    public void Click(int item) => Pinned = Pinned == item ? null : item;

    public bool Settings
    {
        get => settings;
        set { settings = value; Open = false; Hover = null; }
    }

    public bool BigMusic
    {
        get => big;
        set
        {
            if (big && !value) grace = (BubbleW.X, BubbleTop.X, BubbleBottom.X);
            big = value;
        }
    }

    public Alert Showing => ringTime != null ? Alert.Timer : Claude;
    Alert Claude => message != Alert.None ? message : warning;

    /// <summary>Shows a Claude alert on the bar. A ringing timer goes first, then a message, and a limit warning stays until the usage was looked at.</summary>
    public void Raise(Alert alert)
    {
        var before = Claude;
        if (alert is Alert.High or Alert.Out) warning = alert;
        else if (Open) return; // nothing to tell somebody who's looking
        else (message, before) = (alert, Alert.None); // the same one again starts over
        if (Claude != before) claudeTime = double.NaN;
    }
    public void ClearMessage() { if (message != Alert.None) (message, claudeTime) = (Alert.None, double.NaN); }
    public void ClearUsage() => warning = Alert.None;

    public void Ring()
    {
        missed = false;
        if (Open || !Items[TimerItem].Available) return;
        ringTime = double.NaN;
        (ballX, ballV, ballRest, kicks) = (0, HopSpeed, 0, 0);
    }

    /// <summary>The file was let go over the pocket: swallow it.</summary>
    public void Drop() { Carrying = false; eatTime = double.NaN; BubbleW.V += 260; }

    /// <summary>A download landed: a bump runs down the bar.</summary>
    public void Gulp() { if (!Open && Items[ShelfItem].Available) gulp = 0; }

    /// <summary>An item's bubble gets another size, because what's in it changed.</summary>
    public void Resize(int item, ItemSize size)
    {
        var old = Items[item].Bubble;
        if (size == old) return;
        if (Open && Active == item && size.H < old.H) grace = (BubbleW.X, BubbleTop.X, BubbleBottom.X);
        Items[item].Bubble = size;
        Place();
    }

    /// <summary>Slides out of the screen and stays out, for fullscreen apps and for changing sides or monitors.</summary>
    public bool Hidden
    {
        get => hidden;
        set
        {
            hidden = value;
            if (hidden) { Open = false; Hover = null; enterTime = leaveTime = null; }
            Place();
        }
    }

    /// <summary>Moves to another height.</summary>
    public void Fit(double height, double up) { (this.height, this.up) = (height, up); Place(); }

    /// <summary>Slides in, possibly on another screen.</summary>
    public void Enter(double height, double up)
    {
        hidden = false;
        Fit(height, up);
        foreach (var s in new[] { Top, Bottom, BubbleTop, BubbleBottom }) s.Snap(s.Target);
        StripW.Snap(0); BubbleW.Snap(0);
        Place();
    }

    public bool OffScreen => Hidden && Math.Max(StripW.X, BubbleW.X) < 1.5;

    // ---------- what the app needs to know ----------

    /// <summary>The item whose bubble is or should be showing.</summary>
    public int? Active => !settings && !hidden && !Pocket && (Open ? Hover ?? Pinned : Pinned) is { } i && Items[i].Available ? i : null;
    public bool BubbleShows => BubbleW.X > StripW.X + 0.5;
    /// <summary>Only a pinned bubble is showing, with the bar tucked in behind it.</summary>
    public bool Alone => Kept != null && !Open && !settings;
    /// <summary>Where the contents' outer edge is. The ringing timer shoves a pinned bubble.</summary>
    public double ContentEdge => BubbleW.X + Shove;
    public double GearY { get; private set; }
    public bool Swallowing => eatTime != null;

    // A pinned item that isn't there right now counts as none.
    int? Kept => Pinned is { } i && Items[i].Available ? i : null;
    double Shove => (Alone || settings) && !hidden ? ballX * 0.4 : 0;
    double Hop => Alone || Open || settings || hidden ? 0 : ballX; // the whole bar hops, and gets shorter while it's out
    public double HopHeight => ballX;
    bool ShowsTimer => TimerRunning && Items[TimerItem].Available && Showing == Alert.None && (Open || Kept != TimerItem);
    bool ShowsPill => !Pocket && (Showing != Alert.None || ShowsTimer);

    /// <summary>How long until it needs to be drawn again. Zero = every frame, null = not until something happens.</summary>
    public TimeSpan? NextFrame
    {
        get
        {
            bool rings = ringTime != null, moving = enterTime != null || leaveTime != null || eatTime != null || rings && !hidden || gulp >= 0 || Carrying || Hold || full
                || springs.Any(s => Math.Abs(s.Target - s.X) >= 0.01 || Math.Abs(s.V) >= 0.01);
            if (moving) return TimeSpan.Zero;
            if (hidden && rings) return TimeSpan.FromMilliseconds(33); // only the chime
            if (Open || hidden) return null;
            if (Showing == Alert.Done) return TimeSpan.FromMilliseconds(16);
            return Showing is Alert.Ask or Alert.High or Alert.Out ? TimeSpan.FromMilliseconds(33) : null; // only a slow flash
        }
    }
    public bool Settled => NextFrame != TimeSpan.Zero;

    /// <summary>The closed bar.</summary>
    public (double Top, double Bottom) Bar => BarPlace(0);

    public void Outline(Func<double, double> toX, IPath path)
    {
        double notch = Round.X + (GearU - Round.X) * Math.Clamp(GearCurve.X, 0, 1);
        Shape.Outline(Shape.Profile([.. Body()]), Round.X, notch, toX, path);
    }

    /// <summary>The rects the outline is drawn around.</summary>
    public List<Span> Body()
    {
        double pinch = Hop * 0.6, tuck = Pocket ? Math.Clamp((BubbleW.X - 20) / 50, 0, 1) : 0; // the bar's own ends disappear into the pocket as it opens
        var rects = new List<Span>(3) { new(Top.X + pinch + (BubbleTop.X - Top.X) * tuck, Bottom.X - pinch + (BubbleBottom.X - Bottom.X) * tuck, StripW.X + Hop) };
        if (BubbleShows) rects.Add(new(BubbleTop.X, BubbleBottom.X, BubbleW.X + Shove));
        if (gulp >= 0 && !Open)
        {
            double at = Top.X + 24 + (Bottom.X - Top.X - 48) * gulp;
            rects.Add(new(at - 22, at + 22, StripW.X + 12 * Math.Sin(Math.PI * gulp)));
        }
        return rects;
    }

    // The timer drains to the bottom, done keeps filling from the top and running out at the bottom, the rest flash.
    public Pill Pill()
    {
        double closed = (1 - Math.Clamp((StripW.X - 20) / 22, 0, 1)) * Math.Clamp(1 - SettingsFade.X * 1.6, 0, 1);
        double pad = (Alone ? 16 : 26) + Hop * 0.6, top = Top.X + pad, bottom = Math.Max(top + 5, Bottom.X - pad), all = bottom - top, thick = 5 + Hop * 0.1;
        double u = Math.Min(StripW.X, BarWidth + PillWidth) / 2 + Hop * 0.75 + Shove * 0.5;
        double seen = ShowsPill ? closed * Math.Clamp((StripW.X - BarWidth - 3) / 6, 0, 1) : 0;
        double length = all, at = top, lit = 1, t = now - (claudeTime ?? now);
        switch (Showing)
        {
            case Alert.Done:
                double round = Math.Max(0, t - 0.12) % 2, end = Math.Clamp((round - 0.8) / 1.2, 0, 1);
                double from = all * end * end * (3 - 2 * end);
                length = all * (1 - Math.Pow(1 - Math.Clamp(round, 0, 1), 3)) - from;
                at = top + from;
                lit = Math.Clamp(length / thick, 0, 1); // it can't get shorter than a dot, so the dot fades
                break;
            case Alert.Ask: lit = 0.25 + 0.75 * (0.5 - 0.5 * Math.Cos(t * 4.4)); break;
            case Alert.High or Alert.Out: lit = 0.15 + 0.85 * (0.5 - 0.5 * Math.Cos(t * 2.1)); break; // slow, 3 s a flash
            case Alert.None: length = all * TimerLeft; at = bottom - length; break;
        }
        length = Math.Max(thick, length); // never shorter than a dot
        return new(u, thick, top, all, Math.Min(at, bottom - length), length, seen, seen * lit, Showing);
    }

    // ---------- one frame ----------

    public void Frame(double seconds)
    {
        seconds = Math.Clamp(seconds, 0, 0.05);
        now += seconds;
        if (eatTime is double.NaN) eatTime = now;
        if (ringTime is double.NaN) (ringTime, ringMouse) = (now, Mouse);
        if (claudeTime is double.NaN) claudeTime = now;
        Sense();
        if (Open && Hover == ClaudeItem) warning = Alert.None; // the usage is right there
        Place();
        for (double left = seconds; left > 1e-5; left -= Tick) Step(Math.Min(left, Tick));
        UpdateGear();
    }

    void StopRinging() { ringTime = null; if (Claude != Alert.None) claudeTime = now; } // the Claude alert starts over once it can be seen

    bool Within(double w, double a, double b, double margin) =>
        Mouse is { } m && m.U <= w + margin && m.V >= a - margin && m.V <= b + margin;
    bool InStrip(double margin) => Within(StripW.X, Top.X, Bottom.X, margin);
    bool InBubble(double margin) => Within(BubbleW.X, BubbleTop.X, BubbleBottom.X, margin);

    void Sense()
    {
        if (missed && !hidden) Ring();
        // while it's hidden nobody can hover, so then it goes quiet after a while and starts over when it's back
        double most = RingSeconds > 0 ? RingSeconds : hidden ? QuietAfter : double.PositiveInfinity;
        if (ringTime is { } since && now - since > most && ballX < 0.5) { missed = RingSeconds <= 0; StopRinging(); }
        if (ringTime != null && settings && Mouse != ringMouse && InBubble(0)) StopRinging();
        if (settings || hidden) { enterTime = leaveTime = null; return; }
        if (SenseFile()) { enterTime = null; return; }
        if (!Open)
        {
            bool atBar = Mouse is { } p && p.U <= StripW.X + 1 && (p.V >= Top.X && p.V <= Bottom.X || Kept != null && p.V >= BubbleTop.X && p.V <= BubbleBottom.X);
            if (!atBar || Hold) { enterTime = null; return; }
            enterTime ??= now;
            if (now - enterTime < OpenDelay) return;
            Open = true; enterTime = leaveTime = null; Hover = null; lockV = null;
            if (Showing != Alert.None)
            {
                Hover = Showing == Alert.Timer ? TimerItem : ClaudeItem;
                lockV = Mouse!.Value.V;
                if (Showing == Alert.Timer) StopRinging(); else ClearMessage();
            }
        }
        bool inStrip = InStrip(6), inBubble = Active != null && InBubble(6);
        bool inGear = Mouse is { } g && g.U <= Strip + 4 && g.V > Bottom.X - 10 && g.V < GearY + 30;
        // the bubble shrank away from under the mouse: where it used to be still counts until the mouse leaves or catches up
        if (grace is { } was && (inStrip || inBubble && !big && Grow.X < 0.05 && Math.Abs(BubbleTop.X - BubbleTop.Target) < 1 && Math.Abs(BubbleBottom.X - BubbleBottom.Target) < 1 || !Within(was.W, was.A, was.B, 6))) grace = null;
        if (inStrip || inBubble || inGear || Hold || grace != null) leaveTime = null;
        else
        {
            leaveTime ??= now;
            if (now - leaveTime > CloseDelay) { Open = false; Hover = null; leaveTime = null; return; }
        }
        if (Carrying) { if (Items[ShelfItem].Available) Hover = ShelfItem; return; }
        if (Hold || !inStrip || Mouse is not { } m || m.U > Strip) return;
        if (lockV is { } from) { if (Math.Abs(m.V - from) < 24) return; lockV = null; }
        int? near = null;
        for (int i = 0; i < Items.Length; i++)
            if (Items[i].Available && (near is not { } n || Math.Abs(Items[i].Y.X - m.V) < Math.Abs(Items[n].Y.X - m.V))) near = i;
        Hover = near ?? Hover;
    }

    // The drop pocket: a file near the bar pulls a hump out of it, touching that opens a pocket, and dropping makes the bar
    // swallow the file. The icon strip never opens. True means the pocket owns the bar right now.
    bool SenseFile()
    {
        if (Open || Kept == ShelfItem) return false;
        if (eatTime is { } since)
        {
            if (now - since > 0.7) { eatTime = null; Pocket = false; full = true; StripW.V += 190; }
            return true;
        }
        if (full)
        {
            if (InStrip(4) || BubbleW.X > StripW.X + 8) return true; // the mouse is still there after the drop, don't pop open
            full = false;
        }
        if (!Carrying || !Items[ShelfItem].Available) { Pocket = false; return false; }
        if (Pocket) Pocket = InBubble(24);
        else if (InStrip(10) || Kept != null && InBubble(10)) OpenPocket();
        return true;
    }

    void OpenPocket()
    {
        Pocket = true;
        pocketV = Kept != null ? (BubbleTop.X + BubbleBottom.X) / 2 : (Top.Target + Bottom.Target) / 2;
        if (Kept != null) return;
        BubbleTop.Snap(Top.X); BubbleBottom.Snap(Bottom.X); BubbleW.X = StripW.X; BubbleW.V = StripW.V; // the hump becomes the pocket
    }

    (double Top, double Bottom) BarPlace(double longer)
    {
        double half = (BarLength + longer) / 2, center = Math.Clamp(height * (1 - up), half + Curve, height - half - Curve);
        return (center - half, center + half);
    }

    (double Top, double Bottom) StripPlace(int items)
    {
        double half = items * Pitch / 2 + Pad, highest = half + Margin;
        double center = Math.Clamp(height * (1 - up), highest, Math.Max(highest, height - half - GearRoom));
        return (center - half, center + half);
    }

    (double Top, double Bottom) BubblePlace(Item item, (double Top, double Bottom) strip)
    {
        var (top, bottom) = strip;
        double h = item.Bubble.H, a = item.Y.Target - h / 2;
        if (h < bottom - top) a = Math.Clamp(a, top, bottom - h);
        if (Math.Abs(a - top) < Curve) a = top; // flush with the strip ends, like the video
        if (Math.Abs(a + h - bottom) < Curve) a = bottom - h;
        a = Math.Clamp(a, Margin, Math.Max(Margin, height - h - GearRoom));
        return (a, a + h);
    }

    // Where everything wants to be.
    void Place()
    {
        bool pill = ShowsPill;
        double idle = BarWidth + (pill ? PillWidth : 0);
        var bar = BarPlace(pill ? PillLength : 0);
        var strip = StripPlace(Items.Count(i => i.Available));
        int n = 0;
        foreach (int i in Order)
        {
            var it = Items[i];
            if (!it.Available) continue;
            it.Y.Target = strip.Top + Pad + Pitch * (n++ + 0.5);
            if (it.Show.X < 0.02) it.Y.Snap(it.Y.Target);
        }
        Inset.Target = !Open && Kept != null ? (pill ? idle : 0) : Strip;
        Grow.Target = big ? 1 : 0;

        if (settings && !hidden)
        {
            double a = settingsAt = holdSettings ? settingsAt : Math.Clamp((strip.Top + strip.Bottom - SettingsSize.H) / 2, Margin, Math.Max(Margin, height - SettingsSize.H - GearRoom));
            StripW.Target = idle; BubbleW.Target = SettingsSize.W;
            Top.Target = BubbleTop.Target = a; Bottom.Target = BubbleBottom.Target = a + SettingsSize.H;
        }
        else if (Pocket && !hidden)
        {
            double a = Math.Clamp(pocketV - PocketSize.H / 2, Margin, height - PocketSize.H - Margin);
            StripW.Target = idle; BubbleW.Target = PocketSize.W;
            Top.Target = BubbleTop.Target = a; Bottom.Target = BubbleBottom.Target = a + PocketSize.H;
        }
        else
        {
            StripW.Target = hidden ? 0 : Open ? Strip : idle;
            (Top.Target, Bottom.Target) = Open ? strip : bar;
            if (Active is { } active)
            {
                var it = Items[active];
                var (a, b) = BubblePlace(it, strip);
                if (BubbleW.X < Strip + 2) { BubbleTop.Snap(it.Y.Target - 30); BubbleBottom.Snap(it.Y.Target + 30); }
                BubbleW.Target = Inset.Target + it.Bubble.W; BubbleTop.Target = a; BubbleBottom.Target = b;
                if (!Open) (Top.Target, Bottom.Target) = (a, b); // pinned and alone: the bar tucks in behind the bubble
            }
            else
            {
                BubbleW.Target = StripW.Target;
                if (!Open && BubbleW.X > StripW.X + 8) // stay joined until the bubble is in
                {
                    Top.Target = Math.Min(Top.Target, BubbleTop.X); Bottom.Target = Math.Max(Bottom.Target, BubbleBottom.X);
                }
                else if (!Open) { BubbleTop.Target = Top.Target; BubbleBottom.Target = Bottom.Target; }
            }
        }

        double lure = Lure(bar);
        if (lure > 0) // the whole bar gathers into one round hump that leans out and follows the file
        {
            double at = Math.Clamp(Mouse!.Value.V, bar.Top, bar.Bottom), gather = Math.Min(1, lure * 2);
            Top.Target += (at - Hump - Top.Target) * gather; Bottom.Target += (at + Hump - Bottom.Target) * gather;
            StripW.Target += 46 * Math.Pow(lure, 1.4);
            BubbleTop.Target = Top.Target; BubbleBottom.Target = Bottom.Target; BubbleW.Target = StripW.Target;
        }
        Round.Target = Curve + (HumpRound - Curve) * Math.Min(1, lure * 2);
        GearCurve.Target = (Open || settings) && !hidden ? 1 : 0;
        foreach (var it in Items)
        {
            it.Show.Target = !settings && !hidden && it.Available && Open ? 1 : 0;
            it.Size.Target = Open && Mouse is { } m && m.U < Strip ? 1 + 0.16 * Math.Exp(-Math.Pow((m.V - it.Y.X) / 34, 2)) : 1;
        }
    }

    // How strongly a file pulls on the bar, 0 to 1.
    double Lure((double Top, double Bottom) bar)
    {
        if (!Carrying || !Items[ShelfItem].Available || Open || Pocket || eatTime != null || full || Kept != null || settings || Mouse is not { } m) return 0;
        double beside = Math.Max(0, Math.Max(bar.Top - m.V, m.V - bar.Bottom)), far = Math.Sqrt(m.U * m.U + beside * beside);
        return Math.Clamp(1 - far / 360, 0, 1);
    }

    void Step(double dt)
    {
        double k = Stiffness, z = 1 - Bounce * 0.72;
        StripW.Step(dt, k, z); Top.Step(dt, k, z); Bottom.Step(dt, k, z); BubbleW.Step(dt, k, z);
        Grow.Step(dt, k, z); Inset.Step(dt, k, z); Round.Step(dt, k, z);
        GearCurve.Step(dt, k * 0.8, z);
        SettingsFade.Target = settings ? 1 : 0;
        SettingsFade.Step(dt, settings ? 900 : 160, 1);
        // the leading edge of a moving bubble runs ahead, so it stretches on the way
        int dir = Math.Sign(BubbleTop.Target + BubbleBottom.Target - (BubbleTop.X + BubbleBottom.X));
        double zb = Math.Min(1, z + 0.12);
        BubbleTop.Step(dt, k * (dir < 0 ? 1.5 : 0.85), zb);
        BubbleBottom.Step(dt, k * (dir > 0 ? 1.5 : 0.85), zb);
        foreach (var it in Items) { it.Y.Step(dt, k, z); it.Show.Step(dt, k * 1.4, 1); it.Size.Step(dt, 500, 0.7); }
        StepBall(dt);
        if (gulp >= 0 && (gulp += dt / 0.62) >= 1) { gulp = -1; StripW.V += 190; }
    }

    void StepBall(double dt)
    {
        if (ringTime == null) { ballX = 0; return; }
        if (ballRest > 0)
        {
            if ((ballRest -= dt) > 0) return;
            ballV = HopSpeed;
            if (++kicks % 2 == 0) Chime?.Invoke();
            return;
        }
        ballV -= 2300 * dt; ballX += ballV * dt;
        if (ballX >= 0) return;
        Top.V += ballV * 0.9; Bottom.V -= ballV * 0.9; // lands on the edge: squashes longer, hops again lower
        ballX = 0; ballV *= -0.55;
        if (ballV < 70) { ballV = 0; ballRest = 0.7; }
    }

    void UpdateGear() => GearY = (BubbleShows ? Math.Max(Bottom.X, BubbleBottom.X) : Bottom.X) + GearU;
}
