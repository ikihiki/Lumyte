// This normal-execution gate must not silently accept WebGPU loss/recovery warnings.
// Intentional loss tests use their separate recovery verifier.
export function isGraphicsFailure(text) {
    return /Destroyed texture|Validation Error|Error while parsing WGSL|[Ii]nvalid (?:command|bind|pipeline)|A valid external Instance reference no longer exists/.test(text);
}
