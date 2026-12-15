using System.Numerics;

namespace Lumyte.Maps;

/// <summary>Identifies the static catalog profile supported by tile-local preparation.</summary>
public sealed partial class MapLabelStyle
{
    internal bool PlainPlacement => _icons is null && PointScale == 1 && PointRotation == 0
        && PointScaleExpression is null && PointRotationExpression is null && PointOffsetExpression is null
        && ScreenTranslation == Vector2.Zero && ScreenTranslationExpression is null && ColorExpression is null
        && HaloColorExpression is null && OpacityExpression is null && HaloWidthExpression is null && VariableAnchors.Count == 0
        && ColorOpacity == 1 && !IgnorePlacement && MaxAngle == 45 && _glyphBindings is null && _rasterSprites is null && !IsRigidLineSymbol
        && LineOffset == Vector2.Zero && LineOffsetExpression is null && RepeatDistanceExpression is null && KeepUprightExpression is null
        && MaxAngleExpression is null && Overlap != MapSymbolOverlap.Cooperative && OverlapExpression is null && AllowOverlapExpression is null && IgnorePlacementExpression is null
        && CollisionPaddingExpression is null && _collisionInsets is null && RotationAlignmentExpression is null
        && RotationAlignment == MapSymbolRotationAlignment.Auto && SdfHaloBlurExpression is null;
}
