//! Strict static SVG adapter. XML/CSS/geometry interpretation belongs to usvg.
use std::ffi::c_void;
use std::panic::{catch_unwind, AssertUnwindSafe};
use usvg::{tiny_skia_path::PathSegment, Node, Paint};

const MAX_INPUT: usize = 4 * 1024 * 1024;
const MAX_WORDS: usize = 4 * 1024 * 1024;

struct Document {
    words: Vec<f32>,
    error: Option<String>,
}

fn convert(input: &str) -> Result<Vec<f32>, String> {
    let xml = usvg::roxmltree::Document::parse(input).map_err(|e| format!("XML: {e}"))?;
    // Text is disabled at compile time; reject it before upstream can remove it.
    // The other elements here are upstream-ignored active/foreign content.
    for n in xml.descendants().filter(|n| n.is_element()) {
        let name = n.tag_name().name();
        // usvg does not retain gradient color-interpolation in its public tree.
        // Do not silently render explicit linearRGB as the default sRGB.
        if n.attribute("color-interpolation")
            .is_some_and(|v| v != "sRGB")
            || n.attribute("style")
                .is_some_and(|v| v.to_ascii_lowercase().contains("color-interpolation"))
            || (name == "style"
                && n.text()
                    .is_some_and(|v| v.to_ascii_lowercase().contains("color-interpolation")))
        {
            return Err("Unsupported explicit color-interpolation declaration".into());
        }
        if n.attribute("vector-effect").is_some_and(|v| v != "none") {
            return Err("Unsupported vector-effect".into());
        }
        if matches!(
            name,
            "text"
                | "image"
                | "foreignObject"
                | "script"
                | "animate"
                | "animateMotion"
                | "animateTransform"
                | "set"
        ) {
            return Err(format!("Unsupported source element: {name}"));
        }
    }
    let mut options = usvg::Options::default();
    options.image_href_resolver = usvg::ImageHrefResolver {
        resolve_data: Box::new(|_, _, _| None),
        resolve_string: Box::new(|_, _| None),
    };
    let tree = usvg::Tree::from_xmltree(&xml, &options).map_err(|e| format!("SVG: {e}"))?;
    let mut words = vec![tree.size().width(), tree.size().height()];
    group(tree.root(), &mut words, 0, false)?;
    Ok(words)
}

fn group(g: &usvg::Group, out: &mut Vec<f32>, depth: usize, outline: bool) -> Result<(), String> {
    if depth > 128 {
        return Err("SVG nesting exceeds 128".into());
    }
    let complex_clip = g.clip_path().is_some_and(complex_clip);
    let opacity_group = g.opacity().get() != 1.0 || complex_clip;
    let outline = outline || opacity_group;
    if opacity_group {
        out.extend_from_slice(&[11.0, g.opacity().get()]);
    }
    if g.mask().is_some() {
        return Err("Unsupported mask".into());
    }
    if !g.filters().is_empty() {
        return Err("Unsupported filter".into());
    }
    if g.blend_mode() != usvg::BlendMode::Normal || g.isolate() {
        return Err("Unsupported blend/isolation".into());
    }
    if let Some(clip) = g.clip_path() {
        if complex_clip {
            out.push(13.0);
            clip_mask(clip, g.abs_transform(), out, depth + 1)?;
            out.push(14.0);
        } else {
            out.push(3.0); // Save clip scope.
            clip_path(clip, g.abs_transform(), out, depth + 1)?;
        }
    }
    for n in g.children() {
        match n {
            Node::Group(g) => group(g, out, depth + 1, outline)?,
            Node::Path(p) => {
                if p.rendering_mode() != usvg::ShapeRendering::GeometricPrecision {
                    return Err("Unsupported shape-rendering mode".into());
                }
                if !p.is_visible() {
                    continue;
                }
                let stroke_first = p.paint_order() == usvg::PaintOrder::StrokeAndFill;
                if stroke_first {
                    stroke(p, out, outline)?;
                }
                if let Some(f) = p.fill() {
                    path(
                        p,
                        f.paint(),
                        f.opacity().get(),
                        if f.rule() == usvg::FillRule::EvenOdd {
                            1.0
                        } else {
                            0.0
                        },
                        None,
                        false,
                        out,
                    )?;
                }
                if !stroke_first {
                    stroke(p, out, outline)?;
                }
            }
            Node::Text(_) => return Err("Unsupported text".into()),
            Node::Image(_) => return Err("Unsupported image".into()),
        }
        if out.len() > MAX_WORDS {
            return Err("SVG output budget exceeded".into());
        }
    }
    if g.clip_path().is_some() && !complex_clip {
        out.push(4.0); // Restore clip scope.
    }
    if opacity_group {
        out.push(12.0);
    }
    Ok(())
}

fn complex_clip(mut clip: &usvg::ClipPath) -> bool {
    for _ in 0..128 {
        if clip
            .root()
            .children()
            .iter()
            .any(|n| matches!(n, Node::Group(_)))
        {
            return true;
        }
        let Some(next) = clip.clip_path() else {
            return false;
        };
        clip = next;
    }
    true // Route overly deep links through the checked expression serializer.
}

// Compile the boolean clip tree to an opaque vector-source DAG. Children are
// unioned before an optional linked/group clip intersects the completed source.
fn clip_mask(
    clip: &usvg::ClipPath,
    parent: usvg::Transform,
    out: &mut Vec<f32>,
    depth: usize,
) -> Result<(), String> {
    if depth > 128 {
        return Err("SVG clip nesting exceeds 128".into());
    }
    out.extend_from_slice(&[11.0, 1.0]);
    if let Some(nested) = clip.clip_path() {
        out.push(13.0);
        clip_mask(nested, parent, out, depth + 1)?;
        out.push(14.0);
    }
    clip_mask_children(
        clip.root(),
        parent.pre_concat(clip.transform()),
        out,
        depth + 1,
    )?;
    out.push(12.0);
    Ok(())
}

fn clip_mask_children(
    group: &usvg::Group,
    parent: usvg::Transform,
    out: &mut Vec<f32>,
    depth: usize,
) -> Result<(), String> {
    if depth > 128 {
        return Err("SVG clip nesting exceeds 128".into());
    }
    for node in group.children() {
        match node {
            Node::Path(p) => {
                if !p.is_visible() {
                    continue;
                }
                let rule = p.fill().map_or(0.0, |f| {
                    if f.rule() == usvg::FillRule::EvenOdd {
                        1.0
                    } else {
                        0.0
                    }
                });
                let start = out.len();
                path(
                    p,
                    &Paint::Color(usvg::Color::new_rgb(255, 255, 255)),
                    1.0,
                    rule,
                    None,
                    false,
                    out,
                )?;
                let t = parent.pre_concat(p.abs_transform());
                out[start + 1..start + 7].copy_from_slice(&[t.sx, t.ky, t.kx, t.sy, t.tx, t.ty]);
            }
            Node::Group(g) => {
                out.extend_from_slice(&[11.0, 1.0]);
                if let Some(clip) = g.clip_path() {
                    out.push(13.0);
                    clip_mask(clip, parent.pre_concat(g.abs_transform()), out, depth + 1)?;
                    out.push(14.0);
                }
                clip_mask_children(g, parent, out, depth + 1)?;
                out.push(12.0);
            }
            _ => return Err("Unsupported clip content".into()),
        }
        if out.len() > MAX_WORDS {
            return Err("SVG output budget exceeded".into());
        }
    }
    Ok(())
}

// Each sibling retains its own winding predicate; the managed clip stack unions them.
fn clip_path(
    clip: &usvg::ClipPath,
    parent: usvg::Transform,
    out: &mut Vec<f32>,
    depth: usize,
) -> Result<(), String> {
    if depth > 128 {
        return Err("SVG clip nesting exceeds 128".into());
    }
    let transform = parent.pre_concat(clip.transform());
    if let Some(nested) = clip.clip_path() {
        clip_path(nested, parent, out, depth + 1)?;
    }
    if clip.root().children().len() > 4096 {
        return Err("SVG clip union exceeds 4096 paths".into());
    }
    out.push(5.0); // Begin sibling union.
    for node in clip.root().children() {
        let Node::Path(p) = node else {
            return Err("Unsupported clip group".into());
        };
        if !p.is_visible() {
            continue;
        }
        let rule = p.fill().map_or(0.0, |f| {
            if f.rule() == usvg::FillRule::EvenOdd {
                1.0
            } else {
                0.0
            }
        });
        let start = out.len();
        path(
            p,
            &Paint::Color(usvg::Color::new_rgb(0, 0, 0)),
            1.0,
            rule,
            None,
            false,
            out,
        )?;
        out[start] = 2.0;
        let t = transform.pre_concat(p.abs_transform());
        out[start + 1..start + 7].copy_from_slice(&[t.sx, t.ky, t.kx, t.sy, t.tx, t.ty]);
    }
    out.push(6.0); // End sibling union.
    Ok(())
}
fn stroke(p: &usvg::Path, out: &mut Vec<f32>, outline: bool) -> Result<(), String> {
    if let Some(s) = p.stroke() {
        if s.linejoin() == usvg::LineJoin::MiterClip {
            return Err("Unsupported miter-clip".into());
        }
        path(p, s.paint(), s.opacity().get(), 0.0, Some(s), outline, out)?;
    }
    Ok(())
}
fn path(
    p: &usvg::Path,
    paint: &Paint,
    alpha: f32,
    rule: f32,
    stroke: Option<&usvg::Stroke>,
    outline: bool,
    out: &mut Vec<f32>,
) -> Result<(), String> {
    let is_stroke = stroke.is_some() && !outline;
    let (kind, c) = match paint {
        Paint::Color(c) => (if is_stroke { 1.0 } else { 0.0 }, *c),
        Paint::LinearGradient(_) => (
            if is_stroke { 8.0 } else { 7.0 },
            usvg::Color::new_rgb(0, 0, 0),
        ),
        Paint::RadialGradient(_) => (
            if is_stroke { 10.0 } else { 9.0 },
            usvg::Color::new_rgb(0, 0, 0),
        ),
        Paint::Pattern(_) => return Err("Unsupported vector pattern paint".into()),
    };
    let t = p.abs_transform();
    // Split in SVG local coordinates before applying the absolute transform,
    // so nonuniform scale and skew affect dashes just like the source path.
    // Reuse usvg/tiny-skia's normalized dash semantics, not a second parser.
    let dashed;
    let geometry = if let Some(s) = stroke {
        if let Some(dash) = s.to_tiny_skia().dash {
            // Frobenius norm bounds the maximum stretch, including skew.
            let resolution = (t.sx * t.sx + t.ky * t.ky + t.kx * t.kx + t.sy * t.sy)
                .sqrt()
                .max(1.0);
            validate_dash_budget(p.data(), s.dasharray().unwrap())?;
            let Some(result) = p.data().dash(&dash, resolution) else {
                // With the dash expansion budget checked, no output means the
                // entire contour lies inside a gap (or has zero length).
                return Ok(());
            };
            dashed = result;
            &dashed
        } else {
            p.data()
        }
    } else {
        p.data()
    };
    let outlined;
    let geometry = if outline {
        if let Some(stroke) = stroke {
            let resolution = (t.sx * t.sx + t.ky * t.ky + t.kx * t.kx + t.sy * t.sy)
                .sqrt()
                .max(1.0);
            let mut style = stroke.to_tiny_skia();
            style.dash = None; // Geometry was already dashed above.
            let Some(result) = geometry.stroke(&style, resolution) else {
                return Ok(());
            };
            outlined = result;
            &outlined
        } else {
            geometry
        }
    } else {
        geometry
    };
    out.extend_from_slice(&[
        kind,
        t.sx,
        t.ky,
        t.kx,
        t.sy,
        t.tx,
        t.ty,
        c.red as f32 / 255.0,
        c.green as f32 / 255.0,
        c.blue as f32 / 255.0,
        alpha,
        rule,
    ]);
    if let Some(s) = stroke.filter(|_| !outline) {
        let cap = match s.linecap() {
            usvg::LineCap::Butt => 0.,
            usvg::LineCap::Round => 1.,
            usvg::LineCap::Square => 2.,
        };
        let join = match s.linejoin() {
            usvg::LineJoin::Miter => 0.,
            usvg::LineJoin::Round => 1.,
            usvg::LineJoin::Bevel => 2.,
            _ => unreachable!(),
        };
        out.extend_from_slice(&[s.width().get(), cap, join, s.miterlimit().get()]);
    }
    let gradient: Option<&usvg::BaseGradient> = match paint {
        Paint::LinearGradient(g) => {
            out.extend_from_slice(&[g.x1(), g.y1(), 0.0, g.x2(), g.y2(), 0.0]);
            Some(g)
        }
        Paint::RadialGradient(g) => {
            out.extend_from_slice(&[g.fx(), g.fy(), 0.0, g.cx(), g.cy(), g.r().get()]);
            Some(g)
        }
        _ => None,
    };
    if let Some(g) = gradient {
        let t = g.transform();
        out.extend_from_slice(&[
            t.sx,
            t.ky,
            t.kx,
            t.sy,
            t.tx,
            t.ty,
            match g.spread_method() {
                usvg::SpreadMethod::Pad => 0.0,
                usvg::SpreadMethod::Repeat => 1.0,
                usvg::SpreadMethod::Reflect => 2.0,
            },
            (g.stops().len() + 2) as f32,
        ]);
        let first = g.stops().first().ok_or("SVG gradient has no stops")?;
        let c = first.color();
        out.extend_from_slice(&[
            0.0,
            c.red as f32 / 255.0,
            c.green as f32 / 255.0,
            c.blue as f32 / 255.0,
            first.opacity().get() * alpha,
        ]);
        for stop in g.stops() {
            let c = stop.color();
            out.extend_from_slice(&[
                stop.offset().get(),
                c.red as f32 / 255.0,
                c.green as f32 / 255.0,
                c.blue as f32 / 255.0,
                stop.opacity().get() * alpha,
            ]);
        }
        let last = g.stops().last().unwrap();
        let c = last.color();
        out.extend_from_slice(&[
            1.0,
            c.red as f32 / 255.0,
            c.green as f32 / 255.0,
            c.blue as f32 / 255.0,
            last.opacity().get() * alpha,
        ]);
    }
    let count = out.len();
    out.push(0.0);
    let mut segments = 0;
    for s in geometry.segments() {
        match s {
            PathSegment::MoveTo(p) => out.extend_from_slice(&[0., p.x, p.y]),
            PathSegment::LineTo(p) => out.extend_from_slice(&[1., p.x, p.y]),
            PathSegment::QuadTo(c, p) => out.extend_from_slice(&[2., c.x, c.y, p.x, p.y]),
            PathSegment::CubicTo(a, b, p) => {
                out.extend_from_slice(&[3., a.x, a.y, b.x, b.y, p.x, p.y])
            }
            PathSegment::Close => out.push(4.),
        }
        segments += 1;
        if out.len() > MAX_WORDS {
            return Err("SVG output budget exceeded".into());
        }
    }
    out[count] = segments as f32;
    Ok(())
}

// Control-polygon length bounds the true curve length from above. Use f64
// so hostile finite f32 coordinates cannot overflow the budget estimate.
fn validate_dash_budget(path: &usvg::tiny_skia_path::Path, dash: &[f32]) -> Result<(), String> {
    let mut current = (0.0_f64, 0.0_f64);
    let mut start = current;
    let mut length = 0.0;
    let mut contours = 0usize;
    for segment in path.segments() {
        let mut edge = |p: usvg::tiny_skia_path::Point| {
            let next = (p.x as f64, p.y as f64);
            length += (next.0 - current.0).hypot(next.1 - current.1);
            current = next;
        };
        match segment {
            PathSegment::MoveTo(p) => {
                current = (p.x as f64, p.y as f64);
                start = current;
                contours += 1;
            }
            PathSegment::LineTo(p) => edge(p),
            PathSegment::QuadTo(c, p) => {
                edge(c);
                edge(p);
            }
            PathSegment::CubicTo(a, b, p) => {
                edge(a);
                edge(b);
                edge(p);
            }
            PathSegment::Close => {
                length += (start.0 - current.0).hypot(start.1 - current.1);
                current = start;
            }
        }
    }
    let cycle: f64 = dash.iter().map(|&v| v as f64).sum();
    let estimate = length * (dash.len() / 2) as f64 / cycle + contours as f64;
    if !estimate.is_finite() || estimate > 65_536.0 {
        return Err("SVG dashed geometry budget exceeded".into());
    }
    Ok(())
}

/// Returns an owned result, including errors. Null means invalid ABI arguments.
/// Caller owns input during the call and frees the result exactly once.
#[no_mangle]
pub unsafe extern "C" fn ls_parse(data: *const u8, len: usize) -> *mut c_void {
    if data.is_null() || len > MAX_INPUT {
        return std::ptr::null_mut();
    }
    let result = catch_unwind(AssertUnwindSafe(|| {
        let bytes = std::slice::from_raw_parts(data, len);
        let input = std::str::from_utf8(bytes).map_err(|_| "Invalid UTF-8".to_string())?;
        convert(input)
    }))
    .unwrap_or_else(|_| Err("Native SVG conversion panicked".into()));
    let doc = match result {
        Ok(words) => Document { words, error: None },
        Err(error) => Document {
            words: vec![],
            error: Some(error),
        },
    };
    Box::into_raw(Box::new(doc)).cast()
}
#[no_mangle]
pub unsafe extern "C" fn ls_words(doc: *const c_void, len: *mut usize) -> *const f32 {
    if doc.is_null() || len.is_null() {
        return std::ptr::null();
    }
    let doc = &*doc.cast::<Document>();
    *len = doc.words.len();
    doc.words.as_ptr()
}
#[no_mangle]
pub unsafe extern "C" fn ls_error(doc: *const c_void, len: *mut usize) -> *const u8 {
    if doc.is_null() || len.is_null() {
        return std::ptr::null();
    }
    let doc = &*doc.cast::<Document>();
    if let Some(error) = &doc.error {
        *len = error.len();
        error.as_ptr()
    } else {
        *len = 0;
        std::ptr::null()
    }
}
#[no_mangle]
pub unsafe extern "C" fn ls_free(doc: *mut c_void) {
    if !doc.is_null() {
        drop(Box::from_raw(doc.cast::<Document>()));
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn rejects_rendering_hints_and_vector_effect() {
        for (attribute, diagnostic) in [
            ("shape-rendering='crispEdges'", "shape-rendering"),
            ("shape-rendering='optimizeSpeed'", "shape-rendering"),
            ("vector-effect='non-scaling-stroke'", "vector-effect"),
        ] {
            let xml = format!("<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><rect width='8' height='8' {attribute}/></svg>");
            assert!(convert(&xml).unwrap_err().contains(diagnostic));
        }
    }
    #[test]
    fn resolves_css_use_arcs_and_viewbox() {
        let w = convert(r##"<svg xmlns="http://www.w3.org/2000/svg" width="40" height="20" viewBox="0 0 20 10"><style>.x{fill:#ff0000}</style><defs><path id="p" class="x" d="M1 1a2 2 0 0 1 4 0z"/></defs><use href="#p" x="2"/></svg>"##).unwrap();
        assert_eq!(&w[..2], &[40., 20.]);
        assert!(w.len() > 30);
    }
    #[test]
    fn rejects_unrepresentable_tree() {
        for (extra, expected) in [("filter='url(#f)'", "filter")] {
            let s = format!("<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><defs><filter id='f'><feGaussianBlur stdDeviation='1'/></filter></defs><rect width='10' height='10' {extra}/></svg>");
            assert!(convert(&s).unwrap_err().contains(expected));
        }
    }
    #[test]
    fn resolves_dash_offset_in_local_coordinates() {
        let w = convert("<svg xmlns='http://www.w3.org/2000/svg' width='40' height='20'><path d='M0 5H20' fill='none' stroke='red' stroke-dasharray='4 2' stroke-dashoffset='2' transform='scale(2 1)'/></svg>").unwrap();
        assert_eq!(w[2], 1.0); // Still a vector stroke, not an image or fill.
        assert_eq!(&w[3..9], &[2., 0., 0., 1., 0., 0.]);
        assert_eq!(w[18], 8.); // Four separate dash contours.
        assert_eq!(&w[19..25], &[0., 0., 5., 1., 2., 5.]);
    }
    #[test]
    fn solid_dash_offset_is_ignored() {
        let source = |extra: &str| {
            format!("<svg xmlns='http://www.w3.org/2000/svg' width='20' height='10'><path d='M0 5H20' fill='none' stroke='red' {extra}/></svg>")
        };
        assert_eq!(
            convert(&source("")).unwrap(),
            convert(&source("stroke-dashoffset='3'")).unwrap()
        );
    }
    #[test]
    fn empty_dash_is_not_an_error() {
        let w = convert("<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><path d='M0 5H1' fill='none' stroke='red' stroke-dasharray='2 10' stroke-dashoffset='3'/></svg>").unwrap();
        assert_eq!(w, vec![10., 10.]);
    }
    #[test]
    fn bounds_dash_expansion_before_allocation() {
        let error = convert("<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><path d='M0 5H1000000' fill='none' stroke='red' stroke-dasharray='.001 .001'/></svg>").unwrap_err();
        assert!(error.contains("budget"));
    }
    #[test]
    fn serializes_single_path_clips_with_balanced_scope() {
        let w = convert("<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><defs><clipPath id='c'><circle r='4'/></clipPath></defs><rect width='8' height='8' clip-path='url(#c)'/></svg>").unwrap();
        assert_eq!(&w[2..5], &[3., 5., 2.]);
        assert_eq!(w.last(), Some(&4.));
    }
    #[test]
    fn serializes_sibling_clips_as_a_union() {
        let words = convert("<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><defs><clipPath id='c'><rect width='4' height='4'/><circle r='2'/></clipPath></defs><rect width='8' height='8' clip-path='url(#c)'/></svg>").unwrap();
        assert_eq!(&words[2..5], &[3., 5., 2.]);
    }
    #[test]
    fn serializes_gradient_stops_on_svg_unit_interval() {
        let w = convert("<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><defs><linearGradient id='g' spreadMethod='repeat'><stop offset='.2' stop-color='red' stop-opacity='.5'/><stop offset='.8' stop-color='blue'/></linearGradient></defs><rect width='10' height='10' fill='url(#g)' fill-opacity='.5'/></svg>").unwrap();
        assert_eq!(w[2], 7.0);
        assert_eq!(w[26], 1.0);
        assert_eq!(w[27], 4.0);
        assert_eq!(w[28], 0.0);
        assert_eq!(w[32], 0.25);
        assert_eq!(w[33], 0.2);
        assert_eq!(w[38], 0.8);
        assert_eq!(w[43], 1.0);
    }
    #[test]
    fn rejects_interpolation_not_retained_by_usvg() {
        for content in [
            "<rect color-interpolation='linearRGB'/>",
            "<style>.x {color-interpolation:linearRGB}</style>",
        ] {
            let xml = format!(
                "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'>{content}</svg>"
            );
            assert!(convert(&xml).unwrap_err().contains("color-interpolation"));
        }
    }
    #[test]
    fn opacity_group_outlines_dashed_strokes_as_vectors() {
        let w = convert("<svg xmlns='http://www.w3.org/2000/svg' width='20' height='20'><g opacity='.5'><path d='M1 5H19' fill='none' stroke='red' stroke-width='2' stroke-dasharray='2 1'/></g></svg>").unwrap();
        assert_eq!(&w[2..5], &[11.0, 0.5, 0.0]);
        assert_eq!(w.last(), Some(&12.0));
        assert!(w.len() > 60);
    }
    #[test]
    fn serializes_child_clip_intersection_inside_sibling_union() {
        let w = convert("<svg xmlns='http://www.w3.org/2000/svg' width='8' height='3'><defs><clipPath id='limit'><rect width='2' height='3'/></clipPath><clipPath id='outer'><rect width='4' height='3' clip-path='url(#limit)'/><rect x='4' width='2' height='3'/></clipPath></defs><rect width='8' height='3' clip-path='url(#outer)'/></svg>").unwrap();
        assert_eq!(&w[2..5], &[11.0, 1.0, 13.0]);
        assert_eq!(w.last(), Some(&12.0));
    }
    #[test]
    fn rejects_images_before_resolving() {
        assert!(convert(
            "<svg xmlns='http://www.w3.org/2000/svg'><image href='file:///etc/passwd'/></svg>"
        )
        .unwrap_err()
        .contains("image"));
    }
    #[test]
    fn abi_error_and_free() {
        unsafe {
            let d = ls_parse(b"bad".as_ptr(), 3);
            let mut n = 0;
            assert!(!ls_error(d, &mut n).is_null());
            assert!(n > 0);
            ls_free(d);
            ls_free(std::ptr::null_mut());
        }
    }
}
