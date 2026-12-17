using System;
using System.Windows;

namespace Relay
{
    internal static class DesktopPacking
    {
        // Work in physical pixels on one monitor. All three slots stay in
        // MINI / weather / notes order, including empty slots on other screens.
        internal static Rect[] Arrange(Rect work, Rect[] desired, int last, double scale)
        {
            if (work.IsEmpty || work.Width < 1 || work.Height < 1)
                return new[] { Rect.Empty, Rect.Empty, Rect.Empty };
            var goal = (Rect[])desired.Clone();
            bool fits = true;
            for (int i = 0; i < 3; i++)
            {
                if (goal[i].IsEmpty) continue;
                goal[i].X = Clamp(goal[i].X, work.Left, work.Right - goal[i].Width);
                goal[i].Y = Clamp(goal[i].Y, work.Top, work.Bottom - goal[i].Height);
                if (!work.Contains(goal[i])) fits = false;
                for (int j = 0; j < i; j++)
                    if (goal[i].IntersectsWith(goal[j])) fits = false;
            }
            if (fits) return goal;

            // Move a newly shown, reset or dropped window last. On a screen
            // change protect MINI and any card already clear of the others.
            int[] order = { 0, 1, 2 };
            if (last == 0) order = new[] { 1, 2, 0 };
            else if (last == 1 || (last < 0 && goal[0].IntersectsWith(goal[1]) &&
                !goal[0].IntersectsWith(goal[2]) && !goal[1].IntersectsWith(goal[2])))
                order = new[] { 0, 2, 1 };

            double gap = Math.Min(Math.Max(work.Width, work.Height), Math.Max(1, Math.Round(8 * scale)));
            Rect[] best = null;
            foreach (double margin in new[] { gap, 1, 0 })
            {
                var result = Fit(work, goal, order, margin);
                if (result == null) continue;
                if (best == null || FixedPrefix(result, goal, order) > FixedPrefix(best, goal, order)) best = result;
                if (FixedPrefix(best, goal, order) >= 2) return best;
            }
            if (best != null) return best;

            // Only shrink when even edge-to-edge placement is impossible.
            // Share the reduction with MINI if cards alone would become tiny.
            bool all = Fit(work, Resize(goal, .5, false), order, gap) == null;
            double low = 0, high = 1;
            var smallest = Resize(goal, 0, all);
            while ((best = Fit(work, smallest, order, gap)) == null)
            {
                if (gap == 0) return new[] { Rect.Empty, Rect.Empty, Rect.Empty };
                gap = Math.Floor(gap / 2);
            }
            for (int i = 0; i < 12; i++)
            {
                double factor = (low + high) / 2;
                var result = Fit(work, Resize(goal, factor, all), order, gap);
                if (result == null) high = factor;
                else { low = factor; best = result; }
            }
            return best;
        }

        private static Rect[] Resize(Rect[] goal, double factor, bool all)
        {
            var copy = (Rect[])goal.Clone();
            for (int i = all ? 0 : 1; i < 3; i++)
            {
                if (copy[i].IsEmpty) continue;
                copy[i].Width = Math.Max(1, Math.Round(copy[i].Width * factor));
                copy[i].Height = Math.Max(1, Math.Round(copy[i].Height * factor));
            }
            return copy;
        }

        private static double Clamp(double x, double min, double max)
        {
            return Math.Max(min, Math.Min(max, Math.Round(x)));
        }

        private static int FixedPrefix(Rect[] positions, Rect[] goal, int[] order)
        {
            for (int i = 0; i < 3; i++)
                if (positions[order[i]] != goal[order[i]]) return i;
            return 3;
        }

        // Each pair can be separated left, right, above or below. Testing
        // 4^3 possibilities also finds arrangements a greedy move would miss.
        private static Rect[] Fit(Rect work, Rect[] goal, int[] order, double gap)
        {
            var trial = (Rect[])goal.Clone();
            var margins = new double[3];
            for (int i = 0; i < 3; i++)
            {
                var a = goal[i];
                var b = goal[(i + 1) % 3];
                if (a.IsEmpty) continue;
                if (a.Width > work.Width || a.Height > work.Height) return null;
                if (b.IsEmpty) continue;
                // Preserve intentional spacing even if narrower than our gap.
                double dx = Math.Max(a.Left - b.Right, b.Left - a.Right);
                double dy = Math.Max(a.Top - b.Bottom, b.Top - a.Bottom);
                margins[i] = a.IntersectsWith(b) ? gap : Math.Min(gap, Math.Max(dx, dy));
            }
            Rect[] best = null;
            var lo = new double[3];
            var hi = new double[3];
            for (int mask = 0; mask < 64; mask++)
            {
                if (!Axis(work, trial, goal, order, margins, mask, false, lo, hi) ||
                    !Axis(work, trial, goal, order, margins, mask, true, lo, hi)) continue;
                if (best != null)
                {
                    double delta = 0;
                    foreach (int i in order)
                    {
                        if (trial[i].IsEmpty) continue;
                        delta = (trial[i].TopLeft - goal[i].TopLeft).LengthSquared -
                                (best[i].TopLeft - goal[i].TopLeft).LengthSquared;
                        if (delta != 0) break;
                    }
                    if (delta >= 0) continue;
                }
                if (best == null) best = new Rect[3];
                trial.CopyTo(best, 0);
                if (FixedPrefix(best, goal, order) == 3) break;
            }
            return best;
        }

        // A direction fixes a lower bound for the second window and an
        // upper bound for the first. There are at most two edges in a path.
        // Lock the closest feasible coordinate in priority order.
        private static bool Axis(Rect work, Rect[] trial, Rect[] goal, int[] order,
            double[] margins, int mask, bool y, double[] lo, double[] hi)
        {
            for (int i = 0; i < 3; i++)
            {
                lo[i] = y ? work.Top : work.Left;
                hi[i] = y ? work.Bottom - goal[i].Height : work.Right - goal[i].Width;
            }
            foreach (int index in order)
            {
                if (goal[index].IsEmpty) continue;
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0, bits = mask; i < 3; i++, bits >>= 2)
                    {
                        // Two bits per pair (0,1), (1,2), (2,0): axis and direction.
                        if ((bits & 2) != (y ? 2 : 0)) continue;
                        int a = i, b = (i + 1) % 3;
                        if (goal[a].IsEmpty || goal[b].IsEmpty) continue;
                        if ((bits & 1) != 0) { a = b; b = i; }
                        double distance = (y ? goal[a].Height : goal[a].Width) + margins[i];
                        lo[b] = Math.Max(lo[b], lo[a] + distance);
                        hi[a] = Math.Min(hi[a], hi[b] - distance);
                        if (lo[b] > hi[b] || lo[a] > hi[a]) return false;
                    }
                }
                double value = Clamp(y ? goal[index].Y : goal[index].X, lo[index], hi[index]);
                lo[index] = hi[index] = value;
                if (y) trial[index].Y = value;
                else trial[index].X = value;
            }
            return true;
        }
    }
}
