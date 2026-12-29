namespace Nightclash.GameApi.UI;

/// <summary>
/// One named thing of a Screen. Setting a property only notes the new value: the screen shows it on its next frame, and again
/// each time it is opened. Any thread.
/// </summary>
public class Part
{
    volatile bool visible = true;
    bool? shownVisible; // what the game's window has now; null = a new window, not written yet
    private volatile PartPosition? position; // null = its own place
    private PartPosition? shownPosition;

    internal Part(string name, int x, int y)
    {
        Name = name;
        X = x;
        Y = y;
    }

    /// <summary>
    /// Its name, after the names of the groups it is in ("Row0/Hero").
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Where the screen file has it, from the left of the screen or of its group.
    /// </summary>
    public int X { get; }

    /// <summary>
    /// Where the screen file has it, from the top of the screen or of its group.
    /// </summary>
    public int Y { get; }

    /// <summary>
    /// Where the top left corner of a turned part really is, from X and Y.
    /// </summary>
    internal PartPosition Corner { get; init; } = new() { X = 0, Y = 0 };

    public bool Visible
    {
        get => visible;
        set => visible = value;
    }

    /// <summary>
    /// Puts the top left corner of the part somewhere else, counted as X and Y are; of a turned part, the corner it has before it is turned.
    /// What is in a group goes with it.
    /// </summary>
    public void MoveTo(int x, int y)
    {
        position = new PartPosition { X = x + Corner.X, Y = y + Corner.Y };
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

    internal Label(string name, int x, int y) : base(name, x, y) { }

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

    internal Picture(string name, int x, int y) : base(name, x, y) { }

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
