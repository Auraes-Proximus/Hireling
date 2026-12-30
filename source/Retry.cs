using System.Net;

namespace DDOLauncher;

/// <summary>
/// Tries a step of the login again when DDO's servers hiccup (timeouts, dropped connections, "busy" and server errors).
/// A refused login, such as a wrong password, is never tried again.
/// </summary>
static class Retry
{
    /// <summary>One wait per extra try, so at most three extra tries.</summary>
    public static readonly TimeSpan[] Waits = { TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10) };

    /// <summary>If the server asks for a longer break than this, give up and say so instead of sitting there.</summary>
    static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(60);

    public static bool IsTransient(HttpStatusCode code) =>
        code is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || (int)code >= 500;

    /// <summary>Only things known to pass by themselves count; anything unfamiliar is treated as final.</summary>
    public static bool IsTransient(Exception ex, CancellationToken ct) => ex switch
    {
        LauncherException l => l.Transient,
        OperationCanceledException => !ct.IsCancellationRequested,   // the request timed out; nobody pressed Stop
        HttpRequestException { StatusCode: { } code } => IsTransient(code),
        // A bad certificate won't fix itself, and mustn't be hammered.
        HttpRequestException h => h.HttpRequestError != HttpRequestError.SecureConnectionError,
        HttpIOException => true,
        _ => false,
    };

    /// <param name="what">What was being reached, for messages: "The login server".</param>
    public static async Task<T> RunAsync<T>(Func<Task<T>> step, string what, Action<string> log, bool retry, CancellationToken ct,
        Func<TimeSpan, CancellationToken, Task>? wait = null)
    {
        wait ??= Task.Delay;
        for (int tries = 0; ; tries++)
        {
            Exception ex;
            try { return await step(); }
            catch (Exception e) when (IsTransient(e, ct)) { ex = e; }

            var problem = Describe(ex, what);
            var asked = (ex as LauncherException)?.RetryAfter ?? TimeSpan.Zero;
            if (!retry || tries >= Waits.Length || asked > LongestWait)
                throw new LauncherException(tries > 0 ? $"{problem} Gave up after {tries + 1} tries." : problem, transient: true);
            var pause = asked > Waits[tries] ? asked : Waits[tries];
            log($"{problem} Trying again in {Math.Ceiling(pause.TotalSeconds)}s (retry {tries + 1} of {Waits.Length})...");
            await wait(pause, ct);
        }
    }

    static string Describe(Exception ex, string what) => ex switch
    {
        OperationCanceledException => $"{what} took too long to answer.",
        HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError } => $"{what} can't be found (check your internet connection).",
        HttpRequestException { StatusCode: { } code } => $"{what} answered HTTP {(int)code}.",
        HttpRequestException or HttpIOException => $"{what} can't be reached.",
        _ => ex.Message,
    };
}
