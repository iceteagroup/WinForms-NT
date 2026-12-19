// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace System.Windows.Forms.Animation;

/// <summary>Where the jumps of a <see cref="Easing.Steps(int, StepPosition)"/> function happen (CSS <c>steps()</c>).</summary>
public enum StepPosition
{
    /// <summary>The first jump happens when the animation begins (<c>jump-start</c>, <c>start</c>).</summary>
    JumpStart,

    /// <summary>The last jump happens when the animation ends (<c>jump-end</c>, <c>end</c>; the default).</summary>
    JumpEnd,

    /// <summary>No jump at either end: the first step holds 0, the last holds 1 (<c>jump-none</c>).</summary>
    JumpNone,

    /// <summary>A jump at both ends (<c>jump-both</c>).</summary>
    JumpBoth,
}

/// <summary>
///  A timing function: maps the progress of an animation (0 to 1) to the progress of its values, like the CSS
///  <c>&lt;easing-function&gt;</c>. Immutable; the predefined functions are shared instances.
/// </summary>
/// <remarks>
///  <see cref="CubicBezier"/> solves x(t) = progress with Newton's method and falls back to bisection, as browsers do
///  (the WebKit/Chromium <c>UnitBezier</c>), so <c>ease</c>, <c>ease-in</c>, <c>ease-out</c> and
///  <c>ease-in-out</c> give the values of a browser to within 1e-6.
/// </remarks>
public abstract class Easing
{
    private protected Easing()
    {
    }

    /// <summary><c>linear</c>: the identity.</summary>
    public static Easing Linear { get; } = new LinearEasing();

    /// <summary><c>ease</c>: <c>cubic-bezier(0.25, 0.1, 0.25, 1)</c> (the CSS default).</summary>
    public static Easing Ease { get; } = new CubicBezierEasing(0.25, 0.1, 0.25, 1, "ease");

    /// <summary><c>ease-in</c>: <c>cubic-bezier(0.42, 0, 1, 1)</c>.</summary>
    public static Easing EaseIn { get; } = new CubicBezierEasing(0.42, 0, 1, 1, "ease-in");

    /// <summary><c>ease-out</c>: <c>cubic-bezier(0, 0, 0.58, 1)</c>.</summary>
    public static Easing EaseOut { get; } = new CubicBezierEasing(0, 0, 0.58, 1, "ease-out");

    /// <summary><c>ease-in-out</c>: <c>cubic-bezier(0.42, 0, 0.58, 1)</c>.</summary>
    public static Easing EaseInOut { get; } = new CubicBezierEasing(0.42, 0, 0.58, 1, "ease-in-out");

    /// <summary>
    ///  <c>cubic-bezier(x1, y1, x2, y2)</c>: the curve from (0, 0) to (1, 1) with the control points (x1, y1) and
    ///  (x2, y2). <paramref name="x1"/> and <paramref name="x2"/> must be in [0, 1]; the y values may overshoot.
    /// </summary>
    public static Easing CubicBezier(double x1, double y1, double x2, double y2)
    {
        if (x1 is < 0 or > 1 || x2 is < 0 or > 1 || !double.IsFinite(y1) || !double.IsFinite(y2))
        {
            throw new ArgumentOutOfRangeException(nameof(x1), "The x coordinates of a cubic Bézier easing must be between 0 and 1.");
        }

        return new CubicBezierEasing(x1, y1, x2, y2, null);
    }

    /// <summary><c>steps(n, position)</c>: a staircase of <paramref name="count"/> equal intervals.</summary>
    public static Easing Steps(int count, StepPosition position = StepPosition.JumpEnd)
    {
        if (count < 1 || (position == StepPosition.JumpNone && count < 2))
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }

        return new StepsEasing(count, position);
    }

    /// <summary>
    ///  A damped spring (WinForms-NT extension, not CSS): the response of a mass of 1 on a spring of
    ///  <paramref name="stiffness"/> with <paramref name="damping"/>, starting at rest, normalized to the duration of the
    ///  animation (the curve is settled at 1 at the end). An underdamped spring overshoots, like a pop.
    /// </summary>
    /// <param name="stiffness">The spring constant (100 to 1000 are typical; the default 170 is react-spring's "default").</param>
    /// <param name="damping">The damping (26 critically damps 170; lower values bounce).</param>
    public static Easing Spring(double stiffness = 170, double damping = 15)
    {
        if (stiffness <= 0 || damping < 0 || !double.IsFinite(stiffness) || !double.IsFinite(damping))
        {
            throw new ArgumentOutOfRangeException(nameof(stiffness));
        }

        return new SpringEasing(stiffness, damping);
    }

    /// <summary>The output progress for <paramref name="progress"/> (0 to 1; values outside are clamped by most functions).</summary>
    public abstract double Evaluate(double progress);

    /// <summary>
    ///  Parses a CSS easing function: <c>linear</c>, <c>ease</c>, <c>ease-in</c>, <c>ease-out</c>,
    ///  <c>ease-in-out</c>, <c>step-start</c>, <c>step-end</c>, <c>cubic-bezier(x1, y1, x2, y2)</c>,
    ///  <c>steps(n[, position])</c> and the extension <c>spring([stiffness[, damping]])</c>.
    /// </summary>
    public static Easing Parse(string text)
        => TryParse(text, out Easing? easing) ? easing : throw new FormatException($"'{text}' is not an easing function.");

    /// <summary>Parses a CSS easing function (see <see cref="Parse(string)"/>).</summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out Easing? easing)
    {
        easing = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string s = text.Trim().ToLowerInvariant();
        switch (s)
        {
            case "linear":
                easing = Linear;
                return true;
            case "ease":
                easing = Ease;
                return true;
            case "ease-in":
                easing = EaseIn;
                return true;
            case "ease-out":
                easing = EaseOut;
                return true;
            case "ease-in-out":
                easing = EaseInOut;
                return true;
            case "step-start":
                easing = Steps(1, StepPosition.JumpStart);
                return true;
            case "step-end":
                easing = Steps(1, StepPosition.JumpEnd);
                return true;
        }

        int open = s.IndexOf('(');
        if (open <= 0 || !s.EndsWith(')'))
        {
            return false;
        }

        string name = s[..open].Trim();
        string[] args = s[(open + 1)..^1].Split(',', StringSplitOptions.TrimEntries);
        try
        {
            switch (name)
            {
                case "cubic-bezier" when args.Length == 4:
                    double[] v = new double[4];
                    for (int i = 0; i < 4; i++)
                    {
                        if (!double.TryParse(args[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]))
                        {
                            return false;
                        }
                    }

                    easing = CubicBezier(v[0], v[1], v[2], v[3]);
                    return true;
                case "steps" when args.Length is 1 or 2:
                    if (!int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int count))
                    {
                        return false;
                    }

                    StepPosition position = StepPosition.JumpEnd;
                    if (args.Length == 2)
                    {
                        switch (args[1])
                        {
                            case "jump-start" or "start":
                                position = StepPosition.JumpStart;
                                break;
                            case "jump-end" or "end":
                                position = StepPosition.JumpEnd;
                                break;
                            case "jump-none":
                                position = StepPosition.JumpNone;
                                break;
                            case "jump-both":
                                position = StepPosition.JumpBoth;
                                break;
                            default:
                                return false;
                        }
                    }

                    easing = Steps(count, position);
                    return true;
                case "spring":
                    double stiffness = 170, damping = 15;
                    if (args.Length >= 1 && args[0].Length > 0 && !double.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out stiffness))
                    {
                        return false;
                    }

                    if (args.Length >= 2 && !double.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out damping))
                    {
                        return false;
                    }

                    easing = Spring(stiffness, damping);
                    return true;
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }

        return false;
    }

    private sealed class LinearEasing : Easing
    {
        public override double Evaluate(double progress) => progress;

        public override string ToString() => "linear";
    }

    /// <summary>The cubic Bézier timing function, solved like WebKit's and Chromium's UnitBezier.</summary>
    private sealed class CubicBezierEasing : Easing
    {
        private const double Epsilon = 1e-7;
        private readonly double _ax, _bx, _cx, _ay, _by, _cy;
        private readonly double _x1, _y1, _x2, _y2;
        private readonly string? _name;

        internal CubicBezierEasing(double x1, double y1, double x2, double y2, string? name)
        {
            (_x1, _y1, _x2, _y2, _name) = (x1, y1, x2, y2, name);
            _cx = 3.0 * x1;
            _bx = (3.0 * (x2 - x1)) - _cx;
            _ax = 1.0 - _cx - _bx;
            _cy = 3.0 * y1;
            _by = (3.0 * (y2 - y1)) - _cy;
            _ay = 1.0 - _cy - _by;
        }

        private double SampleX(double t) => ((((_ax * t) + _bx) * t) + _cx) * t;

        private double SampleY(double t) => ((((_ay * t) + _by) * t) + _cy) * t;

        private double SampleDerivativeX(double t) => (((3.0 * _ax * t) + (2.0 * _bx)) * t) + _cx;

        /// <summary>The parameter t with x(t) = <paramref name="x"/>: Newton's method, then bisection.</summary>
        internal double SolveX(double x)
        {
            double t = x;
            for (int i = 0; i < 8; i++)
            {
                double error = SampleX(t) - x;
                if (Math.Abs(error) < Epsilon)
                {
                    return t;
                }

                double derivative = SampleDerivativeX(t);
                if (Math.Abs(derivative) < 1e-6)
                {
                    break;
                }

                t -= error / derivative;
            }

            double lo = 0, hi = 1;
            t = x;
            while (lo < hi)
            {
                double value = SampleX(t);
                if (Math.Abs(value - x) < Epsilon)
                {
                    return t;
                }

                if (x > value)
                {
                    lo = t;
                }
                else
                {
                    hi = t;
                }

                t = ((hi - lo) / 2) + lo;
                if (hi - lo < 1e-12)
                {
                    break;
                }
            }

            return t;
        }

        public override double Evaluate(double progress)
        {
            // Outside [0, 1] (an iteration count of 0, a negative delay with backwards fill): extrapolate along the end
            // tangents, as the CSS specification does.
            if (progress <= 0)
            {
                double slope = _x1 > 0 ? _y1 / _x1 : _y2 != 0 && _x2 > 0 ? _y2 / _x2 : 0;
                return progress == 0 ? 0 : slope * progress;
            }

            if (progress >= 1)
            {
                double slope = _x2 < 1 ? (_y2 - 1) / (_x2 - 1) : _y1 != 1 && _x1 < 1 ? (_y1 - 1) / (_x1 - 1) : 0;
                return progress == 1 ? 1 : 1 + (slope * (progress - 1));
            }

            return SampleY(SolveX(progress));
        }

        public override string ToString()
            => _name ?? string.Create(CultureInfo.InvariantCulture, $"cubic-bezier({_x1}, {_y1}, {_x2}, {_y2})");
    }

    private sealed class StepsEasing : Easing
    {
        private readonly int _count;
        private readonly StepPosition _position;

        internal StepsEasing(int count, StepPosition position) => (_count, _position) = (count, position);

        public override double Evaluate(double progress)
        {
            // CSS Easing Functions Level 1, 2.3 (step easing functions), with the "before flag" left out.
            double step = Math.Floor(progress * _count);
            if (_position is StepPosition.JumpStart or StepPosition.JumpBoth)
            {
                step++;
            }

            if (progress >= 0 && step < 0)
            {
                step = 0;
            }

            int jumps = _position switch
            {
                StepPosition.JumpNone => _count - 1,
                StepPosition.JumpBoth => _count + 1,
                _ => _count,
            };

            if (progress <= 1 && step > jumps)
            {
                step = jumps;
            }

            return step / jumps;
        }

        public override string ToString()
            => string.Create(CultureInfo.InvariantCulture, $"steps({_count}, {_position switch
            {
                StepPosition.JumpStart => "jump-start",
                StepPosition.JumpNone => "jump-none",
                StepPosition.JumpBoth => "jump-both",
                _ => "jump-end",
            }})");
    }

    /// <summary>A damped harmonic oscillator from 0 to 1 over a fixed span of its own time, ended at exactly 1.</summary>
    private sealed class SpringEasing : Easing
    {
        private readonly double _stiffness;
        private readonly double _damping;
        private readonly double _span;

        internal SpringEasing(double stiffness, double damping)
        {
            (_stiffness, _damping) = (stiffness, damping);

            // The time (seconds of the spring) after which the displacement stays within 0.1 %: the envelope
            // e^(-zeta w0 t) < 0.001. Clamped so that a very soft spring still ends.
            double w0 = Math.Sqrt(stiffness);
            double zeta = damping / (2 * w0);
            double decay = zeta < 1 ? zeta * w0 : w0 * (zeta - Math.Sqrt(Math.Max(0, (zeta * zeta) - 1)));
            _span = Math.Clamp(Math.Log(1000) / Math.Max(1e-3, decay), 0.05, 10);
        }

        private double Displacement(double t)
        {
            double w0 = Math.Sqrt(_stiffness);
            double zeta = _damping / (2 * w0);
            if (zeta < 1)
            {
                double wd = w0 * Math.Sqrt(1 - (zeta * zeta));
                return Math.Exp(-zeta * w0 * t) * (Math.Cos(wd * t) + (zeta * w0 / wd * Math.Sin(wd * t)));
            }

            if (zeta == 1)
            {
                return Math.Exp(-w0 * t) * (1 + (w0 * t));
            }

            double s = w0 * Math.Sqrt((zeta * zeta) - 1);
            double r1 = (-zeta * w0) + s;
            double r2 = (-zeta * w0) - s;
            return ((r1 * Math.Exp(r2 * t)) - (r2 * Math.Exp(r1 * t))) / (r1 - r2);
        }

        public override double Evaluate(double progress)
        {
            if (progress <= 0)
            {
                return 0;
            }

            if (progress >= 1)
            {
                return 1;
            }

            // Ends exactly at 1: the remaining displacement at the end of the span is faded out linearly.
            double end = Displacement(_span);
            return 1 - (Displacement(progress * _span) - (end * progress));
        }

        public override string ToString()
            => string.Create(CultureInfo.InvariantCulture, $"spring({_stiffness}, {_damping})");
    }
}
