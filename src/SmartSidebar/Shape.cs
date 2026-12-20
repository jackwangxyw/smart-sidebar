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
    /// joint leans over and the pair becomes one long S. The very last fillet is a true quarter circle of
    /// radius <paramref name="notch"/>, because the gear nests in it.
    /// </summary>
    public static void Outline(List<List<Span>> runs, double corner, double fillet, double notch, Func<double, double> toX, IPath path)
    {
        for (int n = 0; n < runs.Count; n++)
        {
            var run = runs[n];
            bool lastRun = n + 1 == runs.Count;
            double top = run[0].A, bottom = run[^1].B;
            double above = n > 0 ? (top - runs[n - 1][^1].B) / 2 : double.PositiveInfinity;
            double below = lastRun ? double.PositiveInfinity : (runs[n + 1][0].A - bottom) / 2;
            double tail = lastRun ? notch : fillet;

            var p = new (double U, double V)[run.Count * 2 + 4];
            p[0] = (0, top - Math.Min(fillet, above));
            p[1] = (0, top);
            for (int i = 0; i < run.Count; i++) { p[2 + i * 2] = (run[i].W, run[i].A); p[3 + i * 2] = (run[i].W, run[i].B); }
            p[^2] = (0, bottom);
            p[^1] = (0, bottom + Math.Min(tail, below));

            double Size(int i) => i == 1 ? fillet : i == p.Length - 2 ? tail : corner;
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

            path.Move(toX(p[0].U), p[0].V);
            for (int i = 1; i < p.Length - 1; i++)
            {
                var (pu, pv) = p[i - 1]; var (u, v) = p[i]; var (qu, qv) = p[i + 1];
                double la = Math.Abs(u - pu) + Math.Abs(v - pv), lb = Math.Abs(qu - u) + Math.Abs(qv - v);
                if (la < 0.001 && lb < 0.001) continue;
                bool first = i == 1, last = i == p.Length - 2;
                double ra = first ? la : Math.Min(Size(i), la / 2);
                double rb = last ? lb : Math.Min(Size(i), lb / 2);
                int au = Math.Sign(pu - u), av = Math.Sign(pv - v), bu = Math.Sign(qu - u), bv = Math.Sign(qv - v);
                double h = 1 - (last && tail == notch ? Circle : Soft);
                double ta = au != 0 ? bv * Lean(i - 1) : 0, tb = bu != 0 ? av * Lean(i) : 0;
                path.Line(toX(u + au * ra), v + av * ra);
                path.Curve(toX(u + au * ra * h), v + av * ra * h + ta,
                           toX(u + bu * rb * h), v + bv * rb * h + tb,
                           toX(u + bu * rb), v + bv * rb);
            }
            path.Close();
        }
    }
}
