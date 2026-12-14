namespace Lumyte.Graphics.Drawing2D;

internal sealed record StrokePreparationProfile2D(double GeometryMilliseconds, double LayoutMilliseconds, double DescriptorsMilliseconds, double UploadMilliseconds, double BindingsMilliseconds, bool ReusedLayout);
