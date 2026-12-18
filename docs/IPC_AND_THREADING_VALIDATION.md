# IPC and Threading Validation

- Native parsing now reads the managed nested `budget` object for load and budget messages.
- FPS, scale, audio, and paused fields are transferred from the nested budget object.
- Renderer IPC callbacks enqueue immutable commands.
- Engine and graphics mutations are processed by the renderer loop thread.
- Stop failures now return an error response instead of an unconditional acknowledgement.

Validation:

- Native IPC protocol test passed.
- Managed tests passed: 102 passed, 0 failed.

Remaining work: add cross-language golden JSON vectors and stress tests for command ordering and disconnect races.
