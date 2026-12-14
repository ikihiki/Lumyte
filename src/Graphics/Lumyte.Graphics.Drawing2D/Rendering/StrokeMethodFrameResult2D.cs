namespace Lumyte.Graphics.Drawing2D;

internal sealed record StrokeMethodFrameResult2D(byte[] Pixels, double PrepareMilliseconds, double RecordSubmitWaitMilliseconds, double FrameMilliseconds, double ReadbackMilliseconds, long UploadBytes, long AllocatedBytes, int Shapes, int Primitives, int Strips, int AtlasPages, StrokePreparationProfile2D Preparation, double CommonPrepareMilliseconds, double RecordMilliseconds, double SubmitWaitMilliseconds);
