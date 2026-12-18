# Multi-Monitor Validation

- Renderer sessions now receive a monitor key.
- Renderer resolves monitor bounds through Windows monitor enumeration instead of always using the primary screen dimensions.
- Negative virtual-screen coordinates are preserved.
- Desktop attachment failure now terminates the renderer instead of leaving a visible unattached popup.

Validation is currently source/build based. Physical tests for secondary, left, above-primary, mixed-DPI, and mixed-resolution monitors remain manual-pending.
