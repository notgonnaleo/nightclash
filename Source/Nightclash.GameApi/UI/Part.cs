namespace Nightclash.GameApi.UI;

/// <summary>
/// One named thing of a Screen. Setting a property only notes the new value: the screen shows it on its next frame, and again
/// each time it is opened. Any thread.
/// </summary>
public class Part
{
    volatile bool visible = true;
    bool? shownVisible; // what the game's window has now; null = a new window, not written yet
    private volatile PartPosition? position; // null = where the layout has it
    private PartPosition? shownPosition;

    internal Part(string name) => Name = name;

    public string Name { get; }

    public bool Visible
    {
        get => visible;
        set => visible = value;
    }

    /// <summary>
    /// Puts the part somewhere else: its top left corner, or its middle for an Animation, in pixels of the layout.
    /// </summary>
    public void MoveTo(int x, int y)
    {
        position = new PartPosition { X = x, Y = y };
    }

    private protected virtual bool ShouldShow => visible;

    /// <summary>
    /// The game itself just made the part visible.
    /// </summary>
    private protected void GameShowedIt() => shownVisible = true;

    internal bool TakeVisible(out bool value)
    {
        value = ShouldShow;
        bool changed = shownVisible != value && !(shownVisible is null && value); // a new window shows every part
        shownVisible = value;
        return changed;
    }

    /// <summary>
    /// Where the part goes. Null when the window already has it there.
    /// </summary>
    internal PartPosition? TakePosition()
    {
        PartPosition? wanted = position;
        if (wanted == shownPosition)
        {
            return null;
        }
        shownPosition = wanted;
        return wanted;
    }

    /// <summary>
    /// The next window is a new one: nothing is written in it yet.
    /// </summary>
    internal virtual void Forget()
    {
        shownVisible = null;
        shownPosition = null;
    }
}

/// <summary>
/// A text of a Screen. '\n' starts a new line.
/// </summary>
public sealed class Label : Part
{
    volatile string text = "";
    string shownText = "";

    internal Label(string name) : base(name) { }

    public string Text
    {
        get => text;
        set => text = value ?? "";
    }

    internal bool TakeText(out string value)
    {
        value = text;
        bool changed = shownText != value;
        shownText = value;
        return changed;
    }

    internal override void Forget()
    {
        base.Forget();
        shownText = "";
    }
}

/// <summary>
/// A place for one of the game's icons on a Screen. Hidden while it has none.
/// </summary>
public sealed class Picture : Part
{
    volatile Icon? icon;
    Icon? shownIcon;

    internal Picture(string name) : base(name) { }

    public Icon? Icon
    {
        get => icon;
        set => icon = value;
    }

    private protected override bool ShouldShow => base.ShouldShow && icon is not null;

    internal bool TakeIcon(out int number)
    {
        Icon? value = icon;
        number = value?.Number ?? 0;
        if (value is null || value == shownIcon)
            return false;
        shownIcon = value;
        GameShowedIt();
        return true;
    }

    internal override void Forget()
    {
        base.Forget();
        shownIcon = null;
    }
}
