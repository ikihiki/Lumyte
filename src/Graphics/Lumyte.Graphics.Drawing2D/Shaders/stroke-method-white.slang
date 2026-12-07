[shader("fragment")]
float4 main(float4 position:SV_Position,nointerpolation float4 region:TEXCOORD0):SV_Target0
{
    if(any(position.xy<region.xy)||any(position.xy>=region.zw)) discard;
    return 1;
}
