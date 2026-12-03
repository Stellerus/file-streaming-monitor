using FileStreaming.Domain;

namespace FileStreaming.Application.Common;

/// <summary>Kinds of expected failures. Each maps to one HTTP status in the API layer.</summary>
public enum AppErrorKind
{
    /// <summary>400: a parameter or the request body is invalid.</summary>
    Validation,

    /// <summary>400: the file name is not a bare, visible file name.</summary>
    InvalidFileName,

    /// <summary>404: no such file.</summary>
    FileNotFound,

    /// <summary>404: no such session.</summary>
    SessionNotFound,

    /// <summary>416: the range starts at or after the end of the file.</summary>
    RangeNotSatisfiable,
}

/// <summary>
/// An expected failure of a use case (the client asked for something that does not exist or is invalid).
/// Expected failures are returned as values; exceptions are kept for situations that are really exceptional
/// (bugs, a failing disk or database) and are handled by one global handler in the API layer.
/// </summary>
/// <param name="Kind">Kind of failure.</param>
/// <param name="Code">Stable error code (<see cref="ErrorCodes"/>).</param>
/// <param name="Detail">Explanation for people.</param>
/// <param name="Field">Invalid parameter for <see cref="AppErrorKind.Validation"/>.</param>
/// <param name="ResourceLength">File length for <see cref="AppErrorKind.RangeNotSatisfiable"/> (Content-Range: bytes */length).</param>
public sealed record AppError(AppErrorKind Kind, string Code, string Detail, string? Field = null, long? ResourceLength = null);

/// <summary>The catalogue of expected failures, so that every message and code is defined once.</summary>
public static class AppErrors
{
    /// <summary>Invalid parameter.</summary>
    public static AppError Validation(string field, string message) =>
        new(AppErrorKind.Validation, ErrorCodes.ValidationFailed, message, field);

    /// <summary>Invalid file name.</summary>
    public static AppError InvalidFileName() =>
        new(AppErrorKind.InvalidFileName, ErrorCodes.InvalidFileName,
            "The file name must be a plain name without path separators, '..' or a leading dot.");

    /// <summary>Missing file.</summary>
    public static AppError FileNotFound(string name) =>
        new(AppErrorKind.FileNotFound, ErrorCodes.FileNotFound, $"There is no file named '{name}' in the catalog.");

    /// <summary>Missing session.</summary>
    public static AppError SessionNotFound(Guid id) =>
        new(AppErrorKind.SessionNotFound, ErrorCodes.SessionNotFound, $"There is no transfer session with id '{id}'.");

    /// <summary>Range outside the file.</summary>
    public static AppError RangeNotSatisfiable(string name, long length) =>
        new(AppErrorKind.RangeNotSatisfiable, ErrorCodes.RangeNotSatisfiable,
            $"The requested range starts at or after the end of '{name}', which has {length} bytes.",
            ResourceLength: length);
}

/// <summary>Either a value or an expected failure.</summary>
/// <typeparam name="T">Type of the value.</typeparam>
public readonly struct Result<T>
{
    private readonly T? _value;

    private Result(T? value, AppError? error)
    {
        _value = value;
        Error = error;
    }

    /// <summary>The failure, or null on success.</summary>
    public AppError? Error { get; }

    /// <summary>True on success.</summary>
    public bool IsSuccess => Error is null;

    /// <summary>The value. Only valid when <see cref="IsSuccess"/> is true.</summary>
    public T Value => IsSuccess ? _value! : throw new InvalidOperationException($"The result is a failure: {Error!.Code}.");

    /// <summary>Successful result.</summary>
    public static Result<T> Ok(T value) => new(value, null);

    /// <summary>Failed result.</summary>
    public static Result<T> Fail(AppError error) => new(default, error);

    /// <summary>Allows "return value;" in a method that returns a result.</summary>
    public static implicit operator Result<T>(T value) => Ok(value);

    /// <summary>Allows "return AppErrors.X(...);" in a method that returns a result.</summary>
    public static implicit operator Result<T>(AppError error) => Fail(error);
}
