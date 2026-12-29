using Avalonia;
using Avalonia.Controls;
using Nightclash.Launcher.Models;
using Nightclash.Launcher.Services;

namespace Nightclash.Launcher.Pages;

/// <summary>
/// The loadouts the player saved in the game, to look at only.
/// </summary>
public partial class LoadoutsPage : UserControl
{
    private Window? _window;

    public LoadoutsPage()
    {
        InitializeComponent();
        ShowLoadouts();
    }

    /// <summary>
    /// Reads the loadouts again every time the player comes back to the launcher: the game changes them.
    /// </summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window != null)
        {
            _window.Activated += OnWindowActivated;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_window != null)
        {
            _window.Activated -= OnWindowActivated;
            _window = null;
        }
    }

    private void OnWindowActivated(object? sender, EventArgs e)
    {
        ShowLoadouts();
    }

    private void ShowLoadouts()
    {
        int? chosenSlot = (LoadoutList.SelectedItem as SavedLoadout)?.Slot;
        List<SavedLoadout>? loadouts = LoadoutService.GetLoadouts();

        EmptyText.Text = loadouts == null ? "Your loadouts could not be read" : "No loadouts yet";
        EmptyDetail.Text = loadouts == null
            ? "Open the game and look at them there. If they are gone too, send us your log."
            : "Create one in the game, at the Sparring Equipment in the Roundtable Hold.";

        LoadoutList.ItemsSource = loadouts;
        LoadoutList.SelectedItem = loadouts?.FirstOrDefault(loadout => loadout.Slot == chosenSlot) ?? loadouts?.FirstOrDefault();
        ShowLoadout();
    }

    private void OnLoadoutChanged(object? sender, SelectionChangedEventArgs e)
    {
        ShowLoadout();
    }

    private void ShowLoadout()
    {
        SavedLoadout? loadout = LoadoutList.SelectedItem as SavedLoadout;
        DetailScroll.IsVisible = loadout != null;
        EmptyPanel.IsVisible = loadout == null;
        if (loadout != null)
        {
            NameText.Text = loadout.Name;
            LeftHandList.ItemsSource = loadout.LeftHand;
            RightHandList.ItemsSource = loadout.RightHand;
            QuickItemList.ItemsSource = loadout.QuickItems;
            QuickItemPanel.IsVisible = loadout.QuickItems.Count > 0;
        }
    }
}
