namespace Lumyte.Maps;

/// <summary>Specifies affine fitting of a paired point icon around a prepared text layout box.</summary>
public enum MapIconTextFit
{
    /// <summary>Keeps the original icon placement.</summary>
    None,

    /// <summary>Fits only width; intrinsic scaled height is retained.</summary>
    Width,

    /// <summary>Fits only height; intrinsic scaled width is retained.</summary>
    Height,

    /// <summary>Fits both dimensions independently.</summary>
    Both,
}
