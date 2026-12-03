using Microsoft.AspNetCore.Mvc;

/// <summary>
/// The one place where error responses are built: Problem Details (RFC 9457) with a stable machine-readable "code"
/// (docs/api/guides/errors.md). Expected failures of the use cases (<see cref="AppError"/>) are mapped here;
/// the global <see cref="UnexpectedExceptionHandler"/> uses it for everything else. The framework adds "traceId".
/// </summary>
public static class Problems
{
    /// <summary>The HTTP response for an expected failure of a use case.</summary>
    public static IResult For(AppError error) => error.Kind switch
    {
        AppErrorKind.Validation => Validation(error.Field ?? "request", error.Detail),
        AppErrorKind.InvalidFileName => Create(StatusCodes.Status400BadRequest, "Invalid file name", error),
        AppErrorKind.FileNotFound => Create(StatusCodes.Status404NotFound, "File not found", error),
        AppErrorKind.SessionNotFound => Create(StatusCodes.Status404NotFound, "Session not found", error),
        AppErrorKind.RangeNotSatisfiable => Create(
            StatusCodes.Status416RangeNotSatisfiable,
            "Range not satisfiable",
            error,
            "https://tools.ietf.org/html/rfc9110#section-15.5.17"),
        _ => throw new ArgumentOutOfRangeException(nameof(error), error.Kind, "Unknown error kind."),
    };

    /// <summary>HTTP status code of an expected failure (also recorded in the session).</summary>
    public static int StatusOf(AppError error) => error.Kind switch
    {
        AppErrorKind.Validation or AppErrorKind.InvalidFileName => StatusCodes.Status400BadRequest,
        AppErrorKind.FileNotFound or AppErrorKind.SessionNotFound => StatusCodes.Status404NotFound,
        AppErrorKind.RangeNotSatisfiable => StatusCodes.Status416RangeNotSatisfiable,
        _ => StatusCodes.Status500InternalServerError,
    };

    /// <summary>401 for a missing or wrong administrator token.</summary>
    public static IResult Unauthorized() => Results.Problem(NewProblem(
        StatusCodes.Status401Unauthorized,
        "Unauthorized",
        "A valid administrator token is required: send 'Authorization: Bearer <token>'.",
        ErrorCodes.Unauthorized));

    /// <summary>429 when the administrator API rate limit is used up.</summary>
    public static IResult TooManyRequests(int retryAfterSeconds)
    {
        var problem = NewProblem(
            StatusCodes.Status429TooManyRequests,
            "Too many requests",
            $"The administrator API allows a limited number of requests per minute. Retry after {retryAfterSeconds} s.",
            ErrorCodes.RateLimited);
        problem.Type = "https://tools.ietf.org/html/rfc6585#section-4";
        return Results.Problem(problem);
    }

    /// <summary>400 with the invalid field listed in "errors".</summary>
    public static IResult Validation(string field, string message)
    {
        var problem = NewProblem(StatusCodes.Status400BadRequest, "Validation failed", message, ErrorCodes.ValidationFailed);
        problem.Extensions["errors"] = new Dictionary<string, string[]> { [field] = [message] };
        return Results.Problem(problem);
    }

    /// <summary>500 for an unexpected failure. The details stay in the log; the client gets the trace id to report.</summary>
    public static IResult ServerError() => Results.Problem(NewProblem(
        StatusCodes.Status500InternalServerError,
        "Server error",
        "The server could not complete the request. Try again; if it keeps failing, report the traceId of this response.",
        ErrorCodes.ServerError));

    private static IResult Create(int status, string title, AppError error, string? type = null)
    {
        var problem = NewProblem(status, title, error.Detail, error.Code);
        if (type is not null)
        {
            problem.Type = type;
        }

        return Results.Problem(problem);
    }

    private static ProblemDetails NewProblem(int status, string title, string detail, string code)
    {
        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        problem.Extensions["code"] = code;
        return problem;
    }
}
