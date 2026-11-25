using Microsoft.AspNetCore.Mvc;

/// <summary>Error responses in the Problem Details format with a stable machine-readable "code" (docs/api/README.md).</summary>
public static class Problems
{
    public static IResult InvalidFileName() => Create(
        StatusCodes.Status400BadRequest,
        "Invalid file name",
        "The file name must be a plain name without path separators, '..' or a leading dot.",
        ErrorCodes.InvalidFileName);

    public static IResult FileNotFound(string name) => Create(
        StatusCodes.Status404NotFound,
        "File not found",
        $"There is no file named '{name}' in the catalog.",
        ErrorCodes.FileNotFound);

    public static IResult RangeNotSatisfiable(string name, long length)
    {
        var problem = NewProblem(
            StatusCodes.Status416RangeNotSatisfiable,
            "Range not satisfiable",
            $"The requested range starts at or after the end of '{name}', which has {length} bytes.",
            ErrorCodes.RangeNotSatisfiable);
        problem.Type = "https://tools.ietf.org/html/rfc9110#section-15.5.17";
        return Results.Problem(problem);
    }

    public static IResult SessionNotFound(Guid id) => Create(
        StatusCodes.Status404NotFound,
        "Session not found",
        $"There is no transfer session with id '{id}'.",
        ErrorCodes.SessionNotFound);

    public static IResult Unauthorized() => Create(
        StatusCodes.Status401Unauthorized,
        "Unauthorized",
        "A valid administrator token is required: send 'Authorization: Bearer <token>'.",
        ErrorCodes.Unauthorized);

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

    public static IResult Validation(string field, string message)
    {
        var problem = NewProblem(
            StatusCodes.Status400BadRequest,
            "Validation failed",
            message,
            ErrorCodes.ValidationFailed);
        problem.Extensions["errors"] = new Dictionary<string, string[]> { [field] = [message] };
        return Results.Problem(problem);
    }

    private static IResult Create(int status, string title, string detail, string code) =>
        Results.Problem(NewProblem(status, title, detail, code));

    private static ProblemDetails NewProblem(int status, string title, string detail, string code)
    {
        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        problem.Extensions["code"] = code;
        return problem;
    }
}
