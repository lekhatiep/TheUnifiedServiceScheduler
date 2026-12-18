namespace Scheduler.Api.Common;

/// <summary>
/// Gives every request a correlation id: taken from the X-Correlation-Id header when the client sends a safe one,
/// generated otherwise. The id is returned in the response header and added to the logging scope.
/// </summary>
public class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-Id";

    private const string ItemKey = "CorrelationId";
    private const int MaxLength = 64;

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        string correlationId = ReadOrCreate(context.Request);

        context.Items[ItemKey] = correlationId;

        // Set the header just before the response starts: the exception handler clears headers
        // set earlier, and the id is most needed on 500 responses.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        var scope = new Dictionary<string, object> { [ItemKey] = correlationId };
        using (_logger.BeginScope(scope))
        {
            await _next(context);
        }
    }

    public static string? GetCorrelationId(HttpContext context)
    {
        return context.Items[ItemKey] as string;
    }

    private static string ReadOrCreate(HttpRequest request)
    {
        string? fromClient = request.Headers[HeaderName];
        if (IsSafe(fromClient))
        {
            return fromClient!;
        }

        return Guid.NewGuid().ToString();
    }

    // The id ends up in logs and headers, so only short ids made of letters, digits, '-' and '_' are accepted.
    private static bool IsSafe(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxLength)
        {
            return false;
        }

        foreach (char character in value)
        {
            bool isAllowed = char.IsAsciiLetterOrDigit(character) || character == '-' || character == '_';
            if (!isAllowed)
            {
                return false;
            }
        }

        return true;
    }
}
