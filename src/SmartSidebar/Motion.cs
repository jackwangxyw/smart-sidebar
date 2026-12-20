namespace SmartSidebar;

public readonly record struct ItemSize(double W, double H);

/// <summary>U = distance from the screen edge, V = distance down the screen.</summary>
public readonly record struct MousePoint(double U, double V);

public sealed class Item(ItemSize bubble, double y)
{
    public readonly ItemSize Bubble = bubble;
    public readonly Spring Y = new(y), Show = new(0), Size = new(1);
}

/// <summary>
/// Opening, closing and sliding, ported from sense(), place() and physics() in mockup/mockup.js.
/// Pinning, alerts, settings and file drops come in step 2. No UI code in here.
/// </summary>
public sealed class Motion
{
    // The test bench's defaults
    const double Stiffness = 340, Bounce = 0.3, BarWidth = 6, BarLength = 130, OpenDelay = 0.040, CloseDelay = 0.220;
    public const double Curve = 36, Strip = 68, GearU = Strip / 2; // GearU: gear center to the edge, and the radius of the curve around it
    const double Pitch = 86, Pad = 20, Margin = 40, GearRoom = 82, Tick = 1.0 / 240;

    readonly double height, up;
    readonly Spring[] springs;
    double now, gearY;
    double? enterTime, leaveTime;

    public readonly Spring StripW = new(0), Top = new(0), Bottom = new(0);
    public readonly Spring BubbleW = new(0), BubbleTop = new(0), BubbleBottom = new(0);
    public readonly Spring GearCurve = new(0); // 1 = the last fillet is the gear's nest
    public readonly Item[] Items;

    /// <summary>Null when the mouse isn't on this monitor.</summary>
    public MousePoint? Mouse;
    public bool Open { get; private set; }
    public int? Hover { get; private set; }

    public Motion(ItemSize[] bubbles, double height, double up)
    {
        (this.height, this.up) = (height, up);
        Items = [.. bubbles.Select(b => new Item(b, height / 2))];
        springs = [StripW, Top, Bottom, BubbleW, BubbleTop, BubbleBottom, GearCurve, .. Items.SelectMany(i => new[] { i.Y, i.Show, i.Size })];
        Place();
        foreach (var s in springs) s.Snap(s.Target);
        UpdateGear();
    }

    public bool BubbleShows => BubbleW.X > StripW.X + 0.5;

    /// <summary>Nothing moves and no delay is running, so the next frame would look the same unless the mouse moves.</summary>
    public bool Settled => enterTime == null && leaveTime == null
        && springs.All(s => Math.Abs(s.Target - s.X) < 0.01 && Math.Abs(s.V) < 0.01);

    public void Frame(double seconds)
    {
        seconds = Math.Clamp(seconds, 0, 0.05);
        now += seconds;
        Sense();
        Place();
        for (double left = seconds; left > 1e-5; left -= Tick) Step(Math.Min(left, Tick));
        UpdateGear();
    }

    bool Within(double w, double a, double b, double margin) =>
        Mouse is { } m && m.U <= w + margin && m.V >= a - margin && m.V <= b + margin;

    void Sense()
    {
        if (!Open)
        {
            bool atBar = Mouse is { } p && p.U <= StripW.X + 1 && p.V >= Top.X && p.V <= Bottom.X;
            if (!atBar) { enterTime = null; return; }
            enterTime ??= now;
            if (now - enterTime < OpenDelay) return;
            Open = true; enterTime = leaveTime = null; Hover = null;
        }
        bool inStrip = Within(StripW.X, Top.X, Bottom.X, 6);
        bool inBubble = Hover != null && Within(BubbleW.X, BubbleTop.X, BubbleBottom.X, 6);
        bool inGear = Mouse is { } g && g.U <= Strip + 4 && g.V > Bottom.X - 10 && g.V < gearY + 30;
        if (inStrip || inBubble || inGear) leaveTime = null;
        else
        {
            leaveTime ??= now;
            if (now - leaveTime > CloseDelay) { Open = false; Hover = null; leaveTime = null; return; }
        }
        if (!inStrip || Mouse is not { } m || m.U > Strip) return;
        for (int i = 0; i < Items.Length; i++)
            if (Hover is not { } h || Math.Abs(Items[i].Y.X - m.V) < Math.Abs(Items[h].Y.X - m.V)) Hover = i;
    }

    // Where everything wants to be.
    void Place()
    {
        double len = Items.Length * Pitch + Pad * 2, want = height * (1 - up);
        double barCenter = Math.Clamp(want, BarLength / 2 + Curve, height - BarLength / 2 - Curve);
        double center = Math.Min(Math.Max(want, len / 2 + Margin), Math.Max(len / 2 + Margin, height - len / 2 - GearRoom)), top = center - len / 2;
        for (int i = 0; i < Items.Length; i++)
        {
            var it = Items[i];
            it.Y.Target = top + Pad + Pitch * (i + 0.5);
            if (it.Show.X < 0.02) it.Y.Snap(it.Y.Target);
        }
        StripW.Target = Open ? Strip : BarWidth;
        Top.Target = Open ? top : barCenter - BarLength / 2;
        Bottom.Target = Open ? top + len : barCenter + BarLength / 2;
        if (Hover is { } hover)
        {
            var it = Items[hover];
            double h = it.Bubble.H, a = it.Y.Target - h / 2;
            if (h < len) a = Math.Clamp(a, top, top + len - h);
            if (Math.Abs(a - top) < Curve) a = top; // flush with the strip ends, like the video
            if (Math.Abs(a + h - top - len) < Curve) a = top + len - h;
            a = Math.Min(Math.Max(a, Margin), Math.Max(Margin, height - h - GearRoom));
            if (BubbleW.X < Strip + 2) { BubbleTop.Snap(it.Y.Target - 30); BubbleBottom.Snap(it.Y.Target + 30); }
            BubbleW.Target = Strip + it.Bubble.W; BubbleTop.Target = a; BubbleBottom.Target = a + h;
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
        GearCurve.Target = Open ? 1 : 0;
        foreach (var it in Items)
        {
            it.Show.Target = Open ? 1 : 0;
            it.Size.Target = Open && Mouse is { } m && m.U < Strip ? 1 + 0.16 * Math.Exp(-Math.Pow((m.V - it.Y.X) / 34, 2)) : 1;
        }
    }

    void Step(double dt)
    {
        double k = Stiffness, z = 1 - Bounce * 0.72;
        StripW.Step(dt, k, z); Top.Step(dt, k, z); Bottom.Step(dt, k, z); BubbleW.Step(dt, k, z);
        GearCurve.Step(dt, k * 0.8, z);
        // the leading edge of a moving bubble runs ahead, so it stretches on the way
        int dir = Math.Sign(BubbleTop.Target + BubbleBottom.Target - (BubbleTop.X + BubbleBottom.X));
        double zb = Math.Min(1, z + 0.12);
        BubbleTop.Step(dt, k * (dir < 0 ? 1.5 : 0.85), zb);
        BubbleBottom.Step(dt, k * (dir > 0 ? 1.5 : 0.85), zb);
        foreach (var it in Items) { it.Y.Step(dt, k, z); it.Show.Step(dt, k * 1.4, 1); it.Size.Step(dt, 500, 0.7); }
    }

    void UpdateGear() => gearY = (BubbleShows ? Math.Max(Bottom.X, BubbleBottom.X) : Bottom.X) + GearU;

    public void Outline(Func<double, double> toX, IPath path)
    {
        Span strip = new(Top.X, Bottom.X, StripW.X);
        double notch = Curve + (GearU - Curve) * Math.Clamp(GearCurve.X, 0, 1);
        Shape.Outline(BubbleShows ? Shape.Profile([strip, new(BubbleTop.X, BubbleBottom.X, BubbleW.X)]) : Shape.Profile([strip]),
            Curve, Curve, notch, toX, path);
    }
}
