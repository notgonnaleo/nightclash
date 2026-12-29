using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Nightclash.Launcher.Controls;

/// <summary>
/// The animated background: the closing circle of the Night's Tide over rings, with embers rising.
/// </summary>
public class NightBackdrop : Control
{
    private static readonly IBrush NightBrush = Brush.Parse("#090A0C");
    private static readonly IPen FaintRingPen = new Pen(Brush.Parse("#10E9E4D8"), 1);
    private static readonly IPen GoldRingPen = new Pen(Brush.Parse("#38D6B878"), 1);
    private static readonly IBrush DashBrush = Brush.Parse("#29D6B878");

    private static readonly IBrush GlowBrush = new RadialGradientBrush
    {
        Center = new RelativePoint(0.72, 0.42, RelativeUnit.Relative),
        GradientOrigin = new RelativePoint(0.72, 0.42, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(0.6, RelativeUnit.Relative),
        GradientStops = [new GradientStop(Color.Parse("#16222B"), 0), new GradientStop(Color.Parse("#090A0C"), 1)],
    };

    // Darker on the left, behind the texts.
    private static readonly IBrush LeftShadeBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
        GradientStops =
        [
            new GradientStop(Color.Parse("#EB050709"), 0),
            new GradientStop(Color.Parse("#8C07090C"), 0.38),
            new GradientStop(Color.Parse("#0007090C"), 0.62),
        ],
    };

    private static readonly IBrush BottomShadeBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        GradientStops =
        [
            new GradientStop(Color.Parse("#F5060709"), 0),
            new GradientStop(Color.Parse("#66060709"), 0.18),
            new GradientStop(Color.Parse("#00060709"), 0.34),
        ],
    };

    private readonly Random random = new();
    private readonly Stopwatch clock = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly List<Ember> embers = [];
    private TimeSpan lastFrame;

    public NightBackdrop()
    {
        IsHitTestVisible = false;
        timer.Tick += (_, _) => InvalidateVisual();
    }

    /// <summary>
    /// Starts the animation, or goes on from where Stop left it. It starts by itself when the window opens.
    /// </summary>
    public void Play()
    {
        clock.Start();
        timer.Start();
    }

    /// <summary>
    /// Freezes the animation: the last frame stays on screen.
    /// </summary>
    public void Stop()
    {
        clock.Stop();
        timer.Stop();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Play();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Stop();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        double seconds = Math.Min((clock.Elapsed - lastFrame).TotalSeconds, 0.1);
        lastFrame = clock.Elapsed;

        var area = new Rect(Bounds.Size);
        context.FillRectangle(NightBrush, area);
        context.FillRectangle(GlowBrush, area);
        DrawRings(context);
        DrawEmbers(context, seconds);
        context.FillRectangle(LeftShadeBrush, area);
        context.FillRectangle(BottomShadeBrush, area);
    }

    private void DrawRings(DrawingContext context)
    {
        const double TideSeconds = 26;
        const double DashTurnSeconds = 240;
        const double DashRadius = 328;

        var center = new Point(Bounds.Width * 0.705, Bounds.Height * 0.46);
        context.DrawEllipse(null, FaintRingPen, center, 393, 393);
        context.DrawEllipse(null, FaintRingPen, center, 246, 246);
        context.DrawEllipse(null, GoldRingPen, center, 156, 156);

        double dashOffset = -clock.Elapsed.TotalSeconds / DashTurnSeconds * Math.Tau * DashRadius;
        var dashPen = new Pen(DashBrush, 1, new DashStyle([2, 9], dashOffset));
        context.DrawEllipse(null, dashPen, center, DashRadius, DashRadius);

        // The tide closes in and fades out, over and over.
        double phase = clock.Elapsed.TotalSeconds % TideSeconds / TideSeconds;
        double eased = phase * phase * (3 - 2 * phase);
        double radius = 385.4 * (1.06 - 0.64 * eased);
        double opacity = Math.Min(1, phase / 0.12) * Math.Min(1, (1 - phase) / 0.2);
        var tideBrush = new SolidColorBrush(Color.FromArgb((byte)(115 * Math.Max(0, opacity)), 145, 185, 201));
        context.DrawEllipse(null, new Pen(tideBrush, 1.5), center, radius, radius);
    }

    private void DrawEmbers(DrawingContext context, double seconds)
    {
        const int EmberCount = 46;

        while (embers.Count < EmberCount)
        {
            embers.Add(GetNewEmber(Bounds.Height * random.NextDouble()));
        }

        double frames = seconds * 60; // the speeds are per frame of a 60 fps screen
        for (int i = 0; i < embers.Count; i++)
        {
            Ember ember = embers[i];
            ember.Y -= ember.SpeedY * frames;
            ember.Phase += 0.02 * frames;
            ember.X += (ember.SpeedX + Math.Sin(ember.Phase) * 0.2) * frames;
            if (ember.Y < -10)
            {
                ember = GetNewEmber(Bounds.Height + 10);
                embers[i] = ember;
            }

            double fade = Math.Clamp(ember.Y / (Bounds.Height * 0.5), 0, 1);
            byte alpha = (byte)(ember.Opacity * fade * 255);
            var position = new Point(ember.X, ember.Y);
            var halo = new SolidColorBrush(Color.FromArgb((byte)(alpha * 0.12), 214, 184, 120));
            var core = new SolidColorBrush(Color.FromArgb(alpha, 234, (byte)(180 + ember.Radius * 20), 120));
            context.DrawEllipse(halo, null, position, ember.Radius * 3, ember.Radius * 3);
            context.DrawEllipse(core, null, position, ember.Radius, ember.Radius);
        }
    }

    private Ember GetNewEmber(double y)
    {
        return new Ember
        {
            X = random.NextDouble() * Bounds.Width,
            Y = y,
            Radius = random.NextDouble() * 1.6 + 0.4,
            SpeedY = random.NextDouble() * 0.35 + 0.12,
            SpeedX = (random.NextDouble() - 0.5) * 0.15,
            Opacity = random.NextDouble() * 0.6 + 0.2,
            Phase = random.NextDouble() * Math.Tau,
        };
    }

    private sealed class Ember
    {
        public double X { get; set; }
        public double Y { get; set; }
        /// <summary>
        /// Where it is in its sway from side to side.
        /// </summary>
        public double Phase { get; set; }
        public double Radius { get; init; }
        public double SpeedX { get; init; }
        public double SpeedY { get; init; }
        public double Opacity { get; init; }
    }
}
