#nullable enable
// Copyright (c) SeasonEngine and contributors.
// Licensed under the MIT License.
// https://github.com/SeasonRealms/SeasonMSDF

using Season.MSDF;
using Range = Season.MSDF.Range;

namespace Lumyte.Graphics.Text.DistanceFields.Managed;

internal class StencilBuffer
{
    public byte[] Data;
    private int _dataOffset;
    private int _rowStride;
    private YAxisOrientation _yOrientation;
    public int Width, Height;

    public StencilBuffer(byte[] data, int width, int height)
    {
        Data = data;
        Width = width;
        Height = height;
        _dataOffset = 0;
        _rowStride = width;
        _yOrientation = YAxisDefaults.DEFAULT_ORIENTATION;
    }

    public byte this[int x, int y]
    {
        get => Data[_dataOffset + _rowStride * y + x];
        set => Data[_dataOffset + _rowStride * y + x] = value;
    }

    public YAxisOrientation YOrientation => _yOrientation;

    public void Reorient(YAxisOrientation newOrientation)
    {
        if (_yOrientation != newOrientation)
        {
            _dataOffset += _rowStride * (Height - 1);
            _rowStride = -_rowStride;
            _yOrientation = newOrientation;
        }
    }
}

internal class MSDFErrorCorrectionClass
{
    public const byte ERROR = 1;
    public const byte PROTECTED = 2;
    private const double ARTIFACT_T_EPSILON = .01;
    private const double PROTECTION_RADIUS_TOLERANCE = 1.001;
    private const int FLAG_CANDIDATE = 0x01;
    private const int FLAG_ARTIFACT = 0x02;
    private readonly StencilBuffer _stencil;
    private readonly SDFTransformation _transformation;
    private double _minDeviationRatio;
    private double _minImproveRatio;

    public MSDFErrorCorrectionClass(StencilBuffer s, SDFTransformation t) { _stencil = s; _transformation = t; _minDeviationRatio = ErrorCorrectionConfig.DefaultMinDeviationRatio; _minImproveRatio = ErrorCorrectionConfig.DefaultMinImproveRatio; Array.Clear(s.Data, 0, s.Data.Length); }
    public void SetMinDeviationRatio(double v) => _minDeviationRatio = v;
    public void SetMinImproveRatio(double v) => _minImproveRatio = v;

    public void ProtectCorners(Shape shape) {
        _stencil.Reorient(shape.GetYAxisOrientation());
        foreach (var cont in shape.Contours) { if (cont.Edges.Count == 0) continue; var pe = cont.Edges[^1].EdgeSegment;
        foreach (var e in cont.Edges) { var es = e.EdgeSegment!; int cc = (int)(pe!.Color & es.Color);
        if ((cc & (cc - 1)) == 0) { Vector2 p = _transformation.Project(es.Point(0));
        int l = (int)Math.Floor(p.X - .5), b = (int)Math.Floor(p.Y - .5), r = l + 1, t0 = b + 1;
        if (l < _stencil.Width && b < _stencil.Height && r >= 0 && t0 >= 0) {
        if (l >= 0 && b >= 0) _stencil[l, b] |= PROTECTED; if (r < _stencil.Width && b >= 0) _stencil[r, b] |= PROTECTED;
        if (l >= 0 && t0 < _stencil.Height) _stencil[l, t0] |= PROTECTED; if (r < _stencil.Width && t0 < _stencil.Height) _stencil[r, t0] |= PROTECTED; } }
        pe = es; } } }

    public void ProtectEdges(BitmapSection sdf) {
        _stencil.Reorient(sdf.YOrientation);
        int w = sdf.Width, h = sdf.Height;
        double rh = PROTECTION_RADIUS_TOLERANCE * _transformation.UnprojectVector(new Vector2(_transformation.DistanceMapping.Map(new DistanceMapping.Delta(1)), 0)).Length();
        for (int y = 0; y < h; ++y) {
        for (int x = 0; x < w - 1; ++x) { var L = sdf.Pixel(x, y); var R = sdf.Pixel(x + 1, y);
        float lm = (float)Arithmetic.Median(L[0], L[1], L[2]), rm = (float)Arithmetic.Median(R[0], R[1], R[2]);
        if (Math.Abs(lm - .5f) + Math.Abs(rm - .5f) < rh) { int mask = EdgeBetweenTexels(L, R); ProtectEx(x, y, L, lm, mask); ProtectEx(x + 1, y, R, rm, mask); } } }
        double rv = PROTECTION_RADIUS_TOLERANCE * _transformation.UnprojectVector(new Vector2(0, _transformation.DistanceMapping.Map(new DistanceMapping.Delta(1)))).Length();
        for (int y = 0; y < h - 1; ++y) {
        for (int x = 0; x < w; ++x) { var B = sdf.Pixel(x, y); var T = sdf.Pixel(x, y + 1);
        float bm = (float)Arithmetic.Median(B[0], B[1], B[2]), tm = (float)Arithmetic.Median(T[0], T[1], T[2]);
        if (Math.Abs(bm - .5f) + Math.Abs(tm - .5f) < rv) { int mask = EdgeBetweenTexels(B, T); ProtectEx(x, y, B, bm, mask); ProtectEx(x, y + 1, T, tm, mask); } } }
        double rd = PROTECTION_RADIUS_TOLERANCE * _transformation.UnprojectVector(new Vector2(_transformation.DistanceMapping.Map(new DistanceMapping.Delta(1)))).Length();
        for (int y = 0; y < h - 1; ++y) {
        for (int x = 0; x < w - 1; ++x) { var LB = sdf.Pixel(x, y); var RB = sdf.Pixel(x + 1, y); var LT = sdf.Pixel(x, y + 1); var RT = sdf.Pixel(x + 1, y + 1);
        float mlb = (float)Arithmetic.Median(LB[0], LB[1], LB[2]), mrb = (float)Arithmetic.Median(RB[0], RB[1], RB[2]), mlt = (float)Arithmetic.Median(LT[0], LT[1], LT[2]), mrt = (float)Arithmetic.Median(RT[0], RT[1], RT[2]);
        if (Math.Abs(mlb - .5f) + Math.Abs(mrt - .5f) < rd) { int mask = EdgeBetweenTexels(LB, RT); ProtectEx(x, y, LB, mlb, mask); ProtectEx(x + 1, y + 1, RT, mrt, mask); }
        if (Math.Abs(mrb - .5f) + Math.Abs(mlt - .5f) < rd) { int mask = EdgeBetweenTexels(RB, LT); ProtectEx(x + 1, y, RB, mrb, mask); ProtectEx(x, y + 1, LT, mlt, mask); } } }
    }

    public void ProtectAll() { for (int y = 0; y < _stencil.Height; ++y) for (int x = 0; x < _stencil.Width; ++x) _stencil[x, y] |= PROTECTED; }

    public void FindErrors(BitmapSection sdf) {
        var checker = new BC(0, false);
        _stencil.Reorient(sdf.YOrientation);
        int w = sdf.Width, h = sdf.Height;
        double hSpan = _minDeviationRatio * _transformation.UnprojectVector(new Vector2(_transformation.DistanceMapping.Map(new DistanceMapping.Delta(1)), 0)).Length();
        double vSpan = _minDeviationRatio * _transformation.UnprojectVector(new Vector2(0, _transformation.DistanceMapping.Map(new DistanceMapping.Delta(1)))).Length();
        double dSpan = _minDeviationRatio * _transformation.UnprojectVector(new Vector2(_transformation.DistanceMapping.Map(new DistanceMapping.Delta(1)))).Length();
        for (int y = 0; y < h; ++y) {
        for (int x = 0; x < w; ++x) {  var C = sdf.Pixel(x, y); float cm = (float)Arithmetic.Median(C[0], C[1], C[2]); bool pf = (_stencil[x, y] & PROTECTED) != 0; byte err = 0;
        if (x > 0) { var L = sdf.Pixel(x - 1, y); if (HasLin(checker.Configure(hSpan, pf), cm, C, L)) err = ERROR; }
        if (err == 0 && y > 0) { var B = sdf.Pixel(x, y - 1); if (HasLin(checker.Configure(vSpan, pf), cm, C, B)) err = ERROR; }
        if (err == 0 && x < w - 1) { var R = sdf.Pixel(x + 1, y); if (HasLin(checker.Configure(hSpan, pf), cm, C, R)) err = ERROR; }
        if (err == 0 && y < h - 1) { var T = sdf.Pixel(x, y + 1); if (HasLin(checker.Configure(vSpan, pf), cm, C, T)) err = ERROR; }
        if (err == 0 && x > 0 && y > 0 && HasDiag(checker.Configure(dSpan, pf), cm, C, sdf.Pixel(x - 1, y), sdf.Pixel(x, y - 1), sdf.Pixel(x - 1, y - 1))) err = ERROR;
        if (err == 0 && x < w - 1 && y > 0 && HasDiag(checker.Configure(dSpan, pf), cm, C, sdf.Pixel(x + 1, y), sdf.Pixel(x, y - 1), sdf.Pixel(x + 1, y - 1))) err = ERROR;
        if (err == 0 && x > 0 && y < h - 1 && HasDiag(checker.Configure(dSpan, pf), cm, C, sdf.Pixel(x - 1, y), sdf.Pixel(x, y + 1), sdf.Pixel(x - 1, y + 1))) err = ERROR;
        if (err == 0 && x < w - 1 && y < h - 1 && HasDiag(checker.Configure(dSpan, pf), cm, C, sdf.Pixel(x + 1, y), sdf.Pixel(x, y + 1), sdf.Pixel(x + 1, y + 1))) err = ERROR;
        _stencil[x, y] |= err; } }
    }

    public void FindErrorsWithShape(BitmapSection sdf, Shape shape, bool overlapSupport) {
        _stencil.Reorient(sdf.YOrientation);
        int w = sdf.Width, h = sdf.Height;
        double hSpan = _minDeviationRatio * _transformation.UnprojectVector(new Vector2(_transformation.DistanceMapping.Map(new DistanceMapping.Delta(1)), 0)).Length();
        double vSpan = _minDeviationRatio * _transformation.UnprojectVector(new Vector2(0, _transformation.DistanceMapping.Map(new DistanceMapping.Delta(1)))).Length();
        double dSpan = _minDeviationRatio * _transformation.UnprojectVector(new Vector2(_transformation.DistanceMapping.Map(new DistanceMapping.Delta(1)))).Length();
        var sd = new ShDC(sdf, shape, _transformation, _transformation.DistanceMapping, _minImproveRatio, overlapSupport);
        int xDir = 1;
        for (int y = 0; y < h; ++y) { int x = xDir < 0 ? w - 1 : 0;
        for (int col = 0; col < w; ++col) {
        if ((_stencil[x, y] & ERROR) == 0) { var C = sdf.Pixel(x, y); sd.ShapeCoord = _transformation.Unproject(new Vector2(x + .5, y + .5)); sd.SdfCoord = new Vector2(x + .5, y + .5); sd.Msd0 = C[0]; sd.Msd1 = C[1]; sd.Msd2 = C[2]; sd.ProtectedFlag = (_stencil[x, y] & PROTECTED) != 0; float cm = (float)Arithmetic.Median(C[0], C[1], C[2]); byte err = 0;
        if (x > 0) { var L = sdf.Pixel(x - 1, y); if (HasLin(sd.Cls(new Vector2(-1, 0), hSpan), cm, C, L)) err = ERROR; }
        if (err == 0 && y > 0) { var B = sdf.Pixel(x, y - 1); if (HasLin(sd.Cls(new Vector2(0, -1), vSpan), cm, C, B)) err = ERROR; }
        if (err == 0 && x < w - 1) { var R = sdf.Pixel(x + 1, y); if (HasLin(sd.Cls(new Vector2(1, 0), hSpan), cm, C, R)) err = ERROR; }
        if (err == 0 && y < h - 1) { var T = sdf.Pixel(x, y + 1); if (HasLin(sd.Cls(new Vector2(0, 1), vSpan), cm, C, T)) err = ERROR; }
        if (err == 0 && x > 0 && y > 0 && HasDiag(sd.Cls(new Vector2(-1, -1), dSpan), cm, C, sdf.Pixel(x - 1, y), sdf.Pixel(x, y - 1), sdf.Pixel(x - 1, y - 1))) err = ERROR;
        if (err == 0 && x < w - 1 && y > 0 && HasDiag(sd.Cls(new Vector2(1, -1), dSpan), cm, C, sdf.Pixel(x + 1, y), sdf.Pixel(x, y - 1), sdf.Pixel(x + 1, y - 1))) err = ERROR;
        if (err == 0 && x > 0 && y < h - 1 && HasDiag(sd.Cls(new Vector2(-1, 1), dSpan), cm, C, sdf.Pixel(x - 1, y), sdf.Pixel(x, y + 1), sdf.Pixel(x - 1, y + 1))) err = ERROR;
        if (err == 0 && x < w - 1 && y < h - 1 && HasDiag(sd.Cls(new Vector2(1, 1), dSpan), cm, C, sdf.Pixel(x + 1, y), sdf.Pixel(x, y + 1), sdf.Pixel(x + 1, y + 1))) err = ERROR;
        _stencil[x, y] |= err; } x += xDir; } xDir = -xDir; }
    }

    public void Apply(BitmapSection sdf) { sdf.Reorient(_stencil.YOrientation); for (int y = 0; y < sdf.Height; ++y) for (int x = 0; x < sdf.Width; ++x) if ((_stencil[x, y] & ERROR) != 0) { var p = sdf.Pixel(x, y); float m = (float)Arithmetic.Median(p[0], p[1], p[2]); p[0] = m; p[1] = m; p[2] = m; } }

    private static bool EdgeCh(ReadOnlySpan<float> a, ReadOnlySpan<float> b, int ch) { double t = (a[ch] - .5) / (a[ch] - b[ch]); if (t > 0 && t < 1) { float c0 = (float)Arithmetic.Mix(a[0], b[0], t), c1 = (float)Arithmetic.Mix(a[1], b[1], t), c2 = (float)Arithmetic.Mix(a[2], b[2], t); return Arithmetic.Median(c0, c1, c2) == (ch == 0 ? c0 : ch == 1 ? c1 : c2); } return false; }
    private static int EdgeBetweenTexels(ReadOnlySpan<float> a, ReadOnlySpan<float> b) => ((int)EdgeColor.RED * (EdgeCh(a, b, 0) ? 1 : 0)) | ((int)EdgeColor.GREEN * (EdgeCh(a, b, 1) ? 1 : 0)) | ((int)EdgeColor.BLUE * (EdgeCh(a, b, 2) ? 1 : 0));
    private void ProtectEx(int x, int y, ReadOnlySpan<float> msd, float m, int mask) { if (((mask & (int)EdgeColor.RED) != 0 && msd[0] != m) || ((mask & (int)EdgeColor.GREEN) != 0 && msd[1] != m) || ((mask & (int)EdgeColor.BLUE) != 0 && msd[2] != m)) _stencil[x, y] |= PROTECTED; }

    private static float IM(ReadOnlySpan<float> a, ReadOnlySpan<float> b, double t) => (float)Arithmetic.Median(Arithmetic.Mix(a[0], b[0], t), Arithmetic.Mix(a[1], b[1], t), Arithmetic.Mix(a[2], b[2], t));
    private static float IM(ReadOnlySpan<float> a, ReadOnlySpan<float> l, ReadOnlySpan<float> q, double t) => (float)Arithmetic.Median(t * (t * q[0] + l[0]) + a[0], t * (t * q[1] + l[1]) + a[1], t * (t * q[2] + l[2]) + a[2]);

    private static bool HasLinIn<T>(T cl, float am, float bm, ReadOnlySpan<float> a, ReadOnlySpan<float> b, float dA, float dB) where T : BC { double t = (double)dA / (dA - dB); if (t > ARTIFACT_T_EPSILON && t < 1 - ARTIFACT_T_EPSILON) { float xm = IM(a, b, t); return cl.Eval(t, xm, cl.RangeTest(0, 1, t, am, bm, xm)); } return false; }
    private static bool HasLin<T>(T cl, float am, ReadOnlySpan<float> a, ReadOnlySpan<float> b) where T : BC { float bm = (float)Arithmetic.Median(b[0], b[1], b[2]); return Math.Abs(am - .5f) >= Math.Abs(bm - .5f) && (HasLinIn(cl, am, bm, a, b, a[1] - a[0], b[1] - b[0]) || HasLinIn(cl, am, bm, a, b, a[2] - a[1], b[2] - b[1]) || HasLinIn(cl, am, bm, a, b, a[0] - a[2], b[0] - b[2])); }

    private static bool HasDiagIn<T>(T cl, float am, float dm, ReadOnlySpan<float> a, ReadOnlySpan<float> l, ReadOnlySpan<float> q, float dA, float dBC, float dD, double tE0, double tE1) where T : BC { Span<double> t = stackalloc double[2]; int ns = EquationSolver.SolveQuadratic(t, dD - dBC + dA, dBC - dA - dA, dA);
    for (int i = 0; i < ns; ++i) { if (t[i] > ARTIFACT_T_EPSILON && t[i] < 1 - ARTIFACT_T_EPSILON) { float xm = IM(a, l, q, t[i]); int rf = cl.RangeTest(0, 1, t[i], am, dm, xm); Span<double> te = stackalloc double[2] { 0, 1 }; Span<float> em = stackalloc float[2] { am, dm };
    if (tE0 > 0 && tE0 < 1) { if (tE0 > t[i]) { te[1] = tE0; em[1] = IM(a, l, q, tE0); } else { te[0] = tE0; em[0] = IM(a, l, q, tE0); } rf |= cl.RangeTest(te[0], te[1], t[i], em[0], em[1], xm); }
    if (tE1 > 0 && tE1 < 1) { te[0] = 0; te[1] = 1; em[0] = am; em[1] = dm; if (tE1 > t[i]) { te[1] = tE1; em[1] = IM(a, l, q, tE1); } else { te[0] = tE1; em[0] = IM(a, l, q, tE1); } rf |= cl.RangeTest(te[0], te[1], t[i], em[0], em[1], xm); }
    if (cl.Eval(t[i], xm, rf)) return true; } } return false; }

    private static bool HasDiag<T>(T cl, float am, ReadOnlySpan<float> a, ReadOnlySpan<float> b, ReadOnlySpan<float> c, ReadOnlySpan<float> d) where T : BC { float dm = (float)Arithmetic.Median(d[0], d[1], d[2]); if (Math.Abs(am - .5f) < Math.Abs(dm - .5f)) return false; Span<float> abc = stackalloc float[3] { a[0] - b[0] - c[0], a[1] - b[1] - c[1], a[2] - b[2] - c[2] }; Span<float> lv = stackalloc float[3] { -a[0] - abc[0], -a[1] - abc[1], -a[2] - abc[2] }; Span<float> q = stackalloc float[3] { d[0] + abc[0], d[1] + abc[1], d[2] + abc[2] }; Span<double> tE = stackalloc double[3] { -.5 * lv[0] / q[0], -.5 * lv[1] / q[1], -.5 * lv[2] / q[2] };
    return HasDiagIn(cl, am, dm, a, lv, q, a[1] - a[0], b[1] - b[0] + c[1] - c[0], d[1] - d[0], tE[0], tE[1]) || HasDiagIn(cl, am, dm, a, lv, q, a[2] - a[1], b[2] - b[1] + c[2] - c[1], d[2] - d[1], tE[1], tE[2]) || HasDiagIn(cl, am, dm, a, lv, q, a[0] - a[2], b[0] - b[2] + c[0] - c[2], d[0] - d[2], tE[2], tE[0]); }

    public class BC { protected double Span; protected bool Pf; public BC(double s, bool p) { Span = s; Pf = p; }
    public BC Configure(double s, bool p) { Span = s; Pf = p; return this; }
    public virtual int RangeTest(double at, double bt, double xt, float am, float bm, float xm) { if ((am > .5f && bm > .5f && xm <= .5f) || (am < .5f && bm < .5f && xm >= .5f) || (!Pf && Arithmetic.Median(am, bm, xm) != xm)) { double ax = (xt - at) * Span, bx = (bt - xt) * Span; if (!(xm >= am - ax && xm <= am + ax && xm >= bm - bx && xm <= bm + bx)) return FLAG_CANDIDATE | FLAG_ARTIFACT; return FLAG_CANDIDATE; } return 0; }
    public virtual bool Eval(double t, float m, int flags) => (flags & FLAG_ARTIFACT) != 0; }

    public class ShDC { public class AC : BC { private readonly ShDC _p; private Vector2 _dir; public AC(ShDC p, Vector2 dir, double s) : base(s, p.ProtectedFlag) { _p = p; _dir = dir; }
    public AC Configure(Vector2 dir, double s) { _dir = dir; Span = s; Pf = _p.ProtectedFlag; return this; }
    public override bool Eval(double t, float m, int flags) { if ((flags & FLAG_CANDIDATE) == 0) return false; if ((flags & FLAG_ARTIFACT) != 0) return true; Vector2 tv = t * _dir; Span<float> oM = stackalloc float[4]; Span<float> nM = stackalloc float[4]; BitmapInterpolation.Interpolate(oM, _p._sdf, _p.SdfCoord + tv); double w = (1 - Math.Abs(tv.X)) * (1 - Math.Abs(tv.Y)); float aP = (float)Arithmetic.Median(_p.Msd0, _p.Msd1, _p.Msd2); nM[0] = (float)(oM[0] + w * (aP - _p.Msd0)); nM[1] = (float)(oM[1] + w * (aP - _p.Msd1)); nM[2] = (float)(oM[2] + w * (aP - _p.Msd2)); float oP = (float)Arithmetic.Median(oM[0], oM[1], oM[2]), nP = (float)Arithmetic.Median(nM[0], nM[1], nM[2]); Vector2 sc = _p.ShapeCoord + tv * _p._ts; float rP = (float)_p._dm.Map(_p._df.ComputeDistance(sc, ShapeDistanceFinder.DistanceMode.PerpendicularDistance, _p._os)); return _p._mir * Math.Abs(nP - rP) < Math.Abs(oP - rP); } }
    public Vector2 ShapeCoord, SdfCoord; public float Msd0, Msd1, Msd2; public bool ProtectedFlag; private readonly BitmapSection _sdf; private readonly ShapeDistanceFinder _df; private readonly DistanceMapping _dm; private readonly Vector2 _ts; private readonly double _mir; private readonly bool _os; private readonly AC _classifier;
    public ShDC(BitmapSection sdf, Shape shape, Projection proj, DistanceMapping dm, double mir, bool overlapSupport) { _sdf = sdf; _df = new ShapeDistanceFinder(shape); _dm = dm; _mir = mir; _ts = proj.UnprojectVector(new Vector2(1)); _os = overlapSupport; _classifier = new AC(this, default, 0); }
    public AC Cls(Vector2 dir, double s) => _classifier.Configure(dir, s); }
}

/// <summary>
/// High-level error correction API for MSDF / MTSDF.
/// Wraps the low-level MSDFErrorCorrectionClass with mode-specific configuration.
/// Mirrors msdfgen's msdf-error-correction.h / msdf-error-correction.cpp.
/// </summary>
internal static class MsdfErrorCorrection
{
    /// <summary>
    /// Performs error correction on a computed multi-channel signed distance field
    /// to eliminate interpolation artifacts.
    /// </summary>
    public static void Correct(BitmapSection sdf, Shape shape, SDFTransformation transformation, MSDFGeneratorConfig config)
    {
        if (config.ErrorCorrection.ErrorMode == ErrorCorrectionConfig.Mode.DISABLED)
            return;

        byte[] buffer = config.ErrorCorrection.Buffer ?? new byte[sdf.Width * sdf.Height];
        StencilBuffer stencil = new(buffer, sdf.Width, sdf.Height);
        MSDFErrorCorrectionClass ec = new(stencil, transformation);
        ec.SetMinDeviationRatio(config.ErrorCorrection.MinDeviationRatio);
        ec.SetMinImproveRatio(config.ErrorCorrection.MinImproveRatio);

        switch (config.ErrorCorrection.ErrorMode)
        {
            case ErrorCorrectionConfig.Mode.DISABLED:
            case ErrorCorrectionConfig.Mode.INDISCRIMINATE:
                break;
            case ErrorCorrectionConfig.Mode.EDGE_PRIORITY:
                ec.ProtectCorners(shape);
                ec.ProtectEdges(sdf);
                break;
            case ErrorCorrectionConfig.Mode.EDGE_ONLY:
                ec.ProtectAll();
                break;
        }

        if (config.ErrorCorrection.CheckMode == ErrorCorrectionConfig.DistanceCheckMode.DO_NOT_CHECK_DISTANCE
            || (config.ErrorCorrection.CheckMode == ErrorCorrectionConfig.DistanceCheckMode.CHECK_DISTANCE_AT_EDGE
                && config.ErrorCorrection.ErrorMode != ErrorCorrectionConfig.Mode.EDGE_ONLY))
        {
            ec.FindErrors(sdf);
            if (config.ErrorCorrection.CheckMode == ErrorCorrectionConfig.DistanceCheckMode.CHECK_DISTANCE_AT_EDGE)
                ec.ProtectAll();
        }

        if (config.ErrorCorrection.CheckMode == ErrorCorrectionConfig.DistanceCheckMode.ALWAYS_CHECK_DISTANCE
            || config.ErrorCorrection.CheckMode == ErrorCorrectionConfig.DistanceCheckMode.CHECK_DISTANCE_AT_EDGE)
        {
            ec.FindErrorsWithShape(sdf, shape, config.OverlapSupport);
        }

        ec.Apply(sdf);
    }

    /// <summary>
    /// Performs error correction on a computed multi-channel signed distance field
    /// with separate projection and range parameters.
    /// </summary>
    public static void Correct(BitmapSection sdf, Shape shape, Projection projection, Range range, MSDFGeneratorConfig config)
    {
        Correct(sdf, shape, new SDFTransformation(projection, new DistanceMapping(range)), config);
    }
}
