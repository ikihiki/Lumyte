struct LumyteRootWire_std140_0
{
    @align(16) Words_0 : array<vec4<u32>, i32(4)>,
};

@binding(8) @group(0) var<uniform> _lumyte_wire_arguments_0 : LumyteRootWire_std140_0;
@binding(2) @group(0) var<storage, read> lumyteBuffer0_0 : array<u32>;
@binding(12) @group(0) var<storage, read> lumyteBuffer1_0 : array<u32>;
@binding(13) @group(0) var<storage, read> lumyteBuffer2_0 : array<u32>;
@binding(14) @group(0) var<storage, read> lumyteBuffer3_0 : array<u32>;
@binding(15) @group(0) var<storage, read> lumyteBuffer4_0 : array<u32>;


@binding(9) @group(0) var<storage, read> lumyteMap_0 : array<vec4<u32>>;

@binding(0) @group(0) var lumyteTexture0_0 : texture_2d<f32>;
@binding(10) @group(0) var lumyteTexture1_0 : texture_2d<f32>;
@binding(11) @group(0) var lumyteTexture2_0 : texture_2d<f32>;


@binding(1) @group(0) var lumyteSampler0_0 : sampler;


struct AnyValue64
{
     field0_0 : u32,
     field1_0 : u32,
     field2_0 : u32,
     field3_0 : u32,
     field4_0 : u32,
     field5_0 : u32,
     field6_0 : u32,
     field7_0 : u32,
     field8_0 : u32,
     field9_0 : u32,
     field10_0 : u32,
     field11_0 : u32,
     field12_0 : u32,
     field13_0 : u32,
     field14_0 : u32,
     field15_0 : u32,
};

fn packAnyValue64_0( _S1 : array<u32, i32(16)>) -> AnyValue64
{
    var _S2 : AnyValue64;
    _S2.field0_0 = _S1[i32(0)];
    _S2.field1_0 = _S1[i32(1)];
    _S2.field2_0 = _S1[i32(2)];
    _S2.field3_0 = _S1[i32(3)];
    _S2.field4_0 = _S1[i32(4)];
    _S2.field5_0 = _S1[i32(5)];
    _S2.field6_0 = _S1[i32(6)];
    _S2.field7_0 = _S1[i32(7)];
    _S2.field8_0 = _S1[i32(8)];
    _S2.field9_0 = _S1[i32(9)];
    _S2.field10_0 = _S1[i32(10)];
    _S2.field11_0 = _S1[i32(11)];
    _S2.field12_0 = _S1[i32(12)];
    _S2.field13_0 = _S1[i32(13)];
    _S2.field14_0 = _S1[i32(14)];
    _S2.field15_0 = _S1[i32(15)];
    return _S2;
}

struct DrawRecord2D_0
{
     Kind_0 : u32,
     Flags_0 : u32,
     PaintId_0 : u32,
     ClipId_0 : u32,
     DeviceBounds_0 : vec4<f32>,
     InverseX_0 : vec4<f32>,
     InverseY_0 : vec4<f32>,
     Shape0_0 : vec4<f32>,
     PayloadOffset16_0 : u32,
     PayloadCount_0 : u32,
     Mode_0 : u32,
     ExtraBits_0 : u32,
};

struct GpuBufferRef_0
{
     Id_0 : u32,
     Offset_0 : u32,
     Count_0 : u32,
     Reserved_0 : u32,
};

struct DrawPageMetadata2D_0
{
     PaintDirectory_0 : GpuBufferRef_0,
     ClipDirectory_0 : GpuBufferRef_0,
     NumericPayload_0 : GpuBufferRef_0,
     ImagePaintData_0 : GpuBufferRef_0,
};

struct GpuTextureRef_0
{
     Id_1 : u32,
     Offset_1 : u32,
     Count_1 : u32,
     Reserved_1 : u32,
};

struct GpuSamplerRef_0
{
     Id_2 : u32,
     Offset_2 : u32,
     Count_2 : u32,
     Reserved_2 : u32,
};

struct MaskDescriptor2D_0
{
     Source_0 : vec4<f32>,
     TextureSizeAndRange_0 : vec4<f32>,
     Encoding_0 : u32,
     Reserved0_0 : u32,
     Reserved1_0 : u32,
     Reserved2_0 : u32,
     Texture_0 : GpuTextureRef_0,
     Sampler_0 : GpuSamplerRef_0,
};

struct EvaluationNode_0
{
     T0_0 : vec4<f32>,
     T1_0 : vec4<f32>,
     A_0 : vec4<f32>,
     B_0 : vec4<f32>,
     C_0 : vec4<f32>,
     D_0 : vec4<f32>,
     Kind_1 : u32,
     First_0 : u32,
     Count_3 : u32,
     Mode_1 : u32,
     Texture_1 : GpuTextureRef_0,
     Sampler_1 : GpuSamplerRef_0,
};

struct DrawDirectoryEntry2D_0
{
     Kind_2 : u32,
     PayloadOffset16_1 : u32,
     PayloadLength16_0 : u32,
     Flags_1 : u32,
};

fn GpuBufferRef_Load_0( this_0 : GpuBufferRef_0,  index_0 : u32) -> DrawDirectoryEntry2D_0
{
var result:DrawDirectoryEntry2D_0;
switch lumyteMap_0[this_0.Id_0].z {
case 0: { result = GpuBufferRef_Load_0_lumyte_pool_0(this_0, index_0); }
case 1: { result = GpuBufferRef_Load_0_lumyte_pool_1(this_0, index_0); }
case 2: { result = GpuBufferRef_Load_0_lumyte_pool_2(this_0, index_0); }
case 3: { result = GpuBufferRef_Load_0_lumyte_pool_3(this_0, index_0); }
case 4: { result = GpuBufferRef_Load_0_lumyte_pool_4(this_0, index_0); }
default: {}
}
return result;
}

fn GpuBufferRef_Load_1( this_1 : GpuBufferRef_0,  index_1 : u32) -> vec4<f32>
{
var result:vec4<f32>;
switch lumyteMap_0[this_1.Id_0].z {
case 0: { result = GpuBufferRef_Load_1_lumyte_pool_0(this_1, index_1); }
case 1: { result = GpuBufferRef_Load_1_lumyte_pool_1(this_1, index_1); }
case 2: { result = GpuBufferRef_Load_1_lumyte_pool_2(this_1, index_1); }
case 3: { result = GpuBufferRef_Load_1_lumyte_pool_3(this_1, index_1); }
case 4: { result = GpuBufferRef_Load_1_lumyte_pool_4(this_1, index_1); }
default: {}
}
return result;
}

struct ImagePaintData2D_0
{
     InverseX_1 : vec4<f32>,
     InverseY_1 : vec4<f32>,
     Source_1 : vec4<f32>,
     TextureSizeAndRange_1 : vec4<f32>,
     ChildId_0 : u32,
     TileX_0 : u32,
     TileY_0 : u32,
     Filter_0 : u32,
     Alpha_0 : u32,
     FieldMode_0 : u32,
     Reserved0_1 : u32,
     Reserved1_1 : u32,
     Texture_2 : GpuTextureRef_0,
     Sampler_2 : GpuSamplerRef_0,
};

fn GpuBufferRef_Load_2( this_2 : GpuBufferRef_0,  index_2 : u32) -> ImagePaintData2D_0
{
var result:ImagePaintData2D_0;
switch lumyteMap_0[this_2.Id_0].z {
case 0: { result = GpuBufferRef_Load_2_lumyte_pool_0(this_2, index_2); }
case 1: { result = GpuBufferRef_Load_2_lumyte_pool_1(this_2, index_2); }
case 2: { result = GpuBufferRef_Load_2_lumyte_pool_2(this_2, index_2); }
case 3: { result = GpuBufferRef_Load_2_lumyte_pool_3(this_2, index_2); }
case 4: { result = GpuBufferRef_Load_2_lumyte_pool_4(this_2, index_2); }
default: {}
}
return result;
}

fn loadImage_0( page_0 : DrawPageMetadata2D_0,  index_3 : u32) -> ImagePaintData2D_0
{
    return GpuBufferRef_Load_2(page_0.ImagePaintData_0, min(index_3, page_0.ImagePaintData_0.Count_0 - u32(1)));
}

fn imageNode_0( image_0 : ImagePaintData2D_0) -> EvaluationNode_0
{
    var _S69 : vec4<f32> = vec4<f32>(0.0f);
    var _S70 : GpuTextureRef_0 = GpuTextureRef_0( u32(0), u32(0), u32(0), u32(0) );
    var _S71 : GpuSamplerRef_0 = GpuSamplerRef_0( u32(0), u32(0), u32(0), u32(0) );
    var n_0 : EvaluationNode_0;
    n_0.T0_0 = _S69;
    n_0.T1_0 = _S69;
    n_0.A_0 = _S69;
    n_0.B_0 = _S69;
    n_0.C_0 = _S69;
    n_0.D_0 = _S69;
    n_0.Kind_1 = u32(0);
    n_0.First_0 = u32(0);
    n_0.Count_3 = u32(0);
    n_0.Mode_1 = u32(0);
    n_0.Texture_1 = _S70;
    n_0.Sampler_1 = _S71;
    n_0.T0_0 = image_0.InverseX_1;
    n_0.T1_0 = image_0.InverseY_1;
    n_0.A_0 = image_0.Source_1;
    n_0.B_0 = vec4<f32>(image_0.TextureSizeAndRange_1.xy, f32(image_0.TileX_0), f32(image_0.TileY_0));
    n_0.C_0 = vec4<f32>(f32(image_0.Filter_0), f32(image_0.Alpha_0), 0.0f, 0.0f);
    n_0.D_0 = vec4<f32>(image_0.TextureSizeAndRange_1.z, f32(image_0.FieldMode_0), 0.0f, 0.0f);
    n_0.Texture_1 = image_0.Texture_2;
    n_0.Sampler_1 = image_0.Sampler_2;
    return n_0;
}

fn paintLeaf_0( page_1 : DrawPageMetadata2D_0,  entry_0 : DrawDirectoryEntry2D_0) -> EvaluationNode_0
{
    var _S72 : vec4<f32> = vec4<f32>(0.0f);
    var _S73 : GpuTextureRef_0 = GpuTextureRef_0( u32(0), u32(0), u32(0), u32(0) );
    var _S74 : GpuSamplerRef_0 = GpuSamplerRef_0( u32(0), u32(0), u32(0), u32(0) );
    var n_1 : EvaluationNode_0;
    n_1.T0_0 = _S72;
    n_1.T1_0 = _S72;
    n_1.A_0 = _S72;
    n_1.B_0 = _S72;
    n_1.C_0 = _S72;
    n_1.D_0 = _S72;
    n_1.Kind_1 = u32(0);
    n_1.First_0 = u32(0);
    n_1.Count_3 = u32(0);
    n_1.Mode_1 = u32(0);
    n_1.Texture_1 = _S73;
    n_1.Sampler_1 = _S74;
    if((entry_0.Kind_2) == u32(1))
    {
        n_1.A_0 = GpuBufferRef_Load_1(page_1.NumericPayload_0, min(entry_0.PayloadOffset16_1, page_1.NumericPayload_0.Count_0 - u32(1)));
    }
    else
    {
        var _S75 : bool;
        if((entry_0.Kind_2) >= u32(2))
        {
            _S75 = (entry_0.Kind_2) <= u32(4);
        }
        else
        {
            _S75 = false;
        }
        var _S76 : i32;
        if(_S75)
        {
            var _S77 : u32 = page_1.NumericPayload_0.Count_0 - u32(1);
            n_1.T0_0 = GpuBufferRef_Load_1(page_1.NumericPayload_0, min(entry_0.PayloadOffset16_1, _S77));
            n_1.T1_0 = GpuBufferRef_Load_1(page_1.NumericPayload_0, min(entry_0.PayloadOffset16_1 + u32(1), _S77));
            n_1.A_0 = GpuBufferRef_Load_1(page_1.NumericPayload_0, min(entry_0.PayloadOffset16_1 + u32(2), _S77));
            if((entry_0.Kind_2) != u32(4))
            {
                n_1.B_0 = GpuBufferRef_Load_1(page_1.NumericPayload_0, min(entry_0.PayloadOffset16_1 + u32(3), _S77));
            }
            if((entry_0.Kind_2) == u32(4))
            {
                _S76 = i32(3);
            }
            else
            {
                _S76 = i32(4);
            }
            var stops_0 : vec4<u32> = (bitcast<vec4<u32>>((GpuBufferRef_Load_1(page_1.NumericPayload_0, min(entry_0.PayloadOffset16_1 + u32(_S76), _S77)))));
            n_1.Kind_1 = entry_0.Kind_2 + u32(4);
            n_1.First_0 = stops_0.x;
            n_1.Count_3 = stops_0.y;
            n_1.Mode_1 = stops_0.z;
        }
        else
        {
            var _S78 : bool = (entry_0.Kind_2) == u32(5);
            if(_S78)
            {
                _S75 = true;
            }
            else
            {
                _S75 = (entry_0.Kind_2) == u32(9);
            }
            if(_S75)
            {
                var image_1 : ImagePaintData2D_0 = loadImage_0(page_1, entry_0.PayloadOffset16_1 / u32(8));
                n_1 = imageNode_0(image_1);
                if(_S78)
                {
                    _S76 = i32(9);
                }
                else
                {
                    _S76 = i32(15);
                }
                n_1.Kind_1 = u32(_S76);
                n_1.First_0 = image_1.ChildId_0;
            }
        }
    }
    return n_1;
}

fn findId_0( ids_0 : array<u32, i32(256)>,  count_0 : u32,  id_0 : u32) -> u32
{
    var i_0 : u32 = u32(0);
    loop
    {
        if(i_0 < count_0)
        {
        }
        else
        {
            break;
        }
        if((ids_0[i_0]) == id_0)
        {
            return i_0;
        }
        i_0 = i_0 + u32(1);
    }
    return u32(0);
}

fn clipBits_0( page_2 : DrawPageMetadata2D_0,  id_1 : u32,  origin_0 : vec2<f32>) -> u32
{
    if(id_1 == u32(0))
    {
        return u32(65535);
    }
    var entry_1 : DrawDirectoryEntry2D_0 = GpuBufferRef_Load_0(page_2.ClipDirectory_0, min(id_1, page_2.ClipDirectory_0.Count_0 - u32(1)));
    var _S79 : u32 = page_2.NumericPayload_0.Count_0 - u32(1);
    var bounds_0 : vec4<u32> = (bitcast<vec4<u32>>((GpuBufferRef_Load_1(page_2.NumericPayload_0, min(entry_1.PayloadOffset16_1, _S79)))));
    var _S80 : bool;
    if((entry_1.Kind_2) == u32(2))
    {
        _S80 = true;
    }
    else
    {
        _S80 = (entry_1.Kind_2) == u32(3);
    }
    if(_S80)
    {
        var _S81 : vec2<u32> = vec2<u32>(origin_0 * vec2<f32>(4.0f));
        var y_0 : u32 = u32(0);
        var bits_0 : u32 = u32(0);
        loop
        {
            if(y_0 < u32(4))
            {
            }
            else
            {
                break;
            }
            var x_0 : u32 = u32(0);
            var bits_1 : u32 = bits_0;
            loop
            {
                if(x_0 < u32(4))
                {
                }
                else
                {
                    break;
                }
                var sample_0 : vec2<u32> = _S81 + vec2<u32>(x_0, y_0);
                if((all((sample_0 >= (bounds_0.xy)))))
                {
                    _S80 = (all((sample_0 < (bounds_0.zw))));
                }
                else
                {
                    _S80 = false;
                }
                if(_S80)
                {
                    bits_1 = (bits_1 | (((u32(1) << ((y_0 * u32(4) + x_0))))));
                }
                x_0 = x_0 + u32(1);
            }
            y_0 = y_0 + u32(1);
            bits_0 = bits_1;
        }
        return bits_0;
    }
    if((entry_1.Kind_2) != u32(4))
    {
        return u32(0);
    }
    var point_0 : vec2<i32> = vec2<i32>(origin_0) - vec2<i32>(bounds_0.xy);
    if((any((point_0 < vec2<i32>(i32(0))))))
    {
        _S80 = true;
    }
    else
    {
        _S80 = (any((point_0 >= vec2<i32>(bounds_0.zw))));
    }
    if(_S80)
    {
        return u32(0);
    }
    var q_0 : u32 = u32(point_0.y) * bounds_0.z + u32(point_0.x);
    return u32(GpuBufferRef_Load_1(page_2.NumericPayload_0, min((bitcast<vec4<u32>>((GpuBufferRef_Load_1(page_2.NumericPayload_0, min(entry_1.PayloadOffset16_1 + u32(1), _S79))))).x + q_0 / u32(4), _S79))[q_0 % u32(4)]);
}

fn sat_0( c_0 : vec3<f32>) -> f32
{
    var _S82 : f32 = c_0.x;
    var _S83 : f32 = c_0.y;
    var _S84 : f32 = c_0.z;
    return max(_S82, max(_S83, _S84)) - min(_S82, min(_S83, _S84));
}

fn setSat_0( c_1 : vec3<f32>,  s_0 : f32) -> vec3<f32>
{
    var _S85 : f32 = c_1.x;
    var _S86 : f32 = c_1.y;
    var _S87 : f32 = c_1.z;
    var _S88 : f32 = min(_S85, min(_S86, _S87));
    var _S89 : f32 = max(_S85, max(_S86, _S87));
    var _S90 : vec3<f32>;
    if(_S89 > _S88)
    {
        _S90 = (c_1 - vec3<f32>(_S88)) * vec3<f32>(s_0) / vec3<f32>((_S89 - _S88));
    }
    else
    {
        _S90 = vec3<f32>(vec3<i32>(i32(0)));
    }
    return _S90;
}

fn lum_0( c_2 : vec3<f32>) -> f32
{
    return dot(c_2, vec3<f32>(0.30000001192092896f, 0.5899999737739563f, 0.10999999940395355f));
}

fn clipColor_0( c_3 : vec3<f32>) -> vec3<f32>
{
    var l_0 : f32 = lum_0(c_3);
    var _S91 : f32 = c_3.x;
    var _S92 : f32 = c_3.y;
    var _S93 : f32 = c_3.z;
    var _S94 : f32 = min(_S91, min(_S92, _S93));
    var _S95 : f32 = max(_S91, max(_S92, _S93));
    var _S96 : vec3<f32>;
    if(_S94 < 0.0f)
    {
        var _S97 : vec3<f32> = vec3<f32>(l_0);
        _S96 = _S97 + (c_3 - _S97) * _S97 / vec3<f32>(max(l_0 - _S94, 9.99999968265522539e-21f));
    }
    else
    {
        _S96 = c_3;
    }
    if(_S95 > 1.0f)
    {
        var _S98 : vec3<f32> = vec3<f32>(l_0);
        _S96 = _S98 + (_S96 - _S98) * vec3<f32>((1.0f - l_0)) / vec3<f32>(max(_S95 - l_0, 9.99999968265522539e-21f));
    }
    return _S96;
}

fn setLum_0( c_4 : vec3<f32>,  l_1 : f32) -> vec3<f32>
{
    return clipColor_0(c_4 + vec3<f32>((l_1 - lum_0(c_4))));
}

fn blendChannel_0( s_1 : f32,  b_0 : f32,  mode_0 : u32) -> f32
{
    if(mode_0 == u32(13))
    {
        return s_1 + b_0 - s_1 * b_0;
    }
    var d_0 : f32;
    if(mode_0 == u32(14))
    {
        if(b_0 <= 0.5f)
        {
            d_0 = 2.0f * s_1 * b_0;
        }
        else
        {
            d_0 = 1.0f - 2.0f * (1.0f - s_1) * (1.0f - b_0);
        }
        return d_0;
    }
    if(mode_0 == u32(15))
    {
        return min(s_1, b_0);
    }
    if(mode_0 == u32(16))
    {
        return max(s_1, b_0);
    }
    if(mode_0 == u32(17))
    {
        if(b_0 <= 0.0f)
        {
            d_0 = 0.0f;
        }
        else
        {
            if(s_1 >= 1.0f)
            {
                d_0 = 1.0f;
            }
            else
            {
                d_0 = min(1.0f, b_0 / (1.0f - s_1));
            }
        }
        return d_0;
    }
    if(mode_0 == u32(18))
    {
        if(b_0 >= 1.0f)
        {
            d_0 = 1.0f;
        }
        else
        {
            if(s_1 <= 0.0f)
            {
                d_0 = 0.0f;
            }
            else
            {
                d_0 = 1.0f - min(1.0f, (1.0f - b_0) / s_1);
            }
        }
        return d_0;
    }
    if(mode_0 == u32(19))
    {
        if(s_1 <= 0.5f)
        {
            d_0 = 2.0f * s_1 * b_0;
        }
        else
        {
            d_0 = 1.0f - 2.0f * (1.0f - s_1) * (1.0f - b_0);
        }
        return d_0;
    }
    if(mode_0 == u32(20))
    {
        if(b_0 <= 0.25f)
        {
            d_0 = ((16.0f * b_0 - 12.0f) * b_0 + 4.0f) * b_0;
        }
        else
        {
            d_0 = sqrt(max(b_0, 0.0f));
        }
        if(s_1 <= 0.5f)
        {
            d_0 = b_0 - (1.0f - 2.0f * s_1) * b_0 * (1.0f - b_0);
        }
        else
        {
            d_0 = b_0 + (2.0f * s_1 - 1.0f) * (d_0 - b_0);
        }
        return d_0;
    }
    if(mode_0 == u32(21))
    {
        return abs(b_0 - s_1);
    }
    if(mode_0 == u32(22))
    {
        return b_0 + s_1 - 2.0f * b_0 * s_1;
    }
    return b_0 * s_1;
}

fn composite_0( s_2 : vec4<f32>,  b_1 : vec4<f32>,  mode_1 : u32) -> vec4<f32>
{
    if(mode_1 == u32(0))
    {
        return vec4<f32>(vec4<i32>(i32(0)));
    }
    if(mode_1 == u32(1))
    {
        return s_2;
    }
    if(mode_1 == u32(2))
    {
        return b_1;
    }
    if(mode_1 == u32(3))
    {
        return s_2 + b_1 * vec4<f32>((1.0f - s_2.w));
    }
    if(mode_1 == u32(4))
    {
        return b_1 + s_2 * vec4<f32>((1.0f - b_1.w));
    }
    if(mode_1 == u32(5))
    {
        return s_2 * vec4<f32>(b_1.w);
    }
    if(mode_1 == u32(6))
    {
        return b_1 * vec4<f32>(s_2.w);
    }
    if(mode_1 == u32(7))
    {
        return s_2 * vec4<f32>((1.0f - b_1.w));
    }
    if(mode_1 == u32(8))
    {
        return b_1 * vec4<f32>((1.0f - s_2.w));
    }
    if(mode_1 == u32(9))
    {
        return s_2 * vec4<f32>(b_1.w) + b_1 * vec4<f32>((1.0f - s_2.w));
    }
    if(mode_1 == u32(10))
    {
        return b_1 * vec4<f32>(s_2.w) + s_2 * vec4<f32>((1.0f - b_1.w));
    }
    if(mode_1 == u32(11))
    {
        return s_2 * vec4<f32>((1.0f - b_1.w)) + b_1 * vec4<f32>((1.0f - s_2.w));
    }
    if(mode_1 == u32(12))
    {
        return saturate(s_2 + b_1);
    }
    var _S99 : f32 = s_2.w;
    var cs_0 : vec3<f32>;
    if(_S99 > 0.0f)
    {
        cs_0 = s_2.xyz / vec3<f32>(_S99);
    }
    else
    {
        cs_0 = vec3<f32>(vec3<i32>(i32(0)));
    }
    var _S100 : f32 = b_1.w;
    var cb_0 : vec3<f32>;
    if(_S100 > 0.0f)
    {
        cb_0 = b_1.xyz / vec3<f32>(_S100);
    }
    else
    {
        cb_0 = vec3<f32>(vec3<i32>(i32(0)));
    }
    var mixed_0 : vec3<f32>;
    if(mode_1 == u32(24))
    {
        mixed_0 = setLum_0(setSat_0(cs_0, sat_0(cb_0)), lum_0(cb_0));
    }
    else
    {
        if(mode_1 == u32(25))
        {
            mixed_0 = setLum_0(setSat_0(cb_0, sat_0(cs_0)), lum_0(cb_0));
        }
        else
        {
            if(mode_1 == u32(26))
            {
                mixed_0 = setLum_0(cs_0, lum_0(cb_0));
            }
            else
            {
                if(mode_1 == u32(27))
                {
                    mixed_0 = setLum_0(cb_0, lum_0(cs_0));
                }
                else
                {
                    mixed_0 = vec3<f32>(blendChannel_0(cs_0.x, cb_0.x, mode_1), blendChannel_0(cs_0.y, cb_0.y, mode_1), blendChannel_0(cs_0.z, cb_0.z, mode_1));
                }
            }
        }
    }
    var _S101 : f32 = _S99 * _S100;
    return vec4<f32>(s_2.xyz * vec3<f32>((1.0f - _S100)) + b_1.xyz * vec3<f32>((1.0f - _S99)) + vec3<f32>(_S101) * mixed_0, _S99 + _S100 - _S101);
}

fn tiled_0( index_4 : i32,  extent_0 : i32,  mode_2 : u32) -> i32
{
    if(mode_2 == u32(0))
    {
        return clamp(index_4, i32(0), extent_0 - i32(1));
    }
    var period_0 : i32;
    var _S102 : bool;
    if(mode_2 == u32(3))
    {
        if(index_4 < i32(0))
        {
            _S102 = true;
        }
        else
        {
            _S102 = index_4 >= extent_0;
        }
        if(_S102)
        {
            period_0 = i32(-1);
        }
        else
        {
            period_0 = index_4;
        }
        return period_0;
    }
    if(mode_2 == u32(1))
    {
        period_0 = extent_0;
    }
    else
    {
        period_0 = extent_0 * i32(2);
    }
    var _S103 : i32 = index_4 % period_0;
    var i_1 : i32 = (_S103 + period_0) % period_0;
    if(mode_2 == u32(2))
    {
        _S102 = i_1 >= extent_0;
    }
    else
    {
        _S102 = false;
    }
    if(_S102)
    {
        period_0 = period_0 - i32(1) - i_1;
    }
    else
    {
        period_0 = i_1;
    }
    return period_0;
}

fn LumyteSampleGrad_0( textureRef_0 : GpuTextureRef_0,  samplerRef_0 : GpuSamplerRef_0,  uv_0 : vec2<f32>,  dx_0 : vec2<f32>,  dy_0 : vec2<f32>) -> vec4<f32>
{
 switch lumyteMap_0[textureRef_0.Id_1].x {
case 0: { switch lumyteMap_0[samplerRef_0.Id_2].y {
case 0: { return textureSampleGrad(lumyteTexture0_0, lumyteSampler0_0, uv_0, dx_0, dy_0); }
default: {} } }
case 1: { switch lumyteMap_0[samplerRef_0.Id_2].y {
case 0: { return textureSampleGrad(lumyteTexture1_0, lumyteSampler0_0, uv_0, dx_0, dy_0); }
default: {} } }
case 2: { switch lumyteMap_0[samplerRef_0.Id_2].y {
case 0: { return textureSampleGrad(lumyteTexture2_0, lumyteSampler0_0, uv_0, dx_0, dy_0); }
default: {} } }
default: {} }
return vec4<f32>(0.0);
}

fn imageTap_0( n_2 : EvaluationNode_0,  pixel_0 : vec2<i32>) -> vec4<f32>
{
    var x_1 : i32 = tiled_0(pixel_0.x, i32(n_2.A_0.z), u32(n_2.B_0.z));
    var y_1 : i32 = tiled_0(pixel_0.y, i32(n_2.A_0.w), u32(n_2.B_0.w));
    var _S105 : bool;
    if(x_1 < i32(0))
    {
        _S105 = true;
    }
    else
    {
        _S105 = y_1 < i32(0);
    }
    if(_S105)
    {
        return vec4<f32>(vec4<i32>(i32(0)));
    }
    var _S106 : vec2<f32> = vec2<f32>(vec2<i32>(i32(0)));
    var color_0 : vec4<f32> = LumyteSampleGrad_0(n_2.Texture_1, n_2.Sampler_1, (n_2.A_0.xy + vec2<f32>(f32(x_1) + 0.5f, f32(y_1) + 0.5f)) / n_2.B_0.xy, _S106, _S106);
    if((n_2.C_0.y) == 0.0f)
    {
        var _S107 : vec3<f32> = color_0.xyz * vec3<f32>(color_0.w);
        color_0.x = _S107.x;
        color_0.y = _S107.y;
        color_0.z = _S107.z;
    }
    return color_0;
}

fn imagePattern_0( n_3 : EvaluationNode_0,  p_0 : vec2<f32>) -> vec4<f32>
{
    if((n_3.C_0.x) == 0.0f)
    {
        var _S108 : vec4<f32> = imageTap_0(n_3, vec2<i32>(floor(p_0)));
        return _S108;
    }
    var point_1 : vec2<f32> = p_0 - vec2<f32>(0.5f);
    var fraction_0 : vec2<f32> = fract(point_1);
    var _S109 : vec2<i32> = vec2<i32>(floor(point_1));
    var _S110 : vec4<f32> = imageTap_0(n_3, _S109);
    var _S111 : vec4<f32> = imageTap_0(n_3, _S109 + vec2<i32>(i32(1), i32(0)));
    var _S112 : vec4<f32> = vec4<f32>(fraction_0.x);
    var _S113 : vec4<f32> = mix(_S110, _S111, _S112);
    var _S114 : vec4<f32> = imageTap_0(n_3, _S109 + vec2<i32>(i32(0), i32(1)));
    var _S115 : vec4<f32> = imageTap_0(n_3, _S109 + vec2<i32>(i32(1), i32(1)));
    return mix(_S113, mix(_S114, _S115, _S112), vec4<f32>(fraction_0.y));
}

fn distanceFieldCoverage_0( n_4 : EvaluationNode_0,  p_1 : vec2<f32>) -> f32
{
    var distances_0 : vec4<f32> = imagePattern_0(n_4, p_1);
    var _S116 : f32 = distances_0.x;
    var _S117 : f32 = distances_0.y;
    var _S118 : f32 = max(min(_S116, _S117), min(max(_S116, _S117), distances_0.z));
    var footprint_0 : vec2<f32> = max(abs(vec2<f32>(n_4.T0_0.x, n_4.T1_0.x)) + abs(vec2<f32>(n_4.T0_0.y, n_4.T1_0.y)), vec2<f32>(1.00000001335143196e-10f));
    var sd_0 : f32;
    if((n_4.D_0.y) == 1.0f)
    {
        var _S119 : vec2<f32> = n_4.T0_0.xy;
        var a_0 : f32 = dot(_S119, _S119);
        var _S120 : vec2<f32> = n_4.T1_0.xy;
        var b_2 : f32 = dot(_S119, _S120);
        var c_5 : f32 = dot(_S120, _S120);
        var _S121 : f32 = a_0 - c_5;
        sd_0 = mix(_S118, distances_0.w, saturate(sqrt(max(0.0f, 0.5f * (a_0 + c_5 + sqrt(_S121 * _S121 + 4.0f * b_2 * b_2)))) - 1.0f));
    }
    else
    {
        sd_0 = _S118;
    }
    return saturate((sd_0 - 0.5f) * (n_4.D_0.x * 0.5f * (1.0f / footprint_0.x + 1.0f / footprint_0.y)) * 4.0f + 0.5f);
}

fn numericLoad_0( data_0 : GpuBufferRef_0,  index_5 : u32) -> vec4<f32>
{
    return GpuBufferRef_Load_1(data_0, min(index_5, data_0.Count_0 - u32(1)));
}

fn colorLine_0( n_5 : EvaluationNode_0,  t_0 : f32,  data_1 : GpuBufferRef_0) -> vec4<f32>
{
    if((n_5.Count_3) == u32(0))
    {
        return vec4<f32>(vec4<i32>(i32(0)));
    }
    if((n_5.Count_3) == u32(1))
    {
        return numericLoad_0(data_1, n_5.First_0 + u32(1));
    }
    var start_0 : f32 = numericLoad_0(data_1, n_5.First_0).x;
    var _S122 : u32 = n_5.First_0 + (n_5.Count_3 - u32(1)) * u32(2);
    var range_0 : f32 = numericLoad_0(data_1, _S122).x - start_0;
    var _S123 : bool;
    if(range_0 == 0.0f)
    {
        _S123 = (n_5.Mode_1) != u32(0);
    }
    else
    {
        _S123 = false;
    }
    if(_S123)
    {
        return vec4<f32>(vec4<i32>(i32(0)));
    }
    if(range_0 > 0.0f)
    {
        _S123 = (n_5.Mode_1) != u32(0);
    }
    else
    {
        _S123 = false;
    }
    var u_0 : f32;
    if(_S123)
    {
        var u_1 : f32 = (t_0 - start_0) / range_0;
        if((n_5.Mode_1) == u32(1))
        {
            u_0 = u_1 - floor(u_1);
        }
        else
        {
            var u_2 : f32 = u_1 - 2.0f * floor(u_1 / 2.0f);
            if(u_2 <= 1.0f)
            {
                u_0 = u_2;
            }
            else
            {
                u_0 = 2.0f - u_2;
            }
        }
        u_0 = start_0 + u_0 * range_0;
    }
    else
    {
        u_0 = t_0;
    }
    if(u_0 < start_0)
    {
        return numericLoad_0(data_1, n_5.First_0 + u32(1));
    }
    var left_0 : u32 = u32(0);
    var i_2 : u32 = u32(1);
    loop
    {
        if(i_2 < (n_5.Count_3))
        {
        }
        else
        {
            break;
        }
        var _S124 : u32 = n_5.First_0 + i_2 * u32(2);
        var offset_0 : f32 = numericLoad_0(data_1, _S124).x;
        if(u_0 < offset_0)
        {
            var _S125 : u32 = n_5.First_0 + left_0 * u32(2);
            var before_0 : f32 = numericLoad_0(data_1, _S125).x;
            return mix(numericLoad_0(data_1, _S125 + u32(1)), numericLoad_0(data_1, _S124 + u32(1)), vec4<f32>(((u_0 - before_0) / (offset_0 - before_0))));
        }
        var _S126 : u32 = i_2 + u32(1);
        left_0 = i_2;
        i_2 = _S126;
    }
    return numericLoad_0(data_1, _S122 + u32(1));
}

fn gradient_0( n_6 : EvaluationNode_0,  p_2 : vec2<f32>,  data_2 : GpuBufferRef_0) -> vec4<f32>
{
    var _S127 : vec4<f32> = vec4<f32>(vec4<i32>(i32(0)));
    var value_0 : vec4<f32>;
    if((n_6.Kind_1) == u32(6))
    {
        var perpendicular_0 : vec2<f32> = vec2<f32>(n_6.B_0.y - n_6.A_0.y, n_6.A_0.x - n_6.B_0.x);
        var _S128 : vec2<f32> = n_6.A_0.xy;
        var denominator_0 : f32 = dot(n_6.A_0.zw - _S128, perpendicular_0);
        if(denominator_0 != 0.0f)
        {
            value_0 = colorLine_0(n_6, dot(p_2 - _S128, perpendicular_0) / denominator_0, data_2);
        }
        else
        {
            value_0 = _S127;
        }
    }
    else
    {
        var root1_0 : f32;
        var found_0 : bool;
        if((n_6.Kind_1) == u32(7))
        {
            if((all(((n_6.B_0.xyz) == (n_6.A_0.xyz)))))
            {
                return _S127;
            }
            var _S129 : vec2<f32> = n_6.A_0.xy;
            var delta_0 : vec2<f32> = n_6.B_0.xy - _S129;
            var point_2 : vec2<f32> = p_2 - _S129;
            var _S130 : f32 = n_6.A_0.z;
            var _S131 : f32 = n_6.B_0.z;
            var _S132 : f32 = max(max(max(max(abs(delta_0.x), abs(delta_0.y)), max(abs(point_2.x), abs(point_2.y))), max(abs(_S130), abs(_S131))), 1.00000000317107685e-30f);
            var _S133 : vec2<f32> = vec2<f32>(_S132);
            var delta_1 : vec2<f32> = delta_0 / _S133;
            var point_3 : vec2<f32> = point_2 / _S133;
            var r0_0 : f32 = _S130 / _S132;
            var dr_0 : f32 = _S131 / _S132 - r0_0;
            var a_1 : f32 = dot(delta_1, delta_1) - dr_0 * dr_0;
            var b_3 : f32 = -2.0f * (dot(point_3, delta_1) + r0_0 * dr_0);
            var c_6 : f32 = dot(point_3, point_3) - r0_0 * r0_0;
            var t_1 : f32;
            if(a_1 == 0.0f)
            {
                if(b_3 != 0.0f)
                {
                    var root_0 : f32 = - c_6 / b_3;
                    var _S134 : bool = (r0_0 + root_0 * dr_0) > 0.0f;
                    if(_S134)
                    {
                        t_1 = root_0;
                    }
                    else
                    {
                        t_1 = 0.0f;
                    }
                    found_0 = _S134;
                }
                else
                {
                    found_0 = false;
                    t_1 = 0.0f;
                }
            }
            else
            {
                var discriminant_0 : f32 = b_3 * b_3 - 4.0f * a_1 * c_6;
                if(discriminant_0 >= 0.0f)
                {
                    if(b_3 >= 0.0f)
                    {
                        root1_0 = sqrt(discriminant_0);
                    }
                    else
                    {
                        root1_0 = - sqrt(discriminant_0);
                    }
                    var q_1 : f32 = -0.5f * (b_3 + root1_0);
                    var root0_0 : f32 = q_1 / a_1;
                    if(q_1 != 0.0f)
                    {
                        root1_0 = c_6 / q_1;
                    }
                    else
                    {
                        root1_0 = root0_0;
                    }
                    var _S135 : bool = (r0_0 + root0_0 * dr_0) > 0.0f;
                    if(_S135)
                    {
                        t_1 = root0_0;
                    }
                    else
                    {
                        t_1 = 0.0f;
                    }
                    if((r0_0 + root1_0 * dr_0) > 0.0f)
                    {
                        if(!_S135)
                        {
                            found_0 = true;
                        }
                        else
                        {
                            found_0 = root1_0 > t_1;
                        }
                    }
                    else
                    {
                        found_0 = false;
                    }
                    if(found_0)
                    {
                        found_0 = true;
                        t_1 = root1_0;
                    }
                    else
                    {
                        found_0 = _S135;
                    }
                }
                else
                {
                    found_0 = false;
                    t_1 = 0.0f;
                }
            }
            if(found_0)
            {
                value_0 = colorLine_0(n_6, t_1, data_2);
            }
            else
            {
                value_0 = _S127;
            }
        }
        else
        {
            if((n_6.Kind_1) == u32(8))
            {
                var angle_0 : f32 = atan2(p_2.y - n_6.A_0.y, p_2.x - n_6.A_0.x);
                if(angle_0 < 0.0f)
                {
                    root1_0 = angle_0 + 6.28318548202514648f;
                }
                else
                {
                    root1_0 = angle_0;
                }
                var _S136 : f32 = n_6.A_0.w;
                var _S137 : f32 = n_6.A_0.z;
                if(_S136 != _S137)
                {
                    value_0 = colorLine_0(n_6, (root1_0 - _S137) / (_S136 - _S137), data_2);
                }
                else
                {
                    if((n_6.Mode_1) == u32(0))
                    {
                        found_0 = (n_6.Count_3) > u32(0);
                    }
                    else
                    {
                        found_0 = false;
                    }
                    if(found_0)
                    {
                        var _S138 : u32;
                        if(root1_0 < _S137)
                        {
                            _S138 = u32(1);
                        }
                        else
                        {
                            _S138 = (n_6.Count_3 - u32(1)) * u32(2) + u32(1);
                        }
                        value_0 = numericLoad_0(data_2, n_6.First_0 + _S138);
                    }
                    else
                    {
                        value_0 = _S127;
                    }
                }
            }
            else
            {
                value_0 = _S127;
            }
        }
    }
    return value_0;
}

fn leafValue_0( n_7 : EvaluationNode_0,  pixel_1 : vec2<f32>,  numeric_0 : GpuBufferRef_0) -> vec4<f32>
{
    if((n_7.Kind_1) == u32(0))
    {
        return n_7.A_0;
    }
    var _S139 : vec3<f32> = vec3<f32>(pixel_1, 1.0f);
    var p_3 : vec2<f32> = vec2<f32>(dot(n_7.T0_0.xyz, _S139), dot(n_7.T1_0.xyz, _S139));
    var _S140 : vec4<f32>;
    if((n_7.Kind_1) == u32(9))
    {
        var _S141 : vec4<f32> = imagePattern_0(n_7, p_3);
        _S140 = _S141;
    }
    else
    {
        _S140 = gradient_0(n_7, p_3, numeric_0);
    }
    return _S140;
}

fn cross2_0( a_2 : vec2<f32>,  b_4 : vec2<f32>) -> f32
{
    return a_2.x * b_4.y - a_2.y * b_4.x;
}

fn pathCoverage_0( n_8 : EvaluationNode_0,  p_4 : vec2<f32>,  data_3 : GpuBufferRef_0) -> f32
{
    var i_3 : u32 = u32(0);
    var winding_0 : i32 = i32(0);
    loop
    {
        if(i_3 < (n_8.Count_3))
        {
        }
        else
        {
            break;
        }
        var edge_0 : vec4<f32> = numericLoad_0(data_3, n_8.First_0 + i_3);
        var _S142 : vec2<f32> = edge_0.xy;
        var side_0 : f32 = cross2_0(edge_0.zw - _S142, p_4 - _S142);
        var _S143 : f32 = edge_0.y;
        var _S144 : f32 = p_4.y;
        var _S145 : bool;
        if(_S143 <= _S144)
        {
            _S145 = (edge_0.w) > _S144;
        }
        else
        {
            _S145 = false;
        }
        var _S146 : bool;
        if(_S145)
        {
            _S146 = side_0 > 0.0f;
        }
        else
        {
            _S146 = false;
        }
        var winding_1 : i32;
        if(_S146)
        {
            winding_1 = winding_0 + i32(1);
        }
        else
        {
            winding_1 = winding_0;
        }
        var _S147 : bool;
        if((edge_0.w) <= _S144)
        {
            _S147 = _S143 > _S144;
        }
        else
        {
            _S147 = false;
        }
        var _S148 : bool;
        if(_S147)
        {
            _S148 = side_0 < 0.0f;
        }
        else
        {
            _S148 = false;
        }
        if(_S148)
        {
            winding_0 = winding_1 - i32(1);
        }
        else
        {
            winding_0 = winding_1;
        }
        i_3 = i_3 + u32(1);
    }
    if((n_8.Mode_1) == u32(0))
    {
        if(winding_0 != i32(0))
        {
            winding_0 = i32(1);
        }
        else
        {
            winding_0 = i32(0);
        }
    }
    else
    {
        if((abs(winding_0) % i32(2)) != i32(0))
        {
            winding_0 = i32(1);
        }
        else
        {
            winding_0 = i32(0);
        }
    }
    return f32(winding_0);
}

fn meshCoverage_0( n_9 : EvaluationNode_0,  p_5 : vec2<f32>,  data_4 : GpuBufferRef_0) -> f32
{
    var result_0 : f32 = 0.0f;
    var i_4 : u32 = u32(0);
    loop
    {
        if(i_4 < (n_9.Count_3))
        {
        }
        else
        {
            break;
        }
        var _S149 : u32 = n_9.First_0 + i_4 * u32(3);
        var a_3 : vec4<f32> = numericLoad_0(data_4, _S149);
        var b_5 : vec4<f32> = numericLoad_0(data_4, _S149 + u32(1));
        var c_7 : vec4<f32> = numericLoad_0(data_4, _S149 + u32(2));
        var _S150 : vec2<f32> = b_5.xy;
        var _S151 : vec2<f32> = a_3.xy;
        var _S152 : vec2<f32> = c_7.xy;
        var area_0 : f32 = cross2_0(_S150 - _S151, _S152 - _S151);
        if((abs(area_0)) < 9.99999968265522539e-21f)
        {
            i_4 = i_4 + u32(1);
            continue;
        }
        var _S153 : vec2<f32> = _S152 - p_5;
        var u_3 : f32 = cross2_0(_S150 - p_5, _S153) / area_0;
        var v_0 : f32 = cross2_0(_S153, _S151 - p_5) / area_0;
        var w_0 : f32 = 1.0f - u_3 - v_0;
        var _S154 : bool;
        if(u_3 >= 0.0f)
        {
            _S154 = v_0 >= 0.0f;
        }
        else
        {
            _S154 = false;
        }
        var _S155 : bool;
        if(_S154)
        {
            _S155 = w_0 >= 0.0f;
        }
        else
        {
            _S155 = false;
        }
        var result_1 : f32;
        if(_S155)
        {
            result_1 = max(result_0, saturate(u_3 * a_3.z + v_0 * b_5.z + w_0 * c_7.z));
        }
        else
        {
            result_1 = result_0;
        }
        result_0 = result_1;
        i_4 = i_4 + u32(1);
    }
    return result_0;
}

fn shapeCoverage_0( r_0 : DrawRecord2D_0,  page_3 : DrawPageMetadata2D_0,  mask_0 : MaskDescriptor2D_0,  pixel_2 : vec2<f32>) -> f32
{
    var _S156 : vec3<f32> = r_0.InverseX_0.xyz;
    var _S157 : vec3<f32> = vec3<f32>(pixel_2, 1.0f);
    var _S158 : vec3<f32> = r_0.InverseY_0.xyz;
    var p_6 : vec2<f32> = vec2<f32>(dot(_S156, _S157), dot(_S158, _S157));
    if((r_0.Kind_0) == u32(9))
    {
        return 1.0f;
    }
    var _S159 : bool;
    var _S160 : i32;
    if((r_0.Kind_0) == u32(1))
    {
        var _S161 : vec2<f32> = r_0.Shape0_0.xy;
        if((all((p_6 >= _S161))))
        {
            _S159 = (all((p_6 < (_S161 + r_0.Shape0_0.zw))));
        }
        else
        {
            _S159 = false;
        }
        if(_S159)
        {
            _S160 = i32(1);
        }
        else
        {
            _S160 = i32(0);
        }
        return f32(_S160);
    }
    if((r_0.Kind_0) == u32(2))
    {
        var radius_0 : f32 = (bitcast<f32>((r_0.ExtraBits_0)));
        var _S162 : vec2<f32> = r_0.Shape0_0.zw;
        var halfSize_0 : vec2<f32> = _S162 / vec2<f32>(2.0f);
        var q_2 : vec2<f32> = abs(p_6 - r_0.Shape0_0.xy - halfSize_0) - halfSize_0 + vec2<f32>(radius_0);
        if((length(max(q_2, vec2<f32>(vec2<i32>(i32(0))))) + min(max(q_2.x, q_2.y), 0.0f)) <= radius_0)
        {
            _S159 = (all((_S162 > vec2<f32>(0.0f))));
        }
        else
        {
            _S159 = false;
        }
        if(_S159)
        {
            _S160 = i32(1);
        }
        else
        {
            _S160 = i32(0);
        }
        return f32(_S160);
    }
    if((r_0.Kind_0) == u32(3))
    {
        if((distance(p_6, r_0.Shape0_0.xy)) < (r_0.Shape0_0.z))
        {
            _S160 = i32(1);
        }
        else
        {
            _S160 = i32(0);
        }
        return f32(_S160);
    }
    var _S163 : vec4<f32> = vec4<f32>(0.0f);
    var _S164 : GpuTextureRef_0 = GpuTextureRef_0( u32(0), u32(0), u32(0), u32(0) );
    var _S165 : GpuSamplerRef_0 = GpuSamplerRef_0( u32(0), u32(0), u32(0), u32(0) );
    var n_10 : EvaluationNode_0;
    n_10.T0_0 = _S163;
    n_10.T1_0 = _S163;
    n_10.A_0 = _S163;
    n_10.B_0 = _S163;
    n_10.C_0 = _S163;
    n_10.D_0 = _S163;
    n_10.Kind_1 = u32(0);
    n_10.First_0 = u32(0);
    n_10.Count_3 = u32(0);
    n_10.Mode_1 = u32(0);
    n_10.Texture_1 = _S164;
    n_10.Sampler_1 = _S165;
    n_10.First_0 = r_0.PayloadOffset16_0;
    n_10.Count_3 = r_0.PayloadCount_0;
    n_10.Mode_1 = r_0.Mode_0;
    if((r_0.Kind_0) == u32(4))
    {
        return pathCoverage_0(n_10, p_6, page_3.NumericPayload_0);
    }
    if((r_0.Kind_0) == u32(5))
    {
        _S159 = true;
    }
    else
    {
        _S159 = (r_0.Kind_0) == u32(6);
    }
    if(_S159)
    {
        var p_7 : vec2<f32>;
        if((r_0.Kind_0) == u32(6))
        {
            var _S166 : vec3<f32> = vec3<f32>(floor(pixel_2) + vec2<f32>(0.5f), 1.0f);
            p_7 = vec2<f32>(dot(_S156, _S166), dot(_S158, _S166));
        }
        else
        {
            p_7 = p_6;
        }
        return meshCoverage_0(n_10, p_7, page_3.NumericPayload_0);
    }
    var _S167 : vec2<f32> = r_0.Shape0_0.xy;
    if((any((p_6 < _S167))))
    {
        _S159 = true;
    }
    else
    {
        _S159 = (any((p_6 >= (_S167 + r_0.Shape0_0.zw))));
    }
    if(_S159)
    {
        return 0.0f;
    }
    var _S168 : vec2<f32> = mask_0.Source_0.zw;
    var _S169 : vec2<f32> = r_0.Shape0_0.zw;
    var dx_1 : vec2<f32> = vec2<f32>(r_0.InverseX_0.x, r_0.InverseY_0.x) * _S168 / _S169;
    var dy_1 : vec2<f32> = vec2<f32>(r_0.InverseX_0.y, r_0.InverseY_0.y) * _S168 / _S169;
    var _S170 : vec2<f32> = mask_0.TextureSizeAndRange_0.xy;
    var sample_1 : vec4<f32> = LumyteSampleGrad_0(mask_0.Texture_0, mask_0.Sampler_0, (mask_0.Source_0.xy + (p_6 - _S167) * _S168 / _S169) / _S170, dx_1 / _S170, dy_1 / _S170);
    if((r_0.Kind_0) == u32(7))
    {
        return sample_1.x;
    }
    var distance_0 : f32;
    if((mask_0.Encoding_0) == u32(0))
    {
        distance_0 = sample_1.x;
    }
    else
    {
        var _S171 : f32 = sample_1.x;
        var _S172 : f32 = sample_1.y;
        distance_0 = max(min(_S171, _S172), min(max(_S171, _S172), sample_1.z));
    }
    return saturate(0.5f + (distance_0 - 0.5f) * mask_0.TextureSizeAndRange_0.z / max(max(length(dx_1), length(dy_1)), 9.99999993922529029e-09f));
}

fn shadeGraph_0( record_0 : DrawRecord2D_0,  page_4 : DrawPageMetadata2D_0,  mask_1 : MaskDescriptor2D_0,  outer_0 : u32,  origin_1 : vec2<f32>,  ids_1 : array<u32, i32(256)>,  count_1 : u32) -> vec4<f32>
{
    var nodes_0 : array<EvaluationNode_0, i32(8)>;
    var i_5 : u32 = u32(1);
    loop
    {
        if(i_5 < count_1)
        {
        }
        else
        {
            break;
        }
        var _S173 : u32 = min(i_5, u32(7));
        var entry_2 : DrawDirectoryEntry2D_0 = GpuBufferRef_Load_0(page_4.PaintDirectory_0, min(ids_1[min(i_5, u32(255))], page_4.PaintDirectory_0.Count_0 - u32(1)));
        var _S174 : vec4<f32> = vec4<f32>(0.0f);
        var _S175 : GpuTextureRef_0 = GpuTextureRef_0( u32(0), u32(0), u32(0), u32(0) );
        var _S176 : GpuSamplerRef_0 = GpuSamplerRef_0( u32(0), u32(0), u32(0), u32(0) );
        var n_11 : EvaluationNode_0;
        n_11.T0_0 = _S174;
        n_11.T1_0 = _S174;
        n_11.A_0 = _S174;
        n_11.B_0 = _S174;
        n_11.C_0 = _S174;
        n_11.D_0 = _S174;
        n_11.Kind_1 = u32(0);
        n_11.First_0 = u32(0);
        n_11.Count_3 = u32(0);
        n_11.Mode_1 = u32(0);
        n_11.Texture_1 = _S175;
        n_11.Sampler_1 = _S176;
        var _S177 : bool;
        if((entry_2.Kind_2) <= u32(5))
        {
            _S177 = true;
        }
        else
        {
            _S177 = (entry_2.Kind_2) == u32(9);
        }
        if(_S177)
        {
            n_11 = paintLeaf_0(page_4, entry_2);
            if((entry_2.Kind_2) == u32(9))
            {
                n_11.First_0 = findId_0(ids_1, count_1, n_11.First_0);
            }
        }
        else
        {
            var cell_0 : vec4<f32> = GpuBufferRef_Load_1(page_4.NumericPayload_0, min(entry_2.PayloadOffset16_1, page_4.NumericPayload_0.Count_0 - u32(1)));
            var data_5 : vec4<u32> = (bitcast<vec4<u32>>((cell_0)));
            n_11.First_0 = findId_0(ids_1, count_1, data_5.x);
            if((entry_2.Kind_2) == u32(6))
            {
                n_11.Kind_1 = u32(10);
                n_11.A_0 = vec4<f32>(cell_0.y, 0.0f, 0.0f, 0.0f);
            }
            else
            {
                if((entry_2.Kind_2) == u32(7))
                {
                    n_11.Kind_1 = u32(12);
                    n_11.Count_3 = findId_0(ids_1, count_1, data_5.y);
                    n_11.Mode_1 = data_5.z;
                }
                else
                {
                    if((entry_2.Kind_2) == u32(8))
                    {
                        n_11.Kind_1 = u32(18);
                        n_11.Mode_1 = clipBits_0(page_4, data_5.y, origin_1);
                    }
                }
            }
        }
        nodes_0[_S173] = n_11;
        i_5 = i_5 + u32(1);
    }
    var _S178 : vec4<f32> = vec4<f32>(vec4<i32>(i32(0)));
    var sample_2 : u32 = u32(0);
    var result_2 : vec4<f32> = _S178;
    loop
    {
        if(sample_2 < u32(16))
        {
        }
        else
        {
            break;
        }
        if(((((outer_0 >> (sample_2))) & (u32(1)))) == u32(0))
        {
            sample_2 = sample_2 + u32(1);
            continue;
        }
        var pixel_3 : vec2<f32> = origin_1 + (vec2<f32>(f32(sample_2 % u32(4)), f32(sample_2 / u32(4))) + vec2<f32>(0.5f)) / vec2<f32>(4.0f);
        var values_0 : array<vec4<f32>, i32(8)>;
        values_0[i32(0)] = _S178;
        i_5 = u32(1);
        loop
        {
            if(i_5 < count_1)
            {
            }
            else
            {
                break;
            }
            var _S179 : u32 = min(i_5, u32(7));
            var n_12 : EvaluationNode_0 = nodes_0[_S179];
            var value_1 : vec4<f32>;
            if((nodes_0[_S179].Kind_1) == u32(10))
            {
                value_1 = values_0[min(n_12.First_0, u32(7))] * vec4<f32>(n_12.A_0.x);
            }
            else
            {
                if((n_12.Kind_1) == u32(12))
                {
                    value_1 = composite_0(values_0[min(n_12.First_0, u32(7))], values_0[min(n_12.Count_3, u32(7))], n_12.Mode_1);
                }
                else
                {
                    if((n_12.Kind_1) == u32(18))
                    {
                        if((((((n_12.Mode_1) >> (sample_2))) & (u32(1)))) != u32(0))
                        {
                            value_1 = values_0[min(n_12.First_0, u32(7))];
                        }
                        else
                        {
                            value_1 = _S178;
                        }
                    }
                    else
                    {
                        if((n_12.Kind_1) == u32(15))
                        {
                            var _S180 : vec3<f32> = vec3<f32>(pixel_3, 1.0f);
                            var _S181 : f32 = distanceFieldCoverage_0(n_12, vec2<f32>(dot(n_12.T0_0.xyz, _S180), dot(n_12.T1_0.xyz, _S180)));
                            value_1 = values_0[min(n_12.First_0, u32(7))] * vec4<f32>(_S181);
                        }
                        else
                        {
                            var _S182 : vec4<f32> = leafValue_0(n_12, pixel_3, page_4.NumericPayload_0);
                            value_1 = _S182;
                        }
                    }
                }
            }
            values_0[_S179] = value_1;
            i_5 = i_5 + u32(1);
        }
        result_2 = result_2 + vec4<f32>(shapeCoverage_0(record_0, page_4, mask_1, pixel_3)) * values_0[min(count_1 - u32(1), u32(7))];
        sample_2 = sample_2 + u32(1);
    }
    return result_2 / vec4<f32>(16.0f);
}

fn GpuBufferRef_Load_3( this_3 : GpuBufferRef_0,  index_6 : u32) -> DrawPageMetadata2D_0
{
var result:DrawPageMetadata2D_0;
switch lumyteMap_0[this_3.Id_0].z {
case 0: { result = GpuBufferRef_Load_3_lumyte_pool_0(this_3, index_6); }
case 1: { result = GpuBufferRef_Load_3_lumyte_pool_1(this_3, index_6); }
case 2: { result = GpuBufferRef_Load_3_lumyte_pool_2(this_3, index_6); }
case 3: { result = GpuBufferRef_Load_3_lumyte_pool_3(this_3, index_6); }
case 4: { result = GpuBufferRef_Load_3_lumyte_pool_4(this_3, index_6); }
default: {}
}
return result;
}

fn GpuBufferRef_Load_4( this_4 : GpuBufferRef_0,  index_7 : u32) -> DrawRecord2D_0
{
var result:DrawRecord2D_0;
switch lumyteMap_0[this_4.Id_0].z {
case 0: { result = GpuBufferRef_Load_4_lumyte_pool_0(this_4, index_7); }
case 1: { result = GpuBufferRef_Load_4_lumyte_pool_1(this_4, index_7); }
case 2: { result = GpuBufferRef_Load_4_lumyte_pool_2(this_4, index_7); }
case 3: { result = GpuBufferRef_Load_4_lumyte_pool_3(this_4, index_7); }
case 4: { result = GpuBufferRef_Load_4_lumyte_pool_4(this_4, index_7); }
default: {}
}
return result;
}

struct DrawRangeArguments2D_0
{
     Records_0 : GpuBufferRef_0,
     PageMetadata_0 : GpuBufferRef_0,
     FirstRecord_0 : u32,
     RecordCount_0 : u32,
     TargetSize_0 : vec2<f32>,
     PixelOrigin_0 : vec2<f32>,
     Reserved0_2 : u32,
     Reserved1_2 : u32,
};

fn unpackAnyValue64_0( _S247 : AnyValue64) -> DrawRangeArguments2D_0
{
    var _S248 : DrawRangeArguments2D_0;
    _S248.Records_0.Id_0 = _S247.field0_0;
    _S248.Records_0.Offset_0 = _S247.field1_0;
    _S248.Records_0.Count_0 = _S247.field2_0;
    _S248.Records_0.Reserved_0 = _S247.field3_0;
    _S248.PageMetadata_0.Id_0 = _S247.field4_0;
    _S248.PageMetadata_0.Offset_0 = _S247.field5_0;
    _S248.PageMetadata_0.Count_0 = _S247.field6_0;
    _S248.PageMetadata_0.Reserved_0 = _S247.field7_0;
    _S248.FirstRecord_0 = _S247.field8_0;
    _S248.RecordCount_0 = _S247.field9_0;
    _S248.TargetSize_0[i32(0)] = bitcast<f32>(_S247.field10_0);
    _S248.TargetSize_0[i32(1)] = bitcast<f32>(_S247.field11_0);
    _S248.PixelOrigin_0[i32(0)] = bitcast<f32>(_S247.field12_0);
    _S248.PixelOrigin_0[i32(1)] = bitcast<f32>(_S247.field13_0);
    _S248.Reserved0_2 = _S247.field14_0;
    _S248.Reserved1_2 = _S247.field15_0;
    return _S248;
}

fn LumyteRootWire_Load_0() -> DrawRangeArguments2D_0
{
    var words_0 : array<u32, i32(16)>;
    words_0[u32(0)] = _lumyte_wire_arguments_0.Words_0[u32(0)][u32(0)];
    words_0[u32(1)] = _lumyte_wire_arguments_0.Words_0[u32(0)][u32(1)];
    words_0[u32(2)] = _lumyte_wire_arguments_0.Words_0[u32(0)][u32(2)];
    words_0[u32(3)] = _lumyte_wire_arguments_0.Words_0[u32(0)][u32(3)];
    words_0[u32(4)] = _lumyte_wire_arguments_0.Words_0[u32(1)][u32(0)];
    words_0[u32(5)] = _lumyte_wire_arguments_0.Words_0[u32(1)][u32(1)];
    words_0[u32(6)] = _lumyte_wire_arguments_0.Words_0[u32(1)][u32(2)];
    words_0[u32(7)] = _lumyte_wire_arguments_0.Words_0[u32(1)][u32(3)];
    words_0[u32(8)] = _lumyte_wire_arguments_0.Words_0[u32(2)][u32(0)];
    words_0[u32(9)] = _lumyte_wire_arguments_0.Words_0[u32(2)][u32(1)];
    words_0[u32(10)] = _lumyte_wire_arguments_0.Words_0[u32(2)][u32(2)];
    words_0[u32(11)] = _lumyte_wire_arguments_0.Words_0[u32(2)][u32(3)];
    words_0[u32(12)] = _lumyte_wire_arguments_0.Words_0[u32(3)][u32(0)];
    words_0[u32(13)] = _lumyte_wire_arguments_0.Words_0[u32(3)][u32(1)];
    words_0[u32(14)] = _lumyte_wire_arguments_0.Words_0[u32(3)][u32(2)];
    words_0[u32(15)] = _lumyte_wire_arguments_0.Words_0[u32(3)][u32(3)];
    return unpackAnyValue64_0(packAnyValue64_0(words_0));
}

fn _S249() -> DrawRangeArguments2D_0
{
    return LumyteRootWire_Load_0();
}

var<private> arguments_0 : DrawRangeArguments2D_0;

fn loadMask_0( page_5 : DrawPageMetadata2D_0,  index_8 : u32) -> MaskDescriptor2D_0
{
    var _S250 : vec4<f32> = vec4<f32>(0.0f);
    var _S251 : GpuTextureRef_0 = GpuTextureRef_0( u32(0), u32(0), u32(0), u32(0) );
    var _S252 : GpuSamplerRef_0 = GpuSamplerRef_0( u32(0), u32(0), u32(0), u32(0) );
    var _S253 : MaskDescriptor2D_0 = MaskDescriptor2D_0( _S250, _S250, u32(0), u32(0), u32(0), u32(0), _S251, _S252 );
    return _S253;
}

fn reachable_0( page_6 : DrawPageMetadata2D_0,  root_1 : u32,  ids_2 : ptr<function, array<u32, i32(256)>>) -> u32
{
    var pendingCount_0 : u32;
    var _S254 : bool;
    var pending_0 : array<u32, i32(256)>;
    pending_0[i32(0)] = root_1;
    (*ids_2)[i32(0)] = u32(0);
    var pendingCount_1 : u32 = u32(1);
    var count_2 : u32 = u32(1);
    loop
    {
        if(pendingCount_1 > u32(0))
        {
        }
        else
        {
            break;
        }
        var pendingCount_2 : u32 = pendingCount_1 - u32(1);
        var id_2 : u32 = pending_0[min(pendingCount_2, u32(255))];
        if((pending_0[min(pendingCount_2, u32(255))]) == u32(0))
        {
            _S254 = true;
        }
        else
        {
            _S254 = (findId_0((*ids_2), count_2, id_2)) != u32(0);
        }
        if(_S254)
        {
            pendingCount_1 = pendingCount_2;
            continue;
        }
        var _S255 : u32 = count_2 + u32(1);
        (*ids_2)[count_2] = id_2;
        var entry_3 : DrawDirectoryEntry2D_0 = GpuBufferRef_Load_0(page_6.PaintDirectory_0, min(id_2, page_6.PaintDirectory_0.Count_0 - u32(1)));
        var children_0 : vec2<u32> = vec2<u32>(vec2<i32>(i32(0)));
        var _S256 : bool;
        if((entry_3.Kind_2) == u32(6))
        {
            _S256 = true;
        }
        else
        {
            _S256 = (entry_3.Kind_2) == u32(7);
        }
        var _S257 : bool;
        if(_S256)
        {
            _S257 = true;
        }
        else
        {
            _S257 = (entry_3.Kind_2) == u32(8);
        }
        if(_S257)
        {
            var data_6 : vec4<u32> = (bitcast<vec4<u32>>((GpuBufferRef_Load_1(page_6.NumericPayload_0, min(entry_3.PayloadOffset16_1, page_6.NumericPayload_0.Count_0 - u32(1))))));
            children_0[i32(0)] = data_6.x;
            if((entry_3.Kind_2) == u32(7))
            {
                children_0[i32(1)] = data_6.y;
            }
        }
        else
        {
            if((entry_3.Kind_2) == u32(9))
            {
                children_0[i32(0)] = loadImage_0(page_6, entry_3.PayloadOffset16_1 / u32(8)).ChildId_0;
            }
        }
        if((children_0.x) != u32(0))
        {
            var _S258 : u32 = pendingCount_2 + u32(1);
            pending_0[pendingCount_2] = children_0.x;
            pendingCount_0 = _S258;
        }
        else
        {
            pendingCount_0 = pendingCount_2;
        }
        if((children_0.y) != u32(0))
        {
            var _S259 : u32 = pendingCount_0 + u32(1);
            pending_0[pendingCount_0] = children_0.y;
            pendingCount_1 = _S259;
        }
        else
        {
            pendingCount_1 = pendingCount_0;
        }
        count_2 = _S255;
    }
    pendingCount_0 = u32(1);
    loop
    {
        if(pendingCount_0 < count_2)
        {
        }
        else
        {
            break;
        }
        var id_3 : u32 = (*ids_2)[pendingCount_0];
        var j_0 : u32 = pendingCount_0;
        loop
        {
            var _S260 : bool = j_0 > u32(0);
            if(_S260)
            {
                if(_S260)
                {
                    pendingCount_1 = j_0 - u32(1);
                }
                else
                {
                    pendingCount_1 = u32(0);
                }
                _S254 = ((*ids_2)[pendingCount_1]) > id_3;
            }
            else
            {
                _S254 = false;
            }
            if(_S254)
            {
            }
            else
            {
                break;
            }
            var _S261 : u32 = j_0 - u32(1);
            (*ids_2)[j_0] = (*ids_2)[_S261];
            j_0 = _S261;
        }
        (*ids_2)[j_0] = id_3;
        pendingCount_0 = pendingCount_0 + u32(1);
    }
    return count_2;
}

struct pixelOutput_0
{
    @location(0) output_0 : vec4<f32>,
};

struct pixelInput_0
{
    @interpolate(flat) @location(0) index_9 : u32,
};

@fragment
fn main( _S262 : pixelInput_0, @builtin(position) position_0 : vec4<f32>) -> pixelOutput_0
{
    arguments_0 = _S249();
    var record_1 : DrawRecord2D_0 = GpuBufferRef_Load_4(arguments_0.Records_0, min(_S262.index_9, arguments_0.Records_0.Count_0 - u32(1)));
    var page_7 : DrawPageMetadata2D_0 = GpuBufferRef_Load_3(arguments_0.PageMetadata_0, u32(0));
    var root_2 : DrawDirectoryEntry2D_0 = GpuBufferRef_Load_0(page_7.PaintDirectory_0, min(record_1.PaintId_0, page_7.PaintDirectory_0.Count_0 - u32(1)));
    if((root_2.Kind_2) == u32(0))
    {
        var _S263 : pixelOutput_0 = pixelOutput_0( vec4<f32>(vec4<i32>(i32(0))) );
        return _S263;
    }
    var origin_2 : vec2<f32> = floor(position_0.xy);
    var outer_1 : u32 = clipBits_0(page_7, record_1.ClipId_0, origin_2);
    if(outer_1 == u32(0))
    {
        var _S264 : pixelOutput_0 = pixelOutput_0( vec4<f32>(vec4<i32>(i32(0))) );
        return _S264;
    }
    var _S265 : vec4<f32> = vec4<f32>(0.0f);
    var _S266 : GpuTextureRef_0 = GpuTextureRef_0( u32(0), u32(0), u32(0), u32(0) );
    var _S267 : GpuSamplerRef_0 = GpuSamplerRef_0( u32(0), u32(0), u32(0), u32(0) );
    var _S268 : bool;
    if((record_1.Kind_0) == u32(7))
    {
        _S268 = true;
    }
    else
    {
        _S268 = (record_1.Kind_0) == u32(8);
    }
    var mask_2 : MaskDescriptor2D_0;
    if(_S268)
    {
        mask_2 = loadMask_0(page_7, record_1.PayloadOffset16_0 / u32(5));
    }
    else
    {
        mask_2.Source_0 = _S265;
        mask_2.TextureSizeAndRange_0 = _S265;
        mask_2.Encoding_0 = u32(0);
        mask_2.Reserved0_0 = u32(0);
        mask_2.Reserved1_0 = u32(0);
        mask_2.Reserved2_0 = u32(0);
        mask_2.Texture_0 = _S266;
        mask_2.Sampler_0 = _S267;
    }
    if((root_2.Kind_2) <= u32(5))
    {
        var _S269 : EvaluationNode_0 = paintLeaf_0(page_7, root_2);
        var _S270 : vec4<f32> = vec4<f32>(vec4<i32>(i32(0)));
        var sample_3 : u32 = u32(0);
        var result_3 : vec4<f32> = _S270;
        loop
        {
            if(sample_3 < u32(16))
            {
            }
            else
            {
                break;
            }
            if(((((outer_1 >> (sample_3))) & (u32(1)))) == u32(0))
            {
                sample_3 = sample_3 + u32(1);
                continue;
            }
            var pixel_4 : vec2<f32> = origin_2 + (vec2<f32>(f32(sample_3 % u32(4)), f32(sample_3 / u32(4))) + vec2<f32>(0.5f)) / vec2<f32>(4.0f);
            var _S271 : f32 = shapeCoverage_0(record_1, page_7, mask_2, pixel_4);
            var _S272 : vec4<f32> = leafValue_0(_S269, pixel_4, page_7.NumericPayload_0);
            result_3 = result_3 + vec4<f32>(_S271) * _S272;
            sample_3 = sample_3 + u32(1);
        }
        var _S273 : pixelOutput_0 = pixelOutput_0( result_3 / vec4<f32>(16.0f) );
        return _S273;
    }
    var ids_3 : array<u32, i32(256)>;
    var count_3 : u32 = reachable_0(page_7, record_1.PaintId_0, &(ids_3));
    var _S274 : vec4<f32> = shadeGraph_0(record_1, page_7, mask_2, outer_1, origin_2, ids_3, count_3);
    var _S275 : pixelOutput_0 = pixelOutput_0( _S274 );
    return _S275;
}



fn GpuBufferRef_Load_4_lumyte_pool_0( this_4 : GpuBufferRef_0,  index_7 : u32) -> DrawRecord2D_0
{
    var _S205 : u32 = this_4.Offset_0 + index_7 * u32(96);
    var _S206 : u32 = lumyteBuffer0_0[(_S205)/4];
    var _S207 : u32 = lumyteBuffer0_0[(_S205 + u32(4))/4];
    var _S208 : u32 = lumyteBuffer0_0[(_S205 + u32(8))/4];
    var _S209 : u32 = lumyteBuffer0_0[(_S205 + u32(12))/4];
    var _S210 : u32 = lumyteBuffer0_0[(_S205 + u32(16))/4];
    var _S211 : f32 = bitcast<f32>(_S210);
    var _S212 : u32 = lumyteBuffer0_0[(_S205 + u32(20))/4];
    var _S213 : f32 = bitcast<f32>(_S212);
    var _S214 : u32 = lumyteBuffer0_0[(_S205 + u32(24))/4];
    var _S215 : f32 = bitcast<f32>(_S214);
    var _S216 : u32 = lumyteBuffer0_0[(_S205 + u32(28))/4];
    var _S217 : vec4<f32> = vec4<f32>(_S211, _S213, _S215, bitcast<f32>(_S216));
    var _S218 : u32 = lumyteBuffer0_0[(_S205 + u32(32))/4];
    var _S219 : f32 = bitcast<f32>(_S218);
    var _S220 : u32 = lumyteBuffer0_0[(_S205 + u32(36))/4];
    var _S221 : f32 = bitcast<f32>(_S220);
    var _S222 : u32 = lumyteBuffer0_0[(_S205 + u32(40))/4];
    var _S223 : f32 = bitcast<f32>(_S222);
    var _S224 : u32 = lumyteBuffer0_0[(_S205 + u32(44))/4];
    var _S225 : vec4<f32> = vec4<f32>(_S219, _S221, _S223, bitcast<f32>(_S224));
    var _S226 : u32 = lumyteBuffer0_0[(_S205 + u32(48))/4];
    var _S227 : f32 = bitcast<f32>(_S226);
    var _S228 : u32 = lumyteBuffer0_0[(_S205 + u32(52))/4];
    var _S229 : f32 = bitcast<f32>(_S228);
    var _S230 : u32 = lumyteBuffer0_0[(_S205 + u32(56))/4];
    var _S231 : f32 = bitcast<f32>(_S230);
    var _S232 : u32 = lumyteBuffer0_0[(_S205 + u32(60))/4];
    var _S233 : vec4<f32> = vec4<f32>(_S227, _S229, _S231, bitcast<f32>(_S232));
    var _S234 : u32 = lumyteBuffer0_0[(_S205 + u32(64))/4];
    var _S235 : f32 = bitcast<f32>(_S234);
    var _S236 : u32 = lumyteBuffer0_0[(_S205 + u32(68))/4];
    var _S237 : f32 = bitcast<f32>(_S236);
    var _S238 : u32 = lumyteBuffer0_0[(_S205 + u32(72))/4];
    var _S239 : f32 = bitcast<f32>(_S238);
    var _S240 : u32 = lumyteBuffer0_0[(_S205 + u32(76))/4];
    var _S241 : vec4<f32> = vec4<f32>(_S235, _S237, _S239, bitcast<f32>(_S240));
    var _S242 : u32 = lumyteBuffer0_0[(_S205 + u32(80))/4];
    var _S243 : u32 = lumyteBuffer0_0[(_S205 + u32(84))/4];
    var _S244 : u32 = lumyteBuffer0_0[(_S205 + u32(88))/4];
    var _S245 : u32 = lumyteBuffer0_0[(_S205 + u32(92))/4];
    var _S246 : DrawRecord2D_0 = DrawRecord2D_0( _S206, _S207, _S208, _S209, _S217, _S225, _S233, _S241, _S242, _S243, _S244, _S245 );
    return _S246;
}

fn GpuBufferRef_Load_4_lumyte_pool_1( this_4 : GpuBufferRef_0,  index_7 : u32) -> DrawRecord2D_0
{
    var _S205 : u32 = this_4.Offset_0 + index_7 * u32(96);
    var _S206 : u32 = lumyteBuffer1_0[(_S205)/4];
    var _S207 : u32 = lumyteBuffer1_0[(_S205 + u32(4))/4];
    var _S208 : u32 = lumyteBuffer1_0[(_S205 + u32(8))/4];
    var _S209 : u32 = lumyteBuffer1_0[(_S205 + u32(12))/4];
    var _S210 : u32 = lumyteBuffer1_0[(_S205 + u32(16))/4];
    var _S211 : f32 = bitcast<f32>(_S210);
    var _S212 : u32 = lumyteBuffer1_0[(_S205 + u32(20))/4];
    var _S213 : f32 = bitcast<f32>(_S212);
    var _S214 : u32 = lumyteBuffer1_0[(_S205 + u32(24))/4];
    var _S215 : f32 = bitcast<f32>(_S214);
    var _S216 : u32 = lumyteBuffer1_0[(_S205 + u32(28))/4];
    var _S217 : vec4<f32> = vec4<f32>(_S211, _S213, _S215, bitcast<f32>(_S216));
    var _S218 : u32 = lumyteBuffer1_0[(_S205 + u32(32))/4];
    var _S219 : f32 = bitcast<f32>(_S218);
    var _S220 : u32 = lumyteBuffer1_0[(_S205 + u32(36))/4];
    var _S221 : f32 = bitcast<f32>(_S220);
    var _S222 : u32 = lumyteBuffer1_0[(_S205 + u32(40))/4];
    var _S223 : f32 = bitcast<f32>(_S222);
    var _S224 : u32 = lumyteBuffer1_0[(_S205 + u32(44))/4];
    var _S225 : vec4<f32> = vec4<f32>(_S219, _S221, _S223, bitcast<f32>(_S224));
    var _S226 : u32 = lumyteBuffer1_0[(_S205 + u32(48))/4];
    var _S227 : f32 = bitcast<f32>(_S226);
    var _S228 : u32 = lumyteBuffer1_0[(_S205 + u32(52))/4];
    var _S229 : f32 = bitcast<f32>(_S228);
    var _S230 : u32 = lumyteBuffer1_0[(_S205 + u32(56))/4];
    var _S231 : f32 = bitcast<f32>(_S230);
    var _S232 : u32 = lumyteBuffer1_0[(_S205 + u32(60))/4];
    var _S233 : vec4<f32> = vec4<f32>(_S227, _S229, _S231, bitcast<f32>(_S232));
    var _S234 : u32 = lumyteBuffer1_0[(_S205 + u32(64))/4];
    var _S235 : f32 = bitcast<f32>(_S234);
    var _S236 : u32 = lumyteBuffer1_0[(_S205 + u32(68))/4];
    var _S237 : f32 = bitcast<f32>(_S236);
    var _S238 : u32 = lumyteBuffer1_0[(_S205 + u32(72))/4];
    var _S239 : f32 = bitcast<f32>(_S238);
    var _S240 : u32 = lumyteBuffer1_0[(_S205 + u32(76))/4];
    var _S241 : vec4<f32> = vec4<f32>(_S235, _S237, _S239, bitcast<f32>(_S240));
    var _S242 : u32 = lumyteBuffer1_0[(_S205 + u32(80))/4];
    var _S243 : u32 = lumyteBuffer1_0[(_S205 + u32(84))/4];
    var _S244 : u32 = lumyteBuffer1_0[(_S205 + u32(88))/4];
    var _S245 : u32 = lumyteBuffer1_0[(_S205 + u32(92))/4];
    var _S246 : DrawRecord2D_0 = DrawRecord2D_0( _S206, _S207, _S208, _S209, _S217, _S225, _S233, _S241, _S242, _S243, _S244, _S245 );
    return _S246;
}

fn GpuBufferRef_Load_4_lumyte_pool_2( this_4 : GpuBufferRef_0,  index_7 : u32) -> DrawRecord2D_0
{
    var _S205 : u32 = this_4.Offset_0 + index_7 * u32(96);
    var _S206 : u32 = lumyteBuffer2_0[(_S205)/4];
    var _S207 : u32 = lumyteBuffer2_0[(_S205 + u32(4))/4];
    var _S208 : u32 = lumyteBuffer2_0[(_S205 + u32(8))/4];
    var _S209 : u32 = lumyteBuffer2_0[(_S205 + u32(12))/4];
    var _S210 : u32 = lumyteBuffer2_0[(_S205 + u32(16))/4];
    var _S211 : f32 = bitcast<f32>(_S210);
    var _S212 : u32 = lumyteBuffer2_0[(_S205 + u32(20))/4];
    var _S213 : f32 = bitcast<f32>(_S212);
    var _S214 : u32 = lumyteBuffer2_0[(_S205 + u32(24))/4];
    var _S215 : f32 = bitcast<f32>(_S214);
    var _S216 : u32 = lumyteBuffer2_0[(_S205 + u32(28))/4];
    var _S217 : vec4<f32> = vec4<f32>(_S211, _S213, _S215, bitcast<f32>(_S216));
    var _S218 : u32 = lumyteBuffer2_0[(_S205 + u32(32))/4];
    var _S219 : f32 = bitcast<f32>(_S218);
    var _S220 : u32 = lumyteBuffer2_0[(_S205 + u32(36))/4];
    var _S221 : f32 = bitcast<f32>(_S220);
    var _S222 : u32 = lumyteBuffer2_0[(_S205 + u32(40))/4];
    var _S223 : f32 = bitcast<f32>(_S222);
    var _S224 : u32 = lumyteBuffer2_0[(_S205 + u32(44))/4];
    var _S225 : vec4<f32> = vec4<f32>(_S219, _S221, _S223, bitcast<f32>(_S224));
    var _S226 : u32 = lumyteBuffer2_0[(_S205 + u32(48))/4];
    var _S227 : f32 = bitcast<f32>(_S226);
    var _S228 : u32 = lumyteBuffer2_0[(_S205 + u32(52))/4];
    var _S229 : f32 = bitcast<f32>(_S228);
    var _S230 : u32 = lumyteBuffer2_0[(_S205 + u32(56))/4];
    var _S231 : f32 = bitcast<f32>(_S230);
    var _S232 : u32 = lumyteBuffer2_0[(_S205 + u32(60))/4];
    var _S233 : vec4<f32> = vec4<f32>(_S227, _S229, _S231, bitcast<f32>(_S232));
    var _S234 : u32 = lumyteBuffer2_0[(_S205 + u32(64))/4];
    var _S235 : f32 = bitcast<f32>(_S234);
    var _S236 : u32 = lumyteBuffer2_0[(_S205 + u32(68))/4];
    var _S237 : f32 = bitcast<f32>(_S236);
    var _S238 : u32 = lumyteBuffer2_0[(_S205 + u32(72))/4];
    var _S239 : f32 = bitcast<f32>(_S238);
    var _S240 : u32 = lumyteBuffer2_0[(_S205 + u32(76))/4];
    var _S241 : vec4<f32> = vec4<f32>(_S235, _S237, _S239, bitcast<f32>(_S240));
    var _S242 : u32 = lumyteBuffer2_0[(_S205 + u32(80))/4];
    var _S243 : u32 = lumyteBuffer2_0[(_S205 + u32(84))/4];
    var _S244 : u32 = lumyteBuffer2_0[(_S205 + u32(88))/4];
    var _S245 : u32 = lumyteBuffer2_0[(_S205 + u32(92))/4];
    var _S246 : DrawRecord2D_0 = DrawRecord2D_0( _S206, _S207, _S208, _S209, _S217, _S225, _S233, _S241, _S242, _S243, _S244, _S245 );
    return _S246;
}

fn GpuBufferRef_Load_4_lumyte_pool_3( this_4 : GpuBufferRef_0,  index_7 : u32) -> DrawRecord2D_0
{
    var _S205 : u32 = this_4.Offset_0 + index_7 * u32(96);
    var _S206 : u32 = lumyteBuffer3_0[(_S205)/4];
    var _S207 : u32 = lumyteBuffer3_0[(_S205 + u32(4))/4];
    var _S208 : u32 = lumyteBuffer3_0[(_S205 + u32(8))/4];
    var _S209 : u32 = lumyteBuffer3_0[(_S205 + u32(12))/4];
    var _S210 : u32 = lumyteBuffer3_0[(_S205 + u32(16))/4];
    var _S211 : f32 = bitcast<f32>(_S210);
    var _S212 : u32 = lumyteBuffer3_0[(_S205 + u32(20))/4];
    var _S213 : f32 = bitcast<f32>(_S212);
    var _S214 : u32 = lumyteBuffer3_0[(_S205 + u32(24))/4];
    var _S215 : f32 = bitcast<f32>(_S214);
    var _S216 : u32 = lumyteBuffer3_0[(_S205 + u32(28))/4];
    var _S217 : vec4<f32> = vec4<f32>(_S211, _S213, _S215, bitcast<f32>(_S216));
    var _S218 : u32 = lumyteBuffer3_0[(_S205 + u32(32))/4];
    var _S219 : f32 = bitcast<f32>(_S218);
    var _S220 : u32 = lumyteBuffer3_0[(_S205 + u32(36))/4];
    var _S221 : f32 = bitcast<f32>(_S220);
    var _S222 : u32 = lumyteBuffer3_0[(_S205 + u32(40))/4];
    var _S223 : f32 = bitcast<f32>(_S222);
    var _S224 : u32 = lumyteBuffer3_0[(_S205 + u32(44))/4];
    var _S225 : vec4<f32> = vec4<f32>(_S219, _S221, _S223, bitcast<f32>(_S224));
    var _S226 : u32 = lumyteBuffer3_0[(_S205 + u32(48))/4];
    var _S227 : f32 = bitcast<f32>(_S226);
    var _S228 : u32 = lumyteBuffer3_0[(_S205 + u32(52))/4];
    var _S229 : f32 = bitcast<f32>(_S228);
    var _S230 : u32 = lumyteBuffer3_0[(_S205 + u32(56))/4];
    var _S231 : f32 = bitcast<f32>(_S230);
    var _S232 : u32 = lumyteBuffer3_0[(_S205 + u32(60))/4];
    var _S233 : vec4<f32> = vec4<f32>(_S227, _S229, _S231, bitcast<f32>(_S232));
    var _S234 : u32 = lumyteBuffer3_0[(_S205 + u32(64))/4];
    var _S235 : f32 = bitcast<f32>(_S234);
    var _S236 : u32 = lumyteBuffer3_0[(_S205 + u32(68))/4];
    var _S237 : f32 = bitcast<f32>(_S236);
    var _S238 : u32 = lumyteBuffer3_0[(_S205 + u32(72))/4];
    var _S239 : f32 = bitcast<f32>(_S238);
    var _S240 : u32 = lumyteBuffer3_0[(_S205 + u32(76))/4];
    var _S241 : vec4<f32> = vec4<f32>(_S235, _S237, _S239, bitcast<f32>(_S240));
    var _S242 : u32 = lumyteBuffer3_0[(_S205 + u32(80))/4];
    var _S243 : u32 = lumyteBuffer3_0[(_S205 + u32(84))/4];
    var _S244 : u32 = lumyteBuffer3_0[(_S205 + u32(88))/4];
    var _S245 : u32 = lumyteBuffer3_0[(_S205 + u32(92))/4];
    var _S246 : DrawRecord2D_0 = DrawRecord2D_0( _S206, _S207, _S208, _S209, _S217, _S225, _S233, _S241, _S242, _S243, _S244, _S245 );
    return _S246;
}

fn GpuBufferRef_Load_4_lumyte_pool_4( this_4 : GpuBufferRef_0,  index_7 : u32) -> DrawRecord2D_0
{
    var _S205 : u32 = this_4.Offset_0 + index_7 * u32(96);
    var _S206 : u32 = lumyteBuffer4_0[(_S205)/4];
    var _S207 : u32 = lumyteBuffer4_0[(_S205 + u32(4))/4];
    var _S208 : u32 = lumyteBuffer4_0[(_S205 + u32(8))/4];
    var _S209 : u32 = lumyteBuffer4_0[(_S205 + u32(12))/4];
    var _S210 : u32 = lumyteBuffer4_0[(_S205 + u32(16))/4];
    var _S211 : f32 = bitcast<f32>(_S210);
    var _S212 : u32 = lumyteBuffer4_0[(_S205 + u32(20))/4];
    var _S213 : f32 = bitcast<f32>(_S212);
    var _S214 : u32 = lumyteBuffer4_0[(_S205 + u32(24))/4];
    var _S215 : f32 = bitcast<f32>(_S214);
    var _S216 : u32 = lumyteBuffer4_0[(_S205 + u32(28))/4];
    var _S217 : vec4<f32> = vec4<f32>(_S211, _S213, _S215, bitcast<f32>(_S216));
    var _S218 : u32 = lumyteBuffer4_0[(_S205 + u32(32))/4];
    var _S219 : f32 = bitcast<f32>(_S218);
    var _S220 : u32 = lumyteBuffer4_0[(_S205 + u32(36))/4];
    var _S221 : f32 = bitcast<f32>(_S220);
    var _S222 : u32 = lumyteBuffer4_0[(_S205 + u32(40))/4];
    var _S223 : f32 = bitcast<f32>(_S222);
    var _S224 : u32 = lumyteBuffer4_0[(_S205 + u32(44))/4];
    var _S225 : vec4<f32> = vec4<f32>(_S219, _S221, _S223, bitcast<f32>(_S224));
    var _S226 : u32 = lumyteBuffer4_0[(_S205 + u32(48))/4];
    var _S227 : f32 = bitcast<f32>(_S226);
    var _S228 : u32 = lumyteBuffer4_0[(_S205 + u32(52))/4];
    var _S229 : f32 = bitcast<f32>(_S228);
    var _S230 : u32 = lumyteBuffer4_0[(_S205 + u32(56))/4];
    var _S231 : f32 = bitcast<f32>(_S230);
    var _S232 : u32 = lumyteBuffer4_0[(_S205 + u32(60))/4];
    var _S233 : vec4<f32> = vec4<f32>(_S227, _S229, _S231, bitcast<f32>(_S232));
    var _S234 : u32 = lumyteBuffer4_0[(_S205 + u32(64))/4];
    var _S235 : f32 = bitcast<f32>(_S234);
    var _S236 : u32 = lumyteBuffer4_0[(_S205 + u32(68))/4];
    var _S237 : f32 = bitcast<f32>(_S236);
    var _S238 : u32 = lumyteBuffer4_0[(_S205 + u32(72))/4];
    var _S239 : f32 = bitcast<f32>(_S238);
    var _S240 : u32 = lumyteBuffer4_0[(_S205 + u32(76))/4];
    var _S241 : vec4<f32> = vec4<f32>(_S235, _S237, _S239, bitcast<f32>(_S240));
    var _S242 : u32 = lumyteBuffer4_0[(_S205 + u32(80))/4];
    var _S243 : u32 = lumyteBuffer4_0[(_S205 + u32(84))/4];
    var _S244 : u32 = lumyteBuffer4_0[(_S205 + u32(88))/4];
    var _S245 : u32 = lumyteBuffer4_0[(_S205 + u32(92))/4];
    var _S246 : DrawRecord2D_0 = DrawRecord2D_0( _S206, _S207, _S208, _S209, _S217, _S225, _S233, _S241, _S242, _S243, _S244, _S245 );
    return _S246;
}

fn GpuBufferRef_Load_3_lumyte_pool_0( this_3 : GpuBufferRef_0,  index_6 : u32) -> DrawPageMetadata2D_0
{
    var _S183 : u32 = this_3.Offset_0 + index_6 * u32(64);
    var _S184 : u32 = lumyteBuffer0_0[(_S183)/4];
    var _S185 : u32 = lumyteBuffer0_0[(_S183 + u32(4))/4];
    var _S186 : u32 = lumyteBuffer0_0[(_S183 + u32(8))/4];
    var _S187 : u32 = lumyteBuffer0_0[(_S183 + u32(12))/4];
    var _S188 : GpuBufferRef_0 = GpuBufferRef_0( _S184, _S185, _S186, _S187 );
    var _S189 : u32 = lumyteBuffer0_0[(_S183 + u32(16))/4];
    var _S190 : u32 = lumyteBuffer0_0[(_S183 + u32(20))/4];
    var _S191 : u32 = lumyteBuffer0_0[(_S183 + u32(24))/4];
    var _S192 : u32 = lumyteBuffer0_0[(_S183 + u32(28))/4];
    var _S193 : GpuBufferRef_0 = GpuBufferRef_0( _S189, _S190, _S191, _S192 );
    var _S194 : u32 = lumyteBuffer0_0[(_S183 + u32(32))/4];
    var _S195 : u32 = lumyteBuffer0_0[(_S183 + u32(36))/4];
    var _S196 : u32 = lumyteBuffer0_0[(_S183 + u32(40))/4];
    var _S197 : u32 = lumyteBuffer0_0[(_S183 + u32(44))/4];
    var _S198 : GpuBufferRef_0 = GpuBufferRef_0( _S194, _S195, _S196, _S197 );
    var _S199 : u32 = lumyteBuffer0_0[(_S183 + u32(48))/4];
    var _S200 : u32 = lumyteBuffer0_0[(_S183 + u32(52))/4];
    var _S201 : u32 = lumyteBuffer0_0[(_S183 + u32(56))/4];
    var _S202 : u32 = lumyteBuffer0_0[(_S183 + u32(60))/4];
    var _S203 : GpuBufferRef_0 = GpuBufferRef_0( _S199, _S200, _S201, _S202 );
    var _S204 : DrawPageMetadata2D_0 = DrawPageMetadata2D_0( _S188, _S193, _S198, _S203 );
    return _S204;
}

fn GpuBufferRef_Load_3_lumyte_pool_1( this_3 : GpuBufferRef_0,  index_6 : u32) -> DrawPageMetadata2D_0
{
    var _S183 : u32 = this_3.Offset_0 + index_6 * u32(64);
    var _S184 : u32 = lumyteBuffer1_0[(_S183)/4];
    var _S185 : u32 = lumyteBuffer1_0[(_S183 + u32(4))/4];
    var _S186 : u32 = lumyteBuffer1_0[(_S183 + u32(8))/4];
    var _S187 : u32 = lumyteBuffer1_0[(_S183 + u32(12))/4];
    var _S188 : GpuBufferRef_0 = GpuBufferRef_0( _S184, _S185, _S186, _S187 );
    var _S189 : u32 = lumyteBuffer1_0[(_S183 + u32(16))/4];
    var _S190 : u32 = lumyteBuffer1_0[(_S183 + u32(20))/4];
    var _S191 : u32 = lumyteBuffer1_0[(_S183 + u32(24))/4];
    var _S192 : u32 = lumyteBuffer1_0[(_S183 + u32(28))/4];
    var _S193 : GpuBufferRef_0 = GpuBufferRef_0( _S189, _S190, _S191, _S192 );
    var _S194 : u32 = lumyteBuffer1_0[(_S183 + u32(32))/4];
    var _S195 : u32 = lumyteBuffer1_0[(_S183 + u32(36))/4];
    var _S196 : u32 = lumyteBuffer1_0[(_S183 + u32(40))/4];
    var _S197 : u32 = lumyteBuffer1_0[(_S183 + u32(44))/4];
    var _S198 : GpuBufferRef_0 = GpuBufferRef_0( _S194, _S195, _S196, _S197 );
    var _S199 : u32 = lumyteBuffer1_0[(_S183 + u32(48))/4];
    var _S200 : u32 = lumyteBuffer1_0[(_S183 + u32(52))/4];
    var _S201 : u32 = lumyteBuffer1_0[(_S183 + u32(56))/4];
    var _S202 : u32 = lumyteBuffer1_0[(_S183 + u32(60))/4];
    var _S203 : GpuBufferRef_0 = GpuBufferRef_0( _S199, _S200, _S201, _S202 );
    var _S204 : DrawPageMetadata2D_0 = DrawPageMetadata2D_0( _S188, _S193, _S198, _S203 );
    return _S204;
}

fn GpuBufferRef_Load_3_lumyte_pool_2( this_3 : GpuBufferRef_0,  index_6 : u32) -> DrawPageMetadata2D_0
{
    var _S183 : u32 = this_3.Offset_0 + index_6 * u32(64);
    var _S184 : u32 = lumyteBuffer2_0[(_S183)/4];
    var _S185 : u32 = lumyteBuffer2_0[(_S183 + u32(4))/4];
    var _S186 : u32 = lumyteBuffer2_0[(_S183 + u32(8))/4];
    var _S187 : u32 = lumyteBuffer2_0[(_S183 + u32(12))/4];
    var _S188 : GpuBufferRef_0 = GpuBufferRef_0( _S184, _S185, _S186, _S187 );
    var _S189 : u32 = lumyteBuffer2_0[(_S183 + u32(16))/4];
    var _S190 : u32 = lumyteBuffer2_0[(_S183 + u32(20))/4];
    var _S191 : u32 = lumyteBuffer2_0[(_S183 + u32(24))/4];
    var _S192 : u32 = lumyteBuffer2_0[(_S183 + u32(28))/4];
    var _S193 : GpuBufferRef_0 = GpuBufferRef_0( _S189, _S190, _S191, _S192 );
    var _S194 : u32 = lumyteBuffer2_0[(_S183 + u32(32))/4];
    var _S195 : u32 = lumyteBuffer2_0[(_S183 + u32(36))/4];
    var _S196 : u32 = lumyteBuffer2_0[(_S183 + u32(40))/4];
    var _S197 : u32 = lumyteBuffer2_0[(_S183 + u32(44))/4];
    var _S198 : GpuBufferRef_0 = GpuBufferRef_0( _S194, _S195, _S196, _S197 );
    var _S199 : u32 = lumyteBuffer2_0[(_S183 + u32(48))/4];
    var _S200 : u32 = lumyteBuffer2_0[(_S183 + u32(52))/4];
    var _S201 : u32 = lumyteBuffer2_0[(_S183 + u32(56))/4];
    var _S202 : u32 = lumyteBuffer2_0[(_S183 + u32(60))/4];
    var _S203 : GpuBufferRef_0 = GpuBufferRef_0( _S199, _S200, _S201, _S202 );
    var _S204 : DrawPageMetadata2D_0 = DrawPageMetadata2D_0( _S188, _S193, _S198, _S203 );
    return _S204;
}

fn GpuBufferRef_Load_3_lumyte_pool_3( this_3 : GpuBufferRef_0,  index_6 : u32) -> DrawPageMetadata2D_0
{
    var _S183 : u32 = this_3.Offset_0 + index_6 * u32(64);
    var _S184 : u32 = lumyteBuffer3_0[(_S183)/4];
    var _S185 : u32 = lumyteBuffer3_0[(_S183 + u32(4))/4];
    var _S186 : u32 = lumyteBuffer3_0[(_S183 + u32(8))/4];
    var _S187 : u32 = lumyteBuffer3_0[(_S183 + u32(12))/4];
    var _S188 : GpuBufferRef_0 = GpuBufferRef_0( _S184, _S185, _S186, _S187 );
    var _S189 : u32 = lumyteBuffer3_0[(_S183 + u32(16))/4];
    var _S190 : u32 = lumyteBuffer3_0[(_S183 + u32(20))/4];
    var _S191 : u32 = lumyteBuffer3_0[(_S183 + u32(24))/4];
    var _S192 : u32 = lumyteBuffer3_0[(_S183 + u32(28))/4];
    var _S193 : GpuBufferRef_0 = GpuBufferRef_0( _S189, _S190, _S191, _S192 );
    var _S194 : u32 = lumyteBuffer3_0[(_S183 + u32(32))/4];
    var _S195 : u32 = lumyteBuffer3_0[(_S183 + u32(36))/4];
    var _S196 : u32 = lumyteBuffer3_0[(_S183 + u32(40))/4];
    var _S197 : u32 = lumyteBuffer3_0[(_S183 + u32(44))/4];
    var _S198 : GpuBufferRef_0 = GpuBufferRef_0( _S194, _S195, _S196, _S197 );
    var _S199 : u32 = lumyteBuffer3_0[(_S183 + u32(48))/4];
    var _S200 : u32 = lumyteBuffer3_0[(_S183 + u32(52))/4];
    var _S201 : u32 = lumyteBuffer3_0[(_S183 + u32(56))/4];
    var _S202 : u32 = lumyteBuffer3_0[(_S183 + u32(60))/4];
    var _S203 : GpuBufferRef_0 = GpuBufferRef_0( _S199, _S200, _S201, _S202 );
    var _S204 : DrawPageMetadata2D_0 = DrawPageMetadata2D_0( _S188, _S193, _S198, _S203 );
    return _S204;
}

fn GpuBufferRef_Load_3_lumyte_pool_4( this_3 : GpuBufferRef_0,  index_6 : u32) -> DrawPageMetadata2D_0
{
    var _S183 : u32 = this_3.Offset_0 + index_6 * u32(64);
    var _S184 : u32 = lumyteBuffer4_0[(_S183)/4];
    var _S185 : u32 = lumyteBuffer4_0[(_S183 + u32(4))/4];
    var _S186 : u32 = lumyteBuffer4_0[(_S183 + u32(8))/4];
    var _S187 : u32 = lumyteBuffer4_0[(_S183 + u32(12))/4];
    var _S188 : GpuBufferRef_0 = GpuBufferRef_0( _S184, _S185, _S186, _S187 );
    var _S189 : u32 = lumyteBuffer4_0[(_S183 + u32(16))/4];
    var _S190 : u32 = lumyteBuffer4_0[(_S183 + u32(20))/4];
    var _S191 : u32 = lumyteBuffer4_0[(_S183 + u32(24))/4];
    var _S192 : u32 = lumyteBuffer4_0[(_S183 + u32(28))/4];
    var _S193 : GpuBufferRef_0 = GpuBufferRef_0( _S189, _S190, _S191, _S192 );
    var _S194 : u32 = lumyteBuffer4_0[(_S183 + u32(32))/4];
    var _S195 : u32 = lumyteBuffer4_0[(_S183 + u32(36))/4];
    var _S196 : u32 = lumyteBuffer4_0[(_S183 + u32(40))/4];
    var _S197 : u32 = lumyteBuffer4_0[(_S183 + u32(44))/4];
    var _S198 : GpuBufferRef_0 = GpuBufferRef_0( _S194, _S195, _S196, _S197 );
    var _S199 : u32 = lumyteBuffer4_0[(_S183 + u32(48))/4];
    var _S200 : u32 = lumyteBuffer4_0[(_S183 + u32(52))/4];
    var _S201 : u32 = lumyteBuffer4_0[(_S183 + u32(56))/4];
    var _S202 : u32 = lumyteBuffer4_0[(_S183 + u32(60))/4];
    var _S203 : GpuBufferRef_0 = GpuBufferRef_0( _S199, _S200, _S201, _S202 );
    var _S204 : DrawPageMetadata2D_0 = DrawPageMetadata2D_0( _S188, _S193, _S198, _S203 );
    return _S204;
}

fn GpuBufferRef_Load_2_lumyte_pool_0( this_2 : GpuBufferRef_0,  index_2 : u32) -> ImagePaintData2D_0
{
    var _S17 : u32 = this_2.Offset_0 + index_2 * u32(128);
    var _S18 : u32 = lumyteBuffer0_0[(_S17)/4];
    var _S19 : f32 = bitcast<f32>(_S18);
    var _S20 : u32 = lumyteBuffer0_0[(_S17 + u32(4))/4];
    var _S21 : f32 = bitcast<f32>(_S20);
    var _S22 : u32 = lumyteBuffer0_0[(_S17 + u32(8))/4];
    var _S23 : f32 = bitcast<f32>(_S22);
    var _S24 : u32 = lumyteBuffer0_0[(_S17 + u32(12))/4];
    var _S25 : vec4<f32> = vec4<f32>(_S19, _S21, _S23, bitcast<f32>(_S24));
    var _S26 : u32 = lumyteBuffer0_0[(_S17 + u32(16))/4];
    var _S27 : f32 = bitcast<f32>(_S26);
    var _S28 : u32 = lumyteBuffer0_0[(_S17 + u32(20))/4];
    var _S29 : f32 = bitcast<f32>(_S28);
    var _S30 : u32 = lumyteBuffer0_0[(_S17 + u32(24))/4];
    var _S31 : f32 = bitcast<f32>(_S30);
    var _S32 : u32 = lumyteBuffer0_0[(_S17 + u32(28))/4];
    var _S33 : vec4<f32> = vec4<f32>(_S27, _S29, _S31, bitcast<f32>(_S32));
    var _S34 : u32 = lumyteBuffer0_0[(_S17 + u32(32))/4];
    var _S35 : f32 = bitcast<f32>(_S34);
    var _S36 : u32 = lumyteBuffer0_0[(_S17 + u32(36))/4];
    var _S37 : f32 = bitcast<f32>(_S36);
    var _S38 : u32 = lumyteBuffer0_0[(_S17 + u32(40))/4];
    var _S39 : f32 = bitcast<f32>(_S38);
    var _S40 : u32 = lumyteBuffer0_0[(_S17 + u32(44))/4];
    var _S41 : vec4<f32> = vec4<f32>(_S35, _S37, _S39, bitcast<f32>(_S40));
    var _S42 : u32 = lumyteBuffer0_0[(_S17 + u32(48))/4];
    var _S43 : f32 = bitcast<f32>(_S42);
    var _S44 : u32 = lumyteBuffer0_0[(_S17 + u32(52))/4];
    var _S45 : f32 = bitcast<f32>(_S44);
    var _S46 : u32 = lumyteBuffer0_0[(_S17 + u32(56))/4];
    var _S47 : f32 = bitcast<f32>(_S46);
    var _S48 : u32 = lumyteBuffer0_0[(_S17 + u32(60))/4];
    var _S49 : vec4<f32> = vec4<f32>(_S43, _S45, _S47, bitcast<f32>(_S48));
    var _S50 : u32 = lumyteBuffer0_0[(_S17 + u32(64))/4];
    var _S51 : u32 = lumyteBuffer0_0[(_S17 + u32(68))/4];
    var _S52 : u32 = lumyteBuffer0_0[(_S17 + u32(72))/4];
    var _S53 : u32 = lumyteBuffer0_0[(_S17 + u32(76))/4];
    var _S54 : u32 = lumyteBuffer0_0[(_S17 + u32(80))/4];
    var _S55 : u32 = lumyteBuffer0_0[(_S17 + u32(84))/4];
    var _S56 : u32 = lumyteBuffer0_0[(_S17 + u32(88))/4];
    var _S57 : u32 = lumyteBuffer0_0[(_S17 + u32(92))/4];
    var _S58 : u32 = lumyteBuffer0_0[(_S17 + u32(96))/4];
    var _S59 : u32 = lumyteBuffer0_0[(_S17 + u32(100))/4];
    var _S60 : u32 = lumyteBuffer0_0[(_S17 + u32(104))/4];
    var _S61 : u32 = lumyteBuffer0_0[(_S17 + u32(108))/4];
    var _S62 : GpuTextureRef_0 = GpuTextureRef_0( _S58, _S59, _S60, _S61 );
    var _S63 : u32 = lumyteBuffer0_0[(_S17 + u32(112))/4];
    var _S64 : u32 = lumyteBuffer0_0[(_S17 + u32(116))/4];
    var _S65 : u32 = lumyteBuffer0_0[(_S17 + u32(120))/4];
    var _S66 : u32 = lumyteBuffer0_0[(_S17 + u32(124))/4];
    var _S67 : GpuSamplerRef_0 = GpuSamplerRef_0( _S63, _S64, _S65, _S66 );
    var _S68 : ImagePaintData2D_0 = ImagePaintData2D_0( _S25, _S33, _S41, _S49, _S50, _S51, _S52, _S53, _S54, _S55, _S56, _S57, _S62, _S67 );
    return _S68;
}

fn GpuBufferRef_Load_2_lumyte_pool_1( this_2 : GpuBufferRef_0,  index_2 : u32) -> ImagePaintData2D_0
{
    var _S17 : u32 = this_2.Offset_0 + index_2 * u32(128);
    var _S18 : u32 = lumyteBuffer1_0[(_S17)/4];
    var _S19 : f32 = bitcast<f32>(_S18);
    var _S20 : u32 = lumyteBuffer1_0[(_S17 + u32(4))/4];
    var _S21 : f32 = bitcast<f32>(_S20);
    var _S22 : u32 = lumyteBuffer1_0[(_S17 + u32(8))/4];
    var _S23 : f32 = bitcast<f32>(_S22);
    var _S24 : u32 = lumyteBuffer1_0[(_S17 + u32(12))/4];
    var _S25 : vec4<f32> = vec4<f32>(_S19, _S21, _S23, bitcast<f32>(_S24));
    var _S26 : u32 = lumyteBuffer1_0[(_S17 + u32(16))/4];
    var _S27 : f32 = bitcast<f32>(_S26);
    var _S28 : u32 = lumyteBuffer1_0[(_S17 + u32(20))/4];
    var _S29 : f32 = bitcast<f32>(_S28);
    var _S30 : u32 = lumyteBuffer1_0[(_S17 + u32(24))/4];
    var _S31 : f32 = bitcast<f32>(_S30);
    var _S32 : u32 = lumyteBuffer1_0[(_S17 + u32(28))/4];
    var _S33 : vec4<f32> = vec4<f32>(_S27, _S29, _S31, bitcast<f32>(_S32));
    var _S34 : u32 = lumyteBuffer1_0[(_S17 + u32(32))/4];
    var _S35 : f32 = bitcast<f32>(_S34);
    var _S36 : u32 = lumyteBuffer1_0[(_S17 + u32(36))/4];
    var _S37 : f32 = bitcast<f32>(_S36);
    var _S38 : u32 = lumyteBuffer1_0[(_S17 + u32(40))/4];
    var _S39 : f32 = bitcast<f32>(_S38);
    var _S40 : u32 = lumyteBuffer1_0[(_S17 + u32(44))/4];
    var _S41 : vec4<f32> = vec4<f32>(_S35, _S37, _S39, bitcast<f32>(_S40));
    var _S42 : u32 = lumyteBuffer1_0[(_S17 + u32(48))/4];
    var _S43 : f32 = bitcast<f32>(_S42);
    var _S44 : u32 = lumyteBuffer1_0[(_S17 + u32(52))/4];
    var _S45 : f32 = bitcast<f32>(_S44);
    var _S46 : u32 = lumyteBuffer1_0[(_S17 + u32(56))/4];
    var _S47 : f32 = bitcast<f32>(_S46);
    var _S48 : u32 = lumyteBuffer1_0[(_S17 + u32(60))/4];
    var _S49 : vec4<f32> = vec4<f32>(_S43, _S45, _S47, bitcast<f32>(_S48));
    var _S50 : u32 = lumyteBuffer1_0[(_S17 + u32(64))/4];
    var _S51 : u32 = lumyteBuffer1_0[(_S17 + u32(68))/4];
    var _S52 : u32 = lumyteBuffer1_0[(_S17 + u32(72))/4];
    var _S53 : u32 = lumyteBuffer1_0[(_S17 + u32(76))/4];
    var _S54 : u32 = lumyteBuffer1_0[(_S17 + u32(80))/4];
    var _S55 : u32 = lumyteBuffer1_0[(_S17 + u32(84))/4];
    var _S56 : u32 = lumyteBuffer1_0[(_S17 + u32(88))/4];
    var _S57 : u32 = lumyteBuffer1_0[(_S17 + u32(92))/4];
    var _S58 : u32 = lumyteBuffer1_0[(_S17 + u32(96))/4];
    var _S59 : u32 = lumyteBuffer1_0[(_S17 + u32(100))/4];
    var _S60 : u32 = lumyteBuffer1_0[(_S17 + u32(104))/4];
    var _S61 : u32 = lumyteBuffer1_0[(_S17 + u32(108))/4];
    var _S62 : GpuTextureRef_0 = GpuTextureRef_0( _S58, _S59, _S60, _S61 );
    var _S63 : u32 = lumyteBuffer1_0[(_S17 + u32(112))/4];
    var _S64 : u32 = lumyteBuffer1_0[(_S17 + u32(116))/4];
    var _S65 : u32 = lumyteBuffer1_0[(_S17 + u32(120))/4];
    var _S66 : u32 = lumyteBuffer1_0[(_S17 + u32(124))/4];
    var _S67 : GpuSamplerRef_0 = GpuSamplerRef_0( _S63, _S64, _S65, _S66 );
    var _S68 : ImagePaintData2D_0 = ImagePaintData2D_0( _S25, _S33, _S41, _S49, _S50, _S51, _S52, _S53, _S54, _S55, _S56, _S57, _S62, _S67 );
    return _S68;
}

fn GpuBufferRef_Load_2_lumyte_pool_2( this_2 : GpuBufferRef_0,  index_2 : u32) -> ImagePaintData2D_0
{
    var _S17 : u32 = this_2.Offset_0 + index_2 * u32(128);
    var _S18 : u32 = lumyteBuffer2_0[(_S17)/4];
    var _S19 : f32 = bitcast<f32>(_S18);
    var _S20 : u32 = lumyteBuffer2_0[(_S17 + u32(4))/4];
    var _S21 : f32 = bitcast<f32>(_S20);
    var _S22 : u32 = lumyteBuffer2_0[(_S17 + u32(8))/4];
    var _S23 : f32 = bitcast<f32>(_S22);
    var _S24 : u32 = lumyteBuffer2_0[(_S17 + u32(12))/4];
    var _S25 : vec4<f32> = vec4<f32>(_S19, _S21, _S23, bitcast<f32>(_S24));
    var _S26 : u32 = lumyteBuffer2_0[(_S17 + u32(16))/4];
    var _S27 : f32 = bitcast<f32>(_S26);
    var _S28 : u32 = lumyteBuffer2_0[(_S17 + u32(20))/4];
    var _S29 : f32 = bitcast<f32>(_S28);
    var _S30 : u32 = lumyteBuffer2_0[(_S17 + u32(24))/4];
    var _S31 : f32 = bitcast<f32>(_S30);
    var _S32 : u32 = lumyteBuffer2_0[(_S17 + u32(28))/4];
    var _S33 : vec4<f32> = vec4<f32>(_S27, _S29, _S31, bitcast<f32>(_S32));
    var _S34 : u32 = lumyteBuffer2_0[(_S17 + u32(32))/4];
    var _S35 : f32 = bitcast<f32>(_S34);
    var _S36 : u32 = lumyteBuffer2_0[(_S17 + u32(36))/4];
    var _S37 : f32 = bitcast<f32>(_S36);
    var _S38 : u32 = lumyteBuffer2_0[(_S17 + u32(40))/4];
    var _S39 : f32 = bitcast<f32>(_S38);
    var _S40 : u32 = lumyteBuffer2_0[(_S17 + u32(44))/4];
    var _S41 : vec4<f32> = vec4<f32>(_S35, _S37, _S39, bitcast<f32>(_S40));
    var _S42 : u32 = lumyteBuffer2_0[(_S17 + u32(48))/4];
    var _S43 : f32 = bitcast<f32>(_S42);
    var _S44 : u32 = lumyteBuffer2_0[(_S17 + u32(52))/4];
    var _S45 : f32 = bitcast<f32>(_S44);
    var _S46 : u32 = lumyteBuffer2_0[(_S17 + u32(56))/4];
    var _S47 : f32 = bitcast<f32>(_S46);
    var _S48 : u32 = lumyteBuffer2_0[(_S17 + u32(60))/4];
    var _S49 : vec4<f32> = vec4<f32>(_S43, _S45, _S47, bitcast<f32>(_S48));
    var _S50 : u32 = lumyteBuffer2_0[(_S17 + u32(64))/4];
    var _S51 : u32 = lumyteBuffer2_0[(_S17 + u32(68))/4];
    var _S52 : u32 = lumyteBuffer2_0[(_S17 + u32(72))/4];
    var _S53 : u32 = lumyteBuffer2_0[(_S17 + u32(76))/4];
    var _S54 : u32 = lumyteBuffer2_0[(_S17 + u32(80))/4];
    var _S55 : u32 = lumyteBuffer2_0[(_S17 + u32(84))/4];
    var _S56 : u32 = lumyteBuffer2_0[(_S17 + u32(88))/4];
    var _S57 : u32 = lumyteBuffer2_0[(_S17 + u32(92))/4];
    var _S58 : u32 = lumyteBuffer2_0[(_S17 + u32(96))/4];
    var _S59 : u32 = lumyteBuffer2_0[(_S17 + u32(100))/4];
    var _S60 : u32 = lumyteBuffer2_0[(_S17 + u32(104))/4];
    var _S61 : u32 = lumyteBuffer2_0[(_S17 + u32(108))/4];
    var _S62 : GpuTextureRef_0 = GpuTextureRef_0( _S58, _S59, _S60, _S61 );
    var _S63 : u32 = lumyteBuffer2_0[(_S17 + u32(112))/4];
    var _S64 : u32 = lumyteBuffer2_0[(_S17 + u32(116))/4];
    var _S65 : u32 = lumyteBuffer2_0[(_S17 + u32(120))/4];
    var _S66 : u32 = lumyteBuffer2_0[(_S17 + u32(124))/4];
    var _S67 : GpuSamplerRef_0 = GpuSamplerRef_0( _S63, _S64, _S65, _S66 );
    var _S68 : ImagePaintData2D_0 = ImagePaintData2D_0( _S25, _S33, _S41, _S49, _S50, _S51, _S52, _S53, _S54, _S55, _S56, _S57, _S62, _S67 );
    return _S68;
}

fn GpuBufferRef_Load_2_lumyte_pool_3( this_2 : GpuBufferRef_0,  index_2 : u32) -> ImagePaintData2D_0
{
    var _S17 : u32 = this_2.Offset_0 + index_2 * u32(128);
    var _S18 : u32 = lumyteBuffer3_0[(_S17)/4];
    var _S19 : f32 = bitcast<f32>(_S18);
    var _S20 : u32 = lumyteBuffer3_0[(_S17 + u32(4))/4];
    var _S21 : f32 = bitcast<f32>(_S20);
    var _S22 : u32 = lumyteBuffer3_0[(_S17 + u32(8))/4];
    var _S23 : f32 = bitcast<f32>(_S22);
    var _S24 : u32 = lumyteBuffer3_0[(_S17 + u32(12))/4];
    var _S25 : vec4<f32> = vec4<f32>(_S19, _S21, _S23, bitcast<f32>(_S24));
    var _S26 : u32 = lumyteBuffer3_0[(_S17 + u32(16))/4];
    var _S27 : f32 = bitcast<f32>(_S26);
    var _S28 : u32 = lumyteBuffer3_0[(_S17 + u32(20))/4];
    var _S29 : f32 = bitcast<f32>(_S28);
    var _S30 : u32 = lumyteBuffer3_0[(_S17 + u32(24))/4];
    var _S31 : f32 = bitcast<f32>(_S30);
    var _S32 : u32 = lumyteBuffer3_0[(_S17 + u32(28))/4];
    var _S33 : vec4<f32> = vec4<f32>(_S27, _S29, _S31, bitcast<f32>(_S32));
    var _S34 : u32 = lumyteBuffer3_0[(_S17 + u32(32))/4];
    var _S35 : f32 = bitcast<f32>(_S34);
    var _S36 : u32 = lumyteBuffer3_0[(_S17 + u32(36))/4];
    var _S37 : f32 = bitcast<f32>(_S36);
    var _S38 : u32 = lumyteBuffer3_0[(_S17 + u32(40))/4];
    var _S39 : f32 = bitcast<f32>(_S38);
    var _S40 : u32 = lumyteBuffer3_0[(_S17 + u32(44))/4];
    var _S41 : vec4<f32> = vec4<f32>(_S35, _S37, _S39, bitcast<f32>(_S40));
    var _S42 : u32 = lumyteBuffer3_0[(_S17 + u32(48))/4];
    var _S43 : f32 = bitcast<f32>(_S42);
    var _S44 : u32 = lumyteBuffer3_0[(_S17 + u32(52))/4];
    var _S45 : f32 = bitcast<f32>(_S44);
    var _S46 : u32 = lumyteBuffer3_0[(_S17 + u32(56))/4];
    var _S47 : f32 = bitcast<f32>(_S46);
    var _S48 : u32 = lumyteBuffer3_0[(_S17 + u32(60))/4];
    var _S49 : vec4<f32> = vec4<f32>(_S43, _S45, _S47, bitcast<f32>(_S48));
    var _S50 : u32 = lumyteBuffer3_0[(_S17 + u32(64))/4];
    var _S51 : u32 = lumyteBuffer3_0[(_S17 + u32(68))/4];
    var _S52 : u32 = lumyteBuffer3_0[(_S17 + u32(72))/4];
    var _S53 : u32 = lumyteBuffer3_0[(_S17 + u32(76))/4];
    var _S54 : u32 = lumyteBuffer3_0[(_S17 + u32(80))/4];
    var _S55 : u32 = lumyteBuffer3_0[(_S17 + u32(84))/4];
    var _S56 : u32 = lumyteBuffer3_0[(_S17 + u32(88))/4];
    var _S57 : u32 = lumyteBuffer3_0[(_S17 + u32(92))/4];
    var _S58 : u32 = lumyteBuffer3_0[(_S17 + u32(96))/4];
    var _S59 : u32 = lumyteBuffer3_0[(_S17 + u32(100))/4];
    var _S60 : u32 = lumyteBuffer3_0[(_S17 + u32(104))/4];
    var _S61 : u32 = lumyteBuffer3_0[(_S17 + u32(108))/4];
    var _S62 : GpuTextureRef_0 = GpuTextureRef_0( _S58, _S59, _S60, _S61 );
    var _S63 : u32 = lumyteBuffer3_0[(_S17 + u32(112))/4];
    var _S64 : u32 = lumyteBuffer3_0[(_S17 + u32(116))/4];
    var _S65 : u32 = lumyteBuffer3_0[(_S17 + u32(120))/4];
    var _S66 : u32 = lumyteBuffer3_0[(_S17 + u32(124))/4];
    var _S67 : GpuSamplerRef_0 = GpuSamplerRef_0( _S63, _S64, _S65, _S66 );
    var _S68 : ImagePaintData2D_0 = ImagePaintData2D_0( _S25, _S33, _S41, _S49, _S50, _S51, _S52, _S53, _S54, _S55, _S56, _S57, _S62, _S67 );
    return _S68;
}

fn GpuBufferRef_Load_2_lumyte_pool_4( this_2 : GpuBufferRef_0,  index_2 : u32) -> ImagePaintData2D_0
{
    var _S17 : u32 = this_2.Offset_0 + index_2 * u32(128);
    var _S18 : u32 = lumyteBuffer4_0[(_S17)/4];
    var _S19 : f32 = bitcast<f32>(_S18);
    var _S20 : u32 = lumyteBuffer4_0[(_S17 + u32(4))/4];
    var _S21 : f32 = bitcast<f32>(_S20);
    var _S22 : u32 = lumyteBuffer4_0[(_S17 + u32(8))/4];
    var _S23 : f32 = bitcast<f32>(_S22);
    var _S24 : u32 = lumyteBuffer4_0[(_S17 + u32(12))/4];
    var _S25 : vec4<f32> = vec4<f32>(_S19, _S21, _S23, bitcast<f32>(_S24));
    var _S26 : u32 = lumyteBuffer4_0[(_S17 + u32(16))/4];
    var _S27 : f32 = bitcast<f32>(_S26);
    var _S28 : u32 = lumyteBuffer4_0[(_S17 + u32(20))/4];
    var _S29 : f32 = bitcast<f32>(_S28);
    var _S30 : u32 = lumyteBuffer4_0[(_S17 + u32(24))/4];
    var _S31 : f32 = bitcast<f32>(_S30);
    var _S32 : u32 = lumyteBuffer4_0[(_S17 + u32(28))/4];
    var _S33 : vec4<f32> = vec4<f32>(_S27, _S29, _S31, bitcast<f32>(_S32));
    var _S34 : u32 = lumyteBuffer4_0[(_S17 + u32(32))/4];
    var _S35 : f32 = bitcast<f32>(_S34);
    var _S36 : u32 = lumyteBuffer4_0[(_S17 + u32(36))/4];
    var _S37 : f32 = bitcast<f32>(_S36);
    var _S38 : u32 = lumyteBuffer4_0[(_S17 + u32(40))/4];
    var _S39 : f32 = bitcast<f32>(_S38);
    var _S40 : u32 = lumyteBuffer4_0[(_S17 + u32(44))/4];
    var _S41 : vec4<f32> = vec4<f32>(_S35, _S37, _S39, bitcast<f32>(_S40));
    var _S42 : u32 = lumyteBuffer4_0[(_S17 + u32(48))/4];
    var _S43 : f32 = bitcast<f32>(_S42);
    var _S44 : u32 = lumyteBuffer4_0[(_S17 + u32(52))/4];
    var _S45 : f32 = bitcast<f32>(_S44);
    var _S46 : u32 = lumyteBuffer4_0[(_S17 + u32(56))/4];
    var _S47 : f32 = bitcast<f32>(_S46);
    var _S48 : u32 = lumyteBuffer4_0[(_S17 + u32(60))/4];
    var _S49 : vec4<f32> = vec4<f32>(_S43, _S45, _S47, bitcast<f32>(_S48));
    var _S50 : u32 = lumyteBuffer4_0[(_S17 + u32(64))/4];
    var _S51 : u32 = lumyteBuffer4_0[(_S17 + u32(68))/4];
    var _S52 : u32 = lumyteBuffer4_0[(_S17 + u32(72))/4];
    var _S53 : u32 = lumyteBuffer4_0[(_S17 + u32(76))/4];
    var _S54 : u32 = lumyteBuffer4_0[(_S17 + u32(80))/4];
    var _S55 : u32 = lumyteBuffer4_0[(_S17 + u32(84))/4];
    var _S56 : u32 = lumyteBuffer4_0[(_S17 + u32(88))/4];
    var _S57 : u32 = lumyteBuffer4_0[(_S17 + u32(92))/4];
    var _S58 : u32 = lumyteBuffer4_0[(_S17 + u32(96))/4];
    var _S59 : u32 = lumyteBuffer4_0[(_S17 + u32(100))/4];
    var _S60 : u32 = lumyteBuffer4_0[(_S17 + u32(104))/4];
    var _S61 : u32 = lumyteBuffer4_0[(_S17 + u32(108))/4];
    var _S62 : GpuTextureRef_0 = GpuTextureRef_0( _S58, _S59, _S60, _S61 );
    var _S63 : u32 = lumyteBuffer4_0[(_S17 + u32(112))/4];
    var _S64 : u32 = lumyteBuffer4_0[(_S17 + u32(116))/4];
    var _S65 : u32 = lumyteBuffer4_0[(_S17 + u32(120))/4];
    var _S66 : u32 = lumyteBuffer4_0[(_S17 + u32(124))/4];
    var _S67 : GpuSamplerRef_0 = GpuSamplerRef_0( _S63, _S64, _S65, _S66 );
    var _S68 : ImagePaintData2D_0 = ImagePaintData2D_0( _S25, _S33, _S41, _S49, _S50, _S51, _S52, _S53, _S54, _S55, _S56, _S57, _S62, _S67 );
    return _S68;
}

fn GpuBufferRef_Load_1_lumyte_pool_0( this_1 : GpuBufferRef_0,  index_1 : u32) -> vec4<f32>
{
    var _S9 : u32 = this_1.Offset_0 + index_1 * u32(16);
    var _S10 : u32 = lumyteBuffer0_0[(_S9)/4];
    var _S11 : f32 = bitcast<f32>(_S10);
    var _S12 : u32 = lumyteBuffer0_0[(_S9 + u32(4))/4];
    var _S13 : f32 = bitcast<f32>(_S12);
    var _S14 : u32 = lumyteBuffer0_0[(_S9 + u32(8))/4];
    var _S15 : f32 = bitcast<f32>(_S14);
    var _S16 : u32 = lumyteBuffer0_0[(_S9 + u32(12))/4];
    return vec4<f32>(_S11, _S13, _S15, bitcast<f32>(_S16));
}

fn GpuBufferRef_Load_1_lumyte_pool_1( this_1 : GpuBufferRef_0,  index_1 : u32) -> vec4<f32>
{
    var _S9 : u32 = this_1.Offset_0 + index_1 * u32(16);
    var _S10 : u32 = lumyteBuffer1_0[(_S9)/4];
    var _S11 : f32 = bitcast<f32>(_S10);
    var _S12 : u32 = lumyteBuffer1_0[(_S9 + u32(4))/4];
    var _S13 : f32 = bitcast<f32>(_S12);
    var _S14 : u32 = lumyteBuffer1_0[(_S9 + u32(8))/4];
    var _S15 : f32 = bitcast<f32>(_S14);
    var _S16 : u32 = lumyteBuffer1_0[(_S9 + u32(12))/4];
    return vec4<f32>(_S11, _S13, _S15, bitcast<f32>(_S16));
}

fn GpuBufferRef_Load_1_lumyte_pool_2( this_1 : GpuBufferRef_0,  index_1 : u32) -> vec4<f32>
{
    var _S9 : u32 = this_1.Offset_0 + index_1 * u32(16);
    var _S10 : u32 = lumyteBuffer2_0[(_S9)/4];
    var _S11 : f32 = bitcast<f32>(_S10);
    var _S12 : u32 = lumyteBuffer2_0[(_S9 + u32(4))/4];
    var _S13 : f32 = bitcast<f32>(_S12);
    var _S14 : u32 = lumyteBuffer2_0[(_S9 + u32(8))/4];
    var _S15 : f32 = bitcast<f32>(_S14);
    var _S16 : u32 = lumyteBuffer2_0[(_S9 + u32(12))/4];
    return vec4<f32>(_S11, _S13, _S15, bitcast<f32>(_S16));
}

fn GpuBufferRef_Load_1_lumyte_pool_3( this_1 : GpuBufferRef_0,  index_1 : u32) -> vec4<f32>
{
    var _S9 : u32 = this_1.Offset_0 + index_1 * u32(16);
    var _S10 : u32 = lumyteBuffer3_0[(_S9)/4];
    var _S11 : f32 = bitcast<f32>(_S10);
    var _S12 : u32 = lumyteBuffer3_0[(_S9 + u32(4))/4];
    var _S13 : f32 = bitcast<f32>(_S12);
    var _S14 : u32 = lumyteBuffer3_0[(_S9 + u32(8))/4];
    var _S15 : f32 = bitcast<f32>(_S14);
    var _S16 : u32 = lumyteBuffer3_0[(_S9 + u32(12))/4];
    return vec4<f32>(_S11, _S13, _S15, bitcast<f32>(_S16));
}

fn GpuBufferRef_Load_1_lumyte_pool_4( this_1 : GpuBufferRef_0,  index_1 : u32) -> vec4<f32>
{
    var _S9 : u32 = this_1.Offset_0 + index_1 * u32(16);
    var _S10 : u32 = lumyteBuffer4_0[(_S9)/4];
    var _S11 : f32 = bitcast<f32>(_S10);
    var _S12 : u32 = lumyteBuffer4_0[(_S9 + u32(4))/4];
    var _S13 : f32 = bitcast<f32>(_S12);
    var _S14 : u32 = lumyteBuffer4_0[(_S9 + u32(8))/4];
    var _S15 : f32 = bitcast<f32>(_S14);
    var _S16 : u32 = lumyteBuffer4_0[(_S9 + u32(12))/4];
    return vec4<f32>(_S11, _S13, _S15, bitcast<f32>(_S16));
}

fn GpuBufferRef_Load_0_lumyte_pool_0( this_0 : GpuBufferRef_0,  index_0 : u32) -> DrawDirectoryEntry2D_0
{
    var _S3 : u32 = this_0.Offset_0 + index_0 * u32(16);
    var _S4 : u32 = lumyteBuffer0_0[(_S3)/4];
    var _S5 : u32 = lumyteBuffer0_0[(_S3 + u32(4))/4];
    var _S6 : u32 = lumyteBuffer0_0[(_S3 + u32(8))/4];
    var _S7 : u32 = lumyteBuffer0_0[(_S3 + u32(12))/4];
    var _S8 : DrawDirectoryEntry2D_0 = DrawDirectoryEntry2D_0( _S4, _S5, _S6, _S7 );
    return _S8;
}

fn GpuBufferRef_Load_0_lumyte_pool_1( this_0 : GpuBufferRef_0,  index_0 : u32) -> DrawDirectoryEntry2D_0
{
    var _S3 : u32 = this_0.Offset_0 + index_0 * u32(16);
    var _S4 : u32 = lumyteBuffer1_0[(_S3)/4];
    var _S5 : u32 = lumyteBuffer1_0[(_S3 + u32(4))/4];
    var _S6 : u32 = lumyteBuffer1_0[(_S3 + u32(8))/4];
    var _S7 : u32 = lumyteBuffer1_0[(_S3 + u32(12))/4];
    var _S8 : DrawDirectoryEntry2D_0 = DrawDirectoryEntry2D_0( _S4, _S5, _S6, _S7 );
    return _S8;
}

fn GpuBufferRef_Load_0_lumyte_pool_2( this_0 : GpuBufferRef_0,  index_0 : u32) -> DrawDirectoryEntry2D_0
{
    var _S3 : u32 = this_0.Offset_0 + index_0 * u32(16);
    var _S4 : u32 = lumyteBuffer2_0[(_S3)/4];
    var _S5 : u32 = lumyteBuffer2_0[(_S3 + u32(4))/4];
    var _S6 : u32 = lumyteBuffer2_0[(_S3 + u32(8))/4];
    var _S7 : u32 = lumyteBuffer2_0[(_S3 + u32(12))/4];
    var _S8 : DrawDirectoryEntry2D_0 = DrawDirectoryEntry2D_0( _S4, _S5, _S6, _S7 );
    return _S8;
}

fn GpuBufferRef_Load_0_lumyte_pool_3( this_0 : GpuBufferRef_0,  index_0 : u32) -> DrawDirectoryEntry2D_0
{
    var _S3 : u32 = this_0.Offset_0 + index_0 * u32(16);
    var _S4 : u32 = lumyteBuffer3_0[(_S3)/4];
    var _S5 : u32 = lumyteBuffer3_0[(_S3 + u32(4))/4];
    var _S6 : u32 = lumyteBuffer3_0[(_S3 + u32(8))/4];
    var _S7 : u32 = lumyteBuffer3_0[(_S3 + u32(12))/4];
    var _S8 : DrawDirectoryEntry2D_0 = DrawDirectoryEntry2D_0( _S4, _S5, _S6, _S7 );
    return _S8;
}

fn GpuBufferRef_Load_0_lumyte_pool_4( this_0 : GpuBufferRef_0,  index_0 : u32) -> DrawDirectoryEntry2D_0
{
    var _S3 : u32 = this_0.Offset_0 + index_0 * u32(16);
    var _S4 : u32 = lumyteBuffer4_0[(_S3)/4];
    var _S5 : u32 = lumyteBuffer4_0[(_S3 + u32(4))/4];
    var _S6 : u32 = lumyteBuffer4_0[(_S3 + u32(8))/4];
    var _S7 : u32 = lumyteBuffer4_0[(_S3 + u32(12))/4];
    var _S8 : DrawDirectoryEntry2D_0 = DrawDirectoryEntry2D_0( _S4, _S5, _S6, _S7 );
    return _S8;
}
