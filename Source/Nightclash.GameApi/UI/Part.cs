namespace Nightclash.GameApi.UI;

/// <summary>
/// One named thing of a Screen. Setting a property only notes the new value: the screen shows it on its next frame, and again
/// each time it is opened. Any thread.
/// </summary>
public class Part
{
    volatile bool visible = true;
    bool? shownVisible; // what the game's window has now; null = a new window, not written yet

    internal Part(string name) => Name = name;

    public string Name { get; }

    public bool Visible
    {
        get => visible;
        set => visible = value;
    }

    internal bool TakeVisible(out bool value)
    {
        value = visible;
        bool changed = shownVisible != value && !(shownVisible is null && value); // a new window shows every part
        shownVisible = value;
        return changed;
    }

    /// <summary>
    /// The next window is a new one: nothing is written in it yet.
    /// </summary>
    internal virtual void Forget() => shownVisible = null;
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
