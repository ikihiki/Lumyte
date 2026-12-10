namespace Lumyte.Graphics.Pipelines;

/// <summary>Specifies resource access classification.</summary>
public enum GraphicsAccessKind
{
    /// <summary>Specifies Read.</summary>
    Read,

    /// <summary>Specifies Write.</summary>
    Write,

    /// <summary>Specifies ReadWrite.</summary>
    ReadWrite,

    /// <summary>Specifies Reference.</summary>
    Reference,
}
