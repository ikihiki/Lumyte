namespace Lumyte.Graphics.Drawing2D;

internal sealed record FillMethodFrame2D(byte[] Pixels, double PrepareMilliseconds, double RecordMilliseconds, double SubmitWaitMilliseconds, double FrameMilliseconds, long UploadBytes, long DataBytes, long ScratchBytes, int GeometryCount, int Candidates, FillMethodPreparation2D Preparation);
