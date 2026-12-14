namespace Lumyte.Maps;

/// <summary>Prevents extended style policies from entering the static tile recorder.</summary>
public sealed partial class MapStyleLayer
{
    internal bool PlainPolicies => _flatPitch is null && IconOptionalExpression is null && TextOptionalExpression is null
        && SymbolZOrderExpression is null && SymbolZOrder == MapSymbolZOrder.Source;
}
