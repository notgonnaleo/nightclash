using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Nightclash.Launcher.Repositories;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Services;

// For God's sake we need to put more effort on this integration, it works, its safe but it ain't at it greatest shape yet.
/// <summary>
/// Signing in with Steam. The player signs in on Steam's own page, in their browser; Steam sends the answer back to this PC, where
/// the launcher waits for it, and our server checks it with Steam. The launcher never sees a password.
/// </summary>
public static class SignInService
{
    /// <summary>
    /// True when the player has to sign in before anything else. A player who already did gets in even when our server is down. A build
    /// without the server's address has nowhere to sign in.
    /// </summary>
    public static bool NeedsSignIn()
    {
        return NightclashApiService.IsOn && SessionRepository.GetToken() == null;
    }

    /// <summary>
    /// The signed-in player, or null.
    /// </summary>
    public static async Task<PlayerAccount?> GetPlayer()
    {
        return SessionRepository.GetToken() != null ? await NightclashApiService.GetPlayer() : null;
    }

    /// <summary>
    /// Opens Steam's page and waits for the player. Null when they did not finish, or when it could not be confirmed.
    /// </summary>
    public static async Task<PlayerAccount?> SignIn(CancellationToken cancel)
    {
        const string AnswerPath = "/nightclash-sign-in";

        string site = $"http://localhost:{GetFreePort()}";
        string state = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

        using HttpListener listener = new();
        listener.Prefixes.Add(site + "/");
        try
        {
            listener.Start();
            OpenSteamPage(site, $"{site}{AnswerPath}?state={state}");
        }
        catch (Exception error) when (error is HttpListenerException or Win32Exception)
        {
            return null; // no port to listen on, or no browser to open
        }

        // Stopping the listener is what ends a wait that was given up.
        using CancellationTokenRegistration stop = cancel.Register(listener.Stop);
        while (true)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception error) when (error is HttpListenerException or ObjectDisposedException)
            {
                return null;
            }

            // Anything else on this PC can knock too (a browser asks for its icon): only the answer to our own question counts.
            NameValueCollection query = context.Request.QueryString;
            if (context.Request.Url?.AbsolutePath != AnswerPath || query["state"] != state)
            {
                context.Response.StatusCode = (int)HttpStatusCode.NotFound;
                context.Response.Close();
                continue;
            }

            PlayerAccount? player = await SendAnswer(query);
            await ShowPage(context.Response, player != null);
            return player;
        }
    }

    /// <summary>
    /// Forgets the player on this PC and on the server.
    /// </summary>
    public static async Task SignOut()
    {
        await NightclashApiService.SignOut();
        SessionRepository.UpdateToken(null);
    }

    private static async Task<PlayerAccount?> SendAnswer(NameValueCollection query)
    {
        Dictionary<string, string> answer = query.AllKeys
            .Where(key => key != null && key.StartsWith("openid.", StringComparison.Ordinal))
            .ToDictionary(key => key!, key => query[key] ?? "");
        SignInResponse? response = await NightclashApiService.SignIn(new SteamSignInRequest { Answer = answer });
        if (response == null)
        {
            return null;
        }
        SessionRepository.UpdateToken(response.Token);
        return response.Player;
    }

    private static void OpenSteamPage(string site, string returnTo)
    {
        const string SteamPage = "https://steamcommunity.com/openid/login";
        const string OpenIdVersion = "http://specs.openid.net/auth/2.0";
        const string AnyAccount = "http://specs.openid.net/auth/2.0/identifier_select";

        string url = SteamPage
            + "?openid.ns=" + Uri.EscapeDataString(OpenIdVersion)
            + "&openid.mode=checkid_setup"
            + "&openid.identity=" + Uri.EscapeDataString(AnyAccount)
            + "&openid.claimed_id=" + Uri.EscapeDataString(AnyAccount)
            + "&openid.realm=" + Uri.EscapeDataString(site)
            + "&openid.return_to=" + Uri.EscapeDataString(returnTo);
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    /// <summary>
    /// What the browser shows at the end.
    /// </summary>
    private static async Task ShowPage(HttpListenerResponse response, bool isSignedIn)
    {
        // I'm fine with this html injection but maybe later use our own .Web project with a redirect pagfe 
        // can be way more robust
        string title = isSignedIn ? "You are signed in" : "The sign-in did not work";
        string detail = isSignedIn ? "Close this tab and go back to the launcher." : "Go back to the launcher and try again.";
        string html = $"""
            <!DOCTYPE html>
            <html><head><meta charset="utf-8"><title>Nightclash</title></head>
            <body style="background:#0C0D10;color:#E9E4D8;font-family:sans-serif;text-align:center;padding-top:30vh">
            <h1 style="color:#D6B878;font-weight:normal">{title}</h1><p>{detail}</p></body></html>
            """;

        byte[] page = Encoding.UTF8.GetBytes(html);
        try
        {
            response.ContentType = "text/html; charset=utf-8";
            response.ContentLength64 = page.Length;
            await response.OutputStream.WriteAsync(page);
            response.Close();
        }
        catch (HttpListenerException)
        {
            // The player closed the tab first: the sign-in itself is done.
        }
    }

    private static int GetFreePort()
    {
        using TcpListener probe = new(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }
}
