using System.Net.Sockets;
using BibleStudy.Core;
using Xunit;

namespace BibleStudy.Tests;

public class NetErrorTests
{
    [Fact]
    public void An_unknown_host_says_there_is_no_internet_instead_of_the_technical_text()
    {
        // what HttpClient throws without a network: "Der angegebene Host ist unbekannt. (api.github.com:443)"
        var ex = new HttpRequestException(HttpRequestError.NameResolutionError, "Der angegebene Host ist unbekannt. (api.github.com:443)",
            new SocketException((int)SocketError.HostNotFound));
        Assert.Equal(NetError.Kind.Offline, NetError.Classify(ex));
        Assert.Equal(NetError.OfflineText, NetError.Describe(ex));
        Assert.DoesNotContain("api.github.com", NetError.Describe(ex));
    }

    [Fact]
    public void A_broken_network_deep_inside_another_error_is_found()
    {
        var ex = new IOException("Der Server ist gerade nicht erreichbar.",
            new HttpRequestException("x", new SocketException((int)SocketError.NetworkUnreachable)));
        Assert.Equal(NetError.Kind.Offline, NetError.Classify(ex));
    }

    [Fact]
    public void A_timeout_says_the_service_does_not_answer()
    {
        var ex = new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout", new TimeoutException());
        Assert.Equal(NetError.Kind.NoAnswer, NetError.Classify(ex));
        Assert.Equal(NetError.NoAnswerText, NetError.Describe(ex));
    }

    [Fact]
    public void Other_errors_keep_their_own_message()
    {
        // a refused local service (Ollama not started) or an HTTP error is not a missing internet connection
        Assert.Equal("refused", NetError.Describe(new HttpRequestException("refused", new SocketException((int)SocketError.ConnectionRefused))));
        Assert.Equal("Disk full", NetError.Describe(new IOException("Disk full")));
        Assert.Equal(NetError.Kind.Other, NetError.Classify(new TaskCanceledException()));   // cancelled by the user
    }

    [Fact]
    public void The_message_names_the_device()
    {
        Assert.Contains(OperatingSystem.IsMacOS() ? "Mac" : "PC", NetError.OfflineText);
        Environment.SetEnvironmentVariable("BIBLESTUDY_PHONE", "1");
        try { Assert.Contains("Handy", NetError.OfflineText); Assert.Contains("Handy", NetError.NoAnswerText); }
        finally { Environment.SetEnvironmentVariable("BIBLESTUDY_PHONE", null); }
    }
}
