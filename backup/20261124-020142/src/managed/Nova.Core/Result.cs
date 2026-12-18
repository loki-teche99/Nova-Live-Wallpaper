// Nova.Core – Application result type (never throw across service boundaries)
// Blueprint: Code Quality Rules – explicit error handling

namespace Nova.Core;

/// <summary>
/// Discriminated union representing success or failure.
/// Never returns null; never swallows exceptions silently.
/// </summary>
public readonly struct Result<T>
{
    private readonly T? _value;
    private readonly NovaError? _error;

    private Result(T value) { _value = value; IsSuccess = true; _error = null; }
    private Result(NovaError error) { _error = error; IsSuccess = false; _value = default; }

    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;

    public T Value => IsSuccess ? _value! : throw new InvalidOperationException($"Result is failure: {_error}");
    public NovaError Error => IsFailure ? _error! : throw new InvalidOperationException("Result is success.");

    public static Result<T> Ok(T value) => new(value);
    public static Result<T> Fail(NovaError error) => new(error);
    public static Result<T> Fail(NovaErrorCode code, string message) => new(new NovaError(code, message));

    public Result<TOut> Map<TOut>(Func<T, TOut> map) =>
        IsSuccess ? Result<TOut>.Ok(map(_value!)) : Result<TOut>.Fail(_error!);

    public override string ToString() =>
        IsSuccess ? $"Ok({_value})" : $"Fail({_error})";
}

/// <summary>Shorthand for Result without a value payload.</summary>
public readonly struct Result
{
    private readonly NovaError? _error;

    private Result(NovaError? error) { _error = error; IsSuccess = error is null; }

    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public NovaError Error => IsFailure ? _error! : throw new InvalidOperationException("Result is success.");

    public static Result Ok() => new(null);
    public static Result Fail(NovaError error) => new(error);
    public static Result Fail(NovaErrorCode code, string message) => new(new NovaError(code, message));
}

/// <summary>Structured error record carried by Result.</summary>
/// <param name="Code">Machine-readable error code.</param>
/// <param name="Message">Human-readable message for diagnostics. Not shown to users directly.</param>
/// <param name="UserMessage">Optional localizable user-facing message.</param>
/// <param name="InnerException">Optional underlying exception (never exposed in UI).</param>
public sealed record NovaError(
    NovaErrorCode Code,
    string Message,
    string? UserMessage = null,
    Exception? InnerException = null)
{
    public override string ToString() => $"[{Code}] {Message}";
}

/// <summary>
/// Enumerated error codes. All error strings map to user-facing text in one place (ErrorMessages.cs).
/// Blueprint: IPC spec – error codes as an enumerated set.
/// </summary>
public enum NovaErrorCode
{
    Unknown = 0,

    // File and library errors
    FileNotFound,
    FileCorrupted,
    FileTooLarge,
    FileTypeRejected,
    DuplicateDetected,
    PathTraversal,
    ArchiveBomb,

    // Wallpaper engine errors  
    UnsupportedCodec,
    UnsupportedFormat,
    AttachFailed,
    DecoderInitFailed,
    DeviceLost,
    RendererCrash,
    RendererBudgetExceeded,

    // IPC errors
    AgentNotRunning,
    IpcConnectionFailed,
    IpcVersionMismatch,
    IpcMessageTooLarge,

    // Database errors
    DatabaseCorrupted,
    MigrationFailed,
    DatabaseBusy,

    // Package errors
    PackageInvalid,
    PackageManifestInvalid,
    PackageHashMismatch,

    // Download errors
    DownloadRejected,
    DownloadInterrupted,
    DownloadVerificationFailed,
    DownloadDiskFull,

    // Monitor errors
    MonitorNotFound,
    MonitorTopologyChanged,

    // General
    OperationCancelled,
    PermissionDenied,
    NotImplemented,
    InternalError,
}
