using Microsoft.AspNetCore.Diagnostics;

/// <summary>
/// The global handler for everything the endpoints did not expect (registered with AddExceptionHandler, run by
/// UseExceptionHandler). Requests the framework could not read (malformed JSON, a value of the wrong type in the
/// query) become 400 validation_failed; anything else becomes 500 server_error. Each case is logged exactly once
/// with the request trace id; the response never contains a stack trace.
/// Expected failures (invalid name, missing file, 416, unknown session) never reach this class: the use cases return
/// them as values and <see cref="Problems"/> maps them.
/// </summary>
public sealed class UnexpectedExceptionHandler(ILogger<UnexpectedExceptionHandler> logger) : IExceptionHandler
{
    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken cancellationToken)
    {
        IResult result;
        if (exception is BadHttpRequestException bad)
        {
            logger.LogInformation("Request {Method} {Path} could not be read: {Reason}", http.Request.Method, http.Request.Path.Value, bad.Message);
            result = Problems.Validation("request", bad.Message);
        }
        else
        {
            logger.LogError(exception, "Unexpected failure in {Method} {Path}", http.Request.Method, http.Request.Path.Value);
            result = Problems.ServerError();
        }

        await result.ExecuteAsync(http);
        return true;
    }
}
