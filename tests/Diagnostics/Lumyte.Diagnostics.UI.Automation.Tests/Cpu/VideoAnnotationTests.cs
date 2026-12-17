using System.Buffers.Binary;
using Lumyte.Diagnostics.UI.Automation.Client;
using Lumyte.Diagnostics.UI.Automation.Contracts;
using Xunit;

namespace Lumyte.Diagnostics.UI.Automation.Tests;

/// <summary>Checks safe subtitle generation, exact frame matching and nonuniform-DPI letterbox projection.</summary>
public sealed class VideoAnnotationTests
{
    /// <summary>Checks old bounds, recycled elements and different surfaces cannot become current highlights.</summary>
    [Fact]
    public void GeometryRequiresMatchingActualFrame()
    {
        var target = new UiRemoteExecutionTarget(Guid.NewGuid(), "12", new(10, 10, 30, 20), 100, 50);
        var frame = new UiRemoteFrameMetadata(target.SurfaceId, 100, 50, [target]);
        Assert.True(VideoAnnotationSession.Matches(frame, target));
        Assert.False(VideoAnnotationSession.Matches(frame, target with { ElementId = "13" }));
        Assert.False(VideoAnnotationSession.Matches(frame, target with { Bounds = new(11, 10, 30, 20) }));
        Assert.False(VideoAnnotationSession.Matches(frame, target with { SurfaceId = Guid.NewGuid() }));
        Assert.False(VideoAnnotationSession.Matches(frame, target with { ViewportWidth = 200 }));
        Assert.False(VideoAnnotationSession.Matches(frame, target with { Bounds = new(double.NaN, 10, 30, 20) }));
        Assert.Equal(new(20, 70, 60, 40), VideoAnnotationSession.Project(target.Bounds, frame, 200, 100, 200, 200));
        Assert.Equal(new(40, 20, 120, 40), VideoAnnotationSession.Project(target.Bounds, frame, 400, 100, 400, 100));
    }

    /// <summary>Checks readable labels cannot inject ASS commands, and typed text/printable keys never enter subtitles.</summary>
    [Fact]
    public void SubtitlesAreSanitizedAndPrivateByConstruction()
    {
        var options = new UiVideoRecordingOptions { Width = 200, Height = 200, Annotations = new() { Show = UiVideoAnnotationFeatures.ActionText | UiVideoAnnotationFeatures.TargetOutline | UiVideoAnnotationFeatures.ClickIndicator } };
        using var session = new VideoAnnotationSession(options, () => { });
        var target = new UiRemoteExecutionTarget(Guid.NewGuid(), "12", new(10, 10, 30, 20), 100, 50);
        var frame = new UiRemoteFrameMetadata(target.SurfaceId, 100, 50, [target]);
        byte[] png = Header(200, 100);
        session.RememberFrame(png, frame);
        session.Started("click", "保存");
        session.RecordFrame(png);
        session.Completed("click", "保存", "Succeeded", new(1, Guid.NewGuid(), Guid.NewGuid(), "click", "Succeeded", 0, [new(1, "pointer", "dispatched-down", string.Empty, string.Empty, new(20, 15), target)], null));
        session.RecordFrame(png);
        session.Completed("press", "入力欄", "Succeeded", new(1, Guid.NewGuid(), Guid.NewGuid(), "press", "Succeeded", 0, [new(1, "key", "dispatched-down", "secret-value", string.Empty, null, target)], null));
        session.RecordFrame(png);
        session.Started("fill", "公開{\\pos(99,99)}ラベル");
        session.RecordFrame(png);
        string path = Path.GetTempFileName();
        try
        {
            session.WriteAss(path);
            string ass = File.ReadAllText(path);
            Assert.Contains("文字入力（内容非表示）", ass);
            Assert.Contains("キー非表示", ass);
            Assert.DoesNotContain("secret-value", ass);
            Assert.Contains("\\p1", ass);
            Assert.Contains("公開｛＼pos(99,99)｝ラベル", ass);
            Assert.DoesNotContain("{\\pos(99,99)}", ass);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Checks missing actual-frame metadata produces text only rather than guessed geometry.</summary>
    [Fact]
    public void UnsupportedFrameMetadataFallsBackToTextOnly()
    {
        var options = new UiVideoRecordingOptions { Annotations = new() { Show = UiVideoAnnotationFeatures.ActionText | UiVideoAnnotationFeatures.TargetOutline | UiVideoAnnotationFeatures.ClickIndicator } };
        using var session = new VideoAnnotationSession(options, () => { });
        var target = new UiRemoteExecutionTarget(Guid.NewGuid(), "12", new(10, 10, 30, 20), 100, 50);
        byte[] png = Header(100, 50);
        session.RememberFrame(png, null);
        session.Completed("click", "保存", "Succeeded", new(1, Guid.NewGuid(), Guid.NewGuid(), "click", "Succeeded", 0, [new(1, "pointer", "dispatched-down", string.Empty, string.Empty, new(20, 15), target)], null));
        session.RecordFrame(png);
        string path = Path.GetTempFileName();
        try
        {
            session.WriteAss(path);
            string ass = File.ReadAllText(path);
            Assert.Contains("実行結果", ass);
            Assert.DoesNotContain("\\p1", ass);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Checks labels and presentation flags reject unbounded or invalid settings.</summary>
    [Fact]
    public void AnnotationSettingsAreBounded()
    {
        Assert.Throws<ArgumentException>(() => VideoAnnotationSession.ValidateLabel(new string('x', 129)));
        Assert.Throws<ArgumentException>(() => VideoAnnotationSession.ValidateLabel("line\nbreak"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new UiVideoAnnotationOptions { Show = (UiVideoAnnotationFeatures)128 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new UiVideoAnnotationOptions { ResultDisplayDuration = TimeSpan.Zero }.Validate());
    }

    /// <summary>Checks catch-up frames cannot display a result before the operator actually received it.</summary>
    [Fact]
    public void CompletionIsNeverBackdatedIntoCatchupFrames()
    {
        var clock = new Lumyte.UI.Automation.Tests.ManualClock();
        var options = new UiVideoRecordingOptions { FramesPerSecond = 10, Annotations = new() };
        using var session = new VideoAnnotationSession(options, () => { }, clock);
        byte[] png = Header(100, 50);
        session.RecordFrame(png);
        clock.Advance(TimeSpan.FromMilliseconds(250));
        session.Completed("click", "保存", "Succeeded", null);
        session.RecordFrame(png);
        session.RecordFrame(png);
        string path = Path.GetTempFileName();
        try
        {
            session.WriteAss(path);
            Assert.DoesNotContain("実行結果", File.ReadAllText(path));
            session.RecordFrame(png);
            session.WriteAss(path);
            Assert.Contains("実行結果", File.ReadAllText(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Checks observed movement is projected, bounded, released, and canceled without guessing frame geometry.</summary>
    [Fact]
    public void PointerTrailUsesObservedPositionsAndActualFrameMetadata()
    {
        var options = new UiVideoRecordingOptions { Width = 200, Height = 200, Annotations = new() { Show = UiVideoAnnotationFeatures.PointerTrail } };
        using var session = new VideoAnnotationSession(options, () => { });
        var target = new UiRemoteExecutionTarget(Guid.NewGuid(), "12", new(0, 0, 100, 50), 100, 50);
        byte[] png = Header(200, 100);
        session.ObservePointer(target, new(10, 10), UiVideoPointerPhase.Down);
        png = Header(200, 100);
        session.RememberFrame(png, new(target.SurfaceId, 100, 50, [target]));
        session.RecordFrame(png);
        session.ObservePointer(target, new(20, 15), UiVideoPointerPhase.Move);
        png = Header(200, 100);
        session.RememberFrame(png, new(target.SurfaceId, 100, 50, [target]));
        session.RecordFrame(png);
        session.ObservePointer(target, new(30, 20), UiVideoPointerPhase.Up);
        png = Header(200, 100);
        session.RememberFrame(png, new(target.SurfaceId, 100, 50, [target]));
        session.RecordFrame(png);
        session.ObservePointer(target, new(30, 20), UiVideoPointerPhase.Cancel);
        png = Header(200, 100);
        session.RememberFrame(png, new(target.SurfaceId, 100, 50, [target]));
        session.RecordFrame(png);
        string path = Path.GetTempFileName();
        try
        {
            session.WriteAss(path);
            string ass = File.ReadAllText(path);
            Assert.Contains("m 20.00 70.00 l", ass);
            Assert.Contains("40.00 80.00", ass);
            Assert.Contains("0080FF", ass);
            Assert.Contains("FFFF00", ass);
            Assert.DoesNotContain("0:00:00.10,0:00:00.13", ass);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Checks opt-in, finite input, and exact surface matching are required for pointer annotations.</summary>
    [Fact]
    public void PointerTrailRejectsInvalidInputAndHidesUnmatchedGeometry()
    {
        var target = new UiRemoteExecutionTarget(Guid.NewGuid(), "12", new(0, 0, 100, 50), 100, 50);
        using var disabled = new VideoAnnotationSession(new() { Annotations = new() }, () => { });
        Assert.Throws<InvalidOperationException>(() => disabled.ObservePointer(target, new(10, 10), UiVideoPointerPhase.Down));
        using var session = new VideoAnnotationSession(new() { Annotations = new() { Show = UiVideoAnnotationFeatures.PointerTrail } }, () => { });
        Assert.Throws<ArgumentException>(() => session.ObservePointer(target, new(double.NaN, 0), UiVideoPointerPhase.Move));
        Assert.Throws<ArgumentException>(() => session.ObservePointer(target, new(0, 0), (UiVideoPointerPhase)99));
        byte[] png = Header(200, 100);
        session.ObservePointer(target, new(10, 10), UiVideoPointerPhase.Down);
        session.RememberFrame(png, new(Guid.NewGuid(), 100, 50, [target]));
        session.RecordFrame(png);
        string path = Path.GetTempFileName();
        try
        {
            session.WriteAss(path);
            Assert.DoesNotContain("Dialogue:", File.ReadAllText(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Checks held screenshots retain their pointer instead of moving over old pixels.</summary>
    [Fact]
    public void RepeatedScreenshotKeepsItsCapturedPointer()
    {
        var options = new UiVideoRecordingOptions { Width = 200, Height = 100, Annotations = new() { Show = UiVideoAnnotationFeatures.PointerTrail } };
        using var session = new VideoAnnotationSession(options, () => { });
        var target = new UiRemoteExecutionTarget(Guid.NewGuid(), "12", new(0, 0, 100, 50), 100, 50);
        byte[] png = Header(200, 100);
        session.ObservePointer(target, new(10, 10), UiVideoPointerPhase.Down);
        session.RememberFrame(png, new(target.SurfaceId, 100, 50, [target]));
        session.RecordFrame(png);
        session.ObservePointer(target, new(80, 40), UiVideoPointerPhase.Move);
        session.RecordFrame(png);
        string path = Path.GetTempFileName();
        try
        {
            session.WriteAss(path);
            string ass = File.ReadAllText(path);
            Assert.Contains("m 20.00 20.00 l", ass);
            Assert.DoesNotContain("m 160.00 80.00", ass);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Checks unconsumed observations fail explicitly at the capacity limit.</summary>
    [Fact]
    public void PointerObservationQueueIsBounded()
    {
        using var session = new VideoAnnotationSession(new() { Annotations = new() { Show = UiVideoAnnotationFeatures.PointerTrail } }, () => { });
        var target = new UiRemoteExecutionTarget(Guid.NewGuid(), "12", new(0, 0, 100, 50), 100, 50);
        for (int i = 0; i < 4096; i++)
        {
            session.ObservePointer(target, new(10, 10), UiVideoPointerPhase.Move);
        }

        Assert.Throws<IOException>(() => session.ObservePointer(target, new(10, 10), UiVideoPointerPhase.Move));
    }

    /// <summary>Checks geometry changes clear old trails without releasing a pressed pointer.</summary>
    /// <param name="viewportChanges">Whether the viewport rather than the bounds changes.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PointerMovePreservesPressAcrossGeometryChanges(bool viewportChanges)
    {
        var options = new UiVideoRecordingOptions { Width = 200, Height = 100, Annotations = new() { Show = UiVideoAnnotationFeatures.PointerTrail } };
        using var session = new VideoAnnotationSession(options, () => { });
        var target = new UiRemoteExecutionTarget(Guid.NewGuid(), "12", new(0, 0, 100, 50), 100, 50);
        Capture(target, new(10, 10), UiVideoPointerPhase.Down);
        Capture(target, new(15, 12), UiVideoPointerPhase.Move);
        UiRemoteExecutionTarget changed = viewportChanges ? target with { ViewportWidth = 200, ViewportHeight = 100 } : target with { Bounds = new(5, 5, 80, 40) };
        Capture(changed, new(20, 20), UiVideoPointerPhase.Move);
        string first = LastDrawing();
        Assert.Contains("1c&H0080FF", first);
        Assert.DoesNotContain("1a&HFF&", first);
        Capture(changed, new(30, 25), UiVideoPointerPhase.Move);
        string trail = ReadAss().Split(Environment.NewLine).Last(line => line.Contains("1a&HFF&", StringComparison.Ordinal));
        Assert.Contains(viewportChanges ? "m 20.00 20.00 l 30.00 25.00" : "m 40.00 40.00 l 60.00 50.00", trail);
        Capture(changed, new(30, 25), UiVideoPointerPhase.Up);
        Assert.Contains("1c&HFFFF00", LastDrawing());
        Capture(changed, new(30, 25), UiVideoPointerPhase.Cancel);
        Capture(changed, new(35, 25), UiVideoPointerPhase.Move);
        Assert.Contains("1c&HFFFF00", LastDrawing());

        void Capture(UiRemoteExecutionTarget geometry, UiRemotePoint point, UiVideoPointerPhase phase)
        {
            session.ObservePointer(geometry, point, phase);
            byte[] png = Header(200, 100);
            session.RememberFrame(png, new(geometry.SurfaceId, geometry.ViewportWidth, geometry.ViewportHeight, [geometry]));
            session.RecordFrame(png);
        }

        string LastDrawing() => ReadAss().Split(Environment.NewLine).Last(line => line.StartsWith("Dialogue:", StringComparison.Ordinal));

        string ReadAss()
        {
            string path = Path.GetTempFileName();
            try
            {
                session.WriteAss(path);
                return File.ReadAllText(path);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    private static byte[] Header(uint width, uint height)
    {
        byte[] png = new byte[24];
        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }.CopyTo(png, 0);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16), width);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20), height);
        return png;
    }
}
