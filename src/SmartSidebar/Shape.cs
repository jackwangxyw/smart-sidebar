namespace SmartSidebar;

// Ported from mockup/shape.js. No UI code in here.
// u = distance from the screen edge, v = distance down the screen.

public sealed class Spring(double x)
{
    public double X = x, Target = x, V;

    public void Snap(double x) { X = x; Target = x; V = 0; }

    /// <param name="damping">Damping ratio, 1 = no overshoot.</param>
    public void Step(double dt, double stiffness, double damping)
    {
        double a = stiffness * (Target - X) - 2 * damping * Math.Sqrt(stiffness) * V;
        V += a * dt;
        X += V * dt;
    }
}

/// <summary>A piece of the body from A to B down the screen, reaching W out from the edge.</summary>
public readonly record struct Span(double A, double B, double W);

public interface IPath
{
    void Move(double x, double y);
    void Line(double x, double y);
    void Curve(double x1, double y1, double x2, double y2, double x, double y);
    void Close();
}

public static class Shape
{
    const double Soft = 0.6, Circle = 0.5523; // higher than a circle is closer to a squircle

    /// <summary>Union of rects that all sit against the edge, as separate runs.</summary>
    public static List<List<Span>> Profile(ReadOnlySpan<Span> rects)
    {
        var live = new List<Span>();
        var cuts = new SortedSet<double>();
        foreach (var r in rects)
        {
            if (r.W <= 0.3 || r.B - r.A <= 1) continue;
            live.Add(r); cuts.Add(r.A); cuts.Add(r.B);
        }
        var runs = new List<List<Span>>();
        List<Span>? run = null;
        double a = double.NaN;
        foreach (double b in cuts)
        {
            double from = a, mid = (a + b) / 2, w = 0;
            a = b;
            if (double.IsNaN(from) || b - from < 0.01) continue;
            foreach (var r in live) if (r.A <= mid && r.B >= mid) w = Math.Max(w, r.W);
            if (w == 0) { run = null; continue; }
            if (run == null) { runs.Add(run = [new(from, b, w)]); continue; }
            var last = run[^1];
            if (Math.Abs(last.W - w) < 0.01) run[^1] = last with { B = b }; else run.Add(new(from, b, w));
        }
        return runs;
    }

    /// <summary>
    /// One closed outline per run. Every corner is rounded per axis and limited to half the side it sits on.
    /// A step much shallower than the curve would still leave a ledge where its two corners meet, so there the
    /// joint leans over and the pair becomes one long S. An end with no room for its curves melts into the round
    /// corner it would have without it, or into a straight side when it's hardly narrower than what's next to it,
    /// or the corners would pop as it comes and goes. The very last fillet is a true quarter circle of radius
    /// <paramref name="notch"/>, because the gear nests in it.
    /// </summary>
    public static void Outline(List<List<Span>> runs, double corner, double notch, Func<double, double> toX, IPath path)
    {
        for (int n = 0; n < runs.Count; n++)
        {
            double before = n > 0 ? runs[n - 1][^1].B : double.NegativeInfinity, after = n + 1 < runs.Count ? runs[n + 1][0].A : double.PositiveInfinity;
            var c = Corners(runs[n], true, true);
            path.Move(toX(c[0].U), c[0].V);
            for (int i = 0; i < c.Length; i += 4)
            {
                if (Math.Abs(c[i].U - c[i + 3].U) + Math.Abs(c[i].V - c[i + 3].V) < 0.001) continue;
                path.Line(toX(c[i].U), c[i].V);
                path.Curve(toX(c[i + 1].U), c[i + 1].V, toX(c[i + 2].U), c[i + 2].V, toX(c[i + 3].U), c[i + 3].V);
            }
            path.Close();

            // 4 points for each corner: where its curve starts, the two it bends towards, where it ends
            (double U, double V)[] Corners(List<Span> run, bool top, bool bottom)
            {
                if (bottom && run.Count > 1 && Sticks(run[^1], run[^2]))
                    return Melt(Corners(run, top, false), Corners(run[..^1], top, true), Corners([.. run[..^2], run[^2] with { B = run[^1].B }], top, true), run[^1], run[^2]);
                if (top && run.Count > 1 && Sticks(run[0], run[1]))
                    return Backwards(Melt(Backwards(Corners(run, false, bottom)), Backwards(Corners(run[1..], true, bottom)), Backwards(Corners([run[1] with { A = run[0].A }, .. run[2..]], true, bottom)), run[0], run[1]));
                return Rounded(run, corner, notch, before, after);
            }

            bool Sticks(Span end, Span next) => end.W < next.W && end.B - end.A < 2 * corner;

            // full: the corners with the end that sticks out. flush: without it. straight: as if it were as wide as what's next to it.
            (double U, double V)[] Melt((double U, double V)[] full, (double U, double V)[] flush, (double U, double V)[] straight, Span end, Span next)
            {
                double length = end.B - end.A;
                var melted = full;
                if (length < corner)
                {
                    // a wide end keeps its last fillet where it is, that's the gear's nest, and only the step above it flattens
                    double from = Math.Min(end.W + corner, flush[^5].U), v = flush[^4].V, middle = (from + full[^4].U) / 2;
                    (double U, double V)[] thin = [.. flush[..^4], .. Thirds(flush[^4..])],
                        wide = [.. flush[..^4], .. Enumerable.Repeat((from, v), 5), (middle, v), (middle, full[^4].V), .. full[^5..]];
                    melted = Mix(Mix(thin, wide, Ease((end.W - corner) / (2 * notch - corner))), full, Ease(length / corner));
                }
                double shallow = (1 - Ease((next.W - end.W) / corner)) * (1 - Ease(length / corner - 1));
                return shallow > 0 ? Mix(melted, [.. straight[..^8], .. Enumerable.Repeat(straight[^8], 8), .. straight[^8..]], shallow) : melted;
            }
        }
    }

    static (double U, double V)[] Mix((double U, double V)[] a, (double U, double V)[] b, double part) => [.. a.Zip(b, (p, q) => Between(p, q, part))];

    static double Ease(double x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }

    static (double U, double V)[] Backwards((double U, double V)[] c) => [.. c.Reverse()];

    static (double U, double V) Between((double U, double V) p, (double U, double V) q, double t) => (p.U + (q.U - p.U) * t, p.V + (q.V - p.V) * t);

    // The same curve in three pieces.
    static (double U, double V)[] Thirds((double U, double V)[] c)
    {
        var (first, rest) = Cut(c, 1 / 3.0);
        var (second, third) = Cut(rest, 0.5);
        return [.. first, .. second, .. third];
    }

    static ((double U, double V)[], (double U, double V)[]) Cut((double U, double V)[] c, double t)
    {
        var (a, b, d) = (Between(c[0], c[1], t), Between(c[1], c[2], t), Between(c[2], c[3], t));
        var (e, f) = (Between(a, b, t), Between(b, d, t));
        var middle = Between(e, f, t);
        return ([c[0], a, e, middle], [middle, f, d, c[3]]);
    }

    static (double U, double V)[] Rounded(List<Span> run, double corner, double notch, double before, double after)
    {
        double top = run[0].A, bottom = run[^1].B, tail = double.IsPositiveInfinity(after) ? notch : corner;
        var p = new (double U, double V)[run.Count * 2 + 4];
        p[0] = (0, top - Math.Min(corner, (top - before) / 2));
        p[1] = (0, top);
        for (int i = 0; i < run.Count; i++) { p[2 + i * 2] = (run[i].W, run[i].A); p[3 + i * 2] = (run[i].W, run[i].B); }
        p[^2] = (0, bottom);
        p[^1] = (0, bottom + Math.Min(tail, (after - bottom) / 2));

        double Size(int i) => i == p.Length - 2 ? tail : corner;
        double VerticalReach(int i) // how far corner i reaches along its vertical side
        {
            int j = Math.Abs(p[i - 1].U - p[i].U) < 1e-6 ? i - 1 : i + 1;
            double l = Math.Abs(p[j].V - p[i].V);
            return j == 0 || j == p.Length - 1 ? l : Math.Min(Size(i), l / 2);
        }
        double Lean(int i) // for the step between corners i and i + 1
        {
            double r = Math.Min(VerticalReach(i), VerticalReach(i + 1)), half = Math.Abs(p[i + 1].U - p[i].U) / 2;
            return half < r ? (1 - Soft) * (r - half) : 0;
        }

        var c = new List<(double U, double V)>();
        for (int i = 1; i < p.Length - 1; i++)
        {
            var (pu, pv) = p[i - 1]; var (u, v) = p[i]; var (qu, qv) = p[i + 1];
            double la = Math.Abs(u - pu) + Math.Abs(v - pv), lb = Math.Abs(qu - u) + Math.Abs(qv - v);
            bool first = i == 1, last = i == p.Length - 2;
            double ra = first ? la : Math.Min(Size(i), la / 2);
            double rb = last ? lb : Math.Min(Size(i), lb / 2);
            int au = Math.Sign(pu - u), av = Math.Sign(pv - v), bu = Math.Sign(qu - u), bv = Math.Sign(qv - v);
            double h = 1 - (last && tail == notch ? Circle : Soft);
            double ta = au != 0 ? bv * Lean(i - 1) : 0, tb = bu != 0 ? av * Lean(i) : 0;
            c.Add((u + au * ra, v + av * ra));
            c.Add((u + au * ra * h, v + av * ra * h + ta));
            c.Add((u + bu * rb * h, v + bv * rb * h + tb));
            c.Add((u + bu * rb, v + bv * rb));
        }
        return [.. c];
    }
}
