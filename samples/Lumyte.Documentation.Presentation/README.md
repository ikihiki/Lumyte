# Documentation GPU presentation

The Browser host uses this small shader library to present Renderer2D output through
an existing GPUCanvasContext surface/swapchain. Renderer2D retains its sRGB attachment
contract; a fullscreen GPU pass samples that target and encodes once for the canvas
unorm format. No pixel data is copied to CPU memory or Canvas2D.

Keep shader compilation in this non-self-contained library, not the WebAssembly
executable: Slang.targets references the host-side shader compiler executable.
The presentation shaders are Browser-only WGSL artifacts and use the same color
conversion/argument ABI conventions as the UI host presenter without taking a UI dependency.
