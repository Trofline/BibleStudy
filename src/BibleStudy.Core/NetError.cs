using System.Net.Http;
using System.Net.Sockets;
using static BibleStudy.Core.Loc;

namespace BibleStudy.Core;

/// <summary>
/// Turns a failed online request into words a reader understands. "The host is unknown (api.github.com:443)" means nothing to most
/// people; "Your PC has no internet connection right now" does. Any other error keeps its own message.
/// </summary>
public static class NetError
{
    public enum Kind { Other, Offline, NoAnswer }

    /// <summary>Phone, Mac or PC: the message names the device in front of the reader. The variable is for trying the phone layout on a PC.</summary>
    static bool Phone => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() || Environment.GetEnvironmentVariable("BIBLESTUDY_PHONE") == "1";

    /// <summary>What kind of failure this is: no connection at all, a service that does not answer in time, or something else.</summary>
    public static Kind Classify(Exception? ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            switch (e)
            {
                case HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError }: return Kind.Offline;
                case SocketException s:
                    switch (s.SocketErrorCode)
                    {
                        case SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData or SocketError.NetworkDown
                            or SocketError.NetworkUnreachable or SocketError.HostUnreachable or SocketError.HostDown or SocketError.NoBufferSpaceAvailable:
                            return Kind.Offline;
                        case SocketError.TimedOut: return Kind.NoAnswer;
                    }
                    break;
                case TimeoutException: return Kind.NoAnswer;   // HttpClient.Timeout: a TaskCanceledException around a TimeoutException
            }
            // the phones' own HTTP stacks (Android's Java, Apple's NSURLSession) wrap their own exception types
            switch (e.GetType().Name)
            {
                case "UnknownHostException" or "NoRouteToHostException": return Kind.Offline;
                case "SocketTimeoutException": return Kind.NoAnswer;
                case "SocketException" when e.Message.Contains("unreachable", StringComparison.OrdinalIgnoreCase) || e.Message.Contains("ENETUNREACH"):
                    return Kind.Offline;
                case "NSErrorException" when AppleCode(e) is { } code:
                    // NSURLError: not connected, cannot find host, DNS failed, roaming off, data not allowed, connection lost
                    if (code is -1009 or -1003 or -1006 or -1018 or -1020 or -1005) return Kind.Offline;
                    if (code is -1001 or -1004) return Kind.NoAnswer;   // timed out, cannot connect
                    break;
            }
        }
        return Kind.Other;
    }

    static long? AppleCode(Exception e)
    {
        try { return e.GetType().GetProperty("Code")?.GetValue(e) is { } v ? Convert.ToInt64(v, System.Globalization.CultureInfo.InvariantCulture) : null; }
        catch (Exception x) when (x is InvalidCastException or FormatException or OverflowException or System.Reflection.TargetInvocationException) { return null; }
    }

    /// <summary>True when the request failed for want of a connection (no internet, or no answer in time).</summary>
    public static bool IsNetwork(Exception? ex) => Classify(ex) != Kind.Other;

    /// <summary>The text to show for a failure: a plain sentence for a missing connection, otherwise the exception's own message.</summary>
    public static string Describe(Exception ex) => Classify(ex) switch
    {
        Kind.Offline => OfflineText,
        Kind.NoAnswer => NoAnswerText,
        _ => ex.Message,
    };

    public static string OfflineText =>
        Phone ? L("Dein Handy hat gerade keine Internetverbindung.")
        : OperatingSystem.IsMacOS() ? L("Dein Mac hat gerade keine Internetverbindung.")
        : L("Dein PC hat gerade keine Internetverbindung.");

    public static string NoAnswerText =>
        Phone ? L("Der Dienst antwortet gerade nicht. Ist dein Handy mit dem Internet verbunden?")
        : OperatingSystem.IsMacOS() ? L("Der Dienst antwortet gerade nicht. Ist dein Mac mit dem Internet verbunden?")
        : L("Der Dienst antwortet gerade nicht. Ist dein PC mit dem Internet verbunden?");
}
