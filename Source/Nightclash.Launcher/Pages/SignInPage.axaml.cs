using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Nightclash.Launcher.Services;
using Nightclash.Shared.Models;

namespace Nightclash.Launcher.Pages;

/// <summary>
/// The first page of a player who is not signed in: nothing else opens before it.
/// </summary>
public partial class SignInPage : UserControl
{
    private CancellationTokenSource? _signIn;

    public SignInPage()
    {
        InitializeComponent();
        ShowState("Sign in with your Steam account to play.");
    }

    /// <summary>
    /// The player signed in.
    /// </summary>
    public event EventHandler<PlayerAccount>? SignedIn;

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _signIn?.Cancel();
    }

    /// <summary>
    /// One button for both moments: sign in, and give up while Steam's page is open.
    /// </summary>
    private async void OnSignInClick(object? sender, RoutedEventArgs e)
    {
        if (_signIn != null)
        {
            _signIn.Cancel();
        }
        else
        {
            await SignIn();
        }
    }

    private async Task SignIn()
    {
        TimeSpan longestWait = TimeSpan.FromMinutes(5);

        using CancellationTokenSource signIn = new(longestWait);
        _signIn = signIn;
        ShowState("Finish signing in on Steam's page.");
        PlayerAccount? player = await SignInService.SignIn(signIn.Token);
        _signIn = null;

        bool wasGivenUp = signIn.IsCancellationRequested;
        if (!wasGivenUp && TopLevel.GetTopLevel(this) is Window window)
        {
            window.Activate();
        }
        if (player != null)
        {
            SignedIn?.Invoke(this, player);
            return;
        }
        ShowState(wasGivenUp ? "Sign in with your Steam account to play." : "The sign-in did not work. Check your connection and try again.");
    }

    private void ShowState(string text)
    {
        SignInText.Text = text;
        SignInButton.Content = _signIn != null ? "CANCEL" : "SIGN IN WITH STEAM";
    }
}
