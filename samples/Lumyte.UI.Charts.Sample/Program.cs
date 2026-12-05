using Lumyte.Graphics.Drawing2D;
using Lumyte.Signals;
using Lumyte.UI;
using Lumyte.UI.Charts;
using static Lumyte.UI.Charts.Compose;
using static Lumyte.UI.Compose;

DateTimeOffset start = DateTimeOffset.UnixEpoch;
var bounds = Signal.Create(new TimeSeriesViewport(start, start.AddMinutes(1), 0, 100));
TimeSeriesPoint[] points = Enumerable.Range(0, 61).Select(i =>
    new TimeSeriesPoint(start.AddSeconds(i), i is >= 25 and <= 30 ? null : 50 + (30 * Math.Sin(i / 5d)))).ToArray();
var cpu = new TimeSeries("cpu", "CPU (%)", points, new(0.2f, 0.6f, 1, 1));
var memory = new TimeSeries("memory", "Memory (%)", points.Select(p => p with { Value = p.Value / 2 }), new(0.2f, 0.8f, 0.4f, 1));
using var surface = new UiSurface(Wrap(spacing: 12, runSpacing: 12)[
    TimeSeriesChart(viewport: bounds, series: new[] { cpu, memory }, width: 300, height: 160, automationName: "CPU and memory", testId: "combined"),
    TimeSeriesChart(viewport: bounds, series: new[] { cpu }, width: 300, height: 160, automationName: "CPU", testId: "cpu")]);
surface.SetViewport(new(640, 400));
surface.UpdateLayout();
UiElement first = surface.RootElement.Children[0];
UiElement second = surface.RootElement.Children[1];
float wideY = second.Bounds.Y;
surface.SetViewport(new(320, 400));
surface.UpdateLayout();
if (second.Bounds.Y <= wideY)
{
    throw new InvalidOperationException("Existing Wrap did not move the second plot to the next row.");
}

bounds.Value = new(start.AddSeconds(30), start.AddMinutes(1), 0, 100);
surface.UpdateLayout();
if (!ReferenceEquals(first, surface.RootElement.Children[0]))
{
    throw new InvalidOperationException("Shared range update replaced the mounted plot.");
}

var canvas = new Canvas2D();
canvas.Begin();
surface.Record(canvas);
int count = canvas.End().Count;
if (count == 0)
{
    throw new InvalidOperationException("No chart lines were recorded.");
}

using UiDrawingScene2D scene = surface.CreateDrawingScene();
scene.Update();
scene.Update();
if (scene.LastRecordingCount != 0)
{
    throw new InvalidOperationException("Unchanged chart content was re-recorded.");
}

Console.WriteLine($"Charts CPU scenario passed: Wrap reflow, shared Signal range, missing interval, {count} line commands and unchanged retained reuse.");
