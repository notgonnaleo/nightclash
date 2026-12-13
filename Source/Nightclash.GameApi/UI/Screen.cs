using Nightclash.GameApi.Services;
using Nightclash.Shared;

namespace Nightclash.GameApi.UI;

/// <summary>
/// A Menu with more on the screen than its rows: the boxes and texts of a layout (ScreenLayouts). They can change at any time,
/// also while the screen is open.
/// <code>
/// var room = new Screen(ScreenLayouts.Room, "CUSTOM MATCH") { new Button("Start", Start) };
/// room.Label("TeamATitle").Text = "TEAM A";
/// room.Open();
/// </code>
/// </summary>
public sealed class Screen : Menu
{
    readonly Dictionary<string, Part> parts = [];

    public Screen(ScreenLayout layout, string title) : base(title)
    {
        Layout = layout;
        foreach (BoxShape box in layout.Boxes)
            parts.Add(box.Name, new Part(box.Name));
        foreach (TextShape text in layout.Texts)
            parts.Add(text.Name, new Label(text.Name));
    }

    internal ScreenLayout Layout { get; }
    internal IEnumerable<Part> Parts => parts.Values;

    /// <summary>
    /// The game's window was seen with this layout since the last Open.
    /// </summary>
    internal bool Appeared { get; set; }

    /// <summary>
    /// A text of the layout. Throws when the layout has no text with that name.
    /// </summary>
    public Label Label(string name) => Find(name) as Label ?? throw new ArgumentException($"\"{name}\" of {Layout.FileName} is not a text");

    /// <summary>
    /// A box or a text of the layout. Throws when the layout has no part with that name.
    /// </summary>
    public Part Find(string name) => parts.TryGetValue(name, out Part? part) ? part : throw new ArgumentException($"{Layout.FileName} has no part \"{name}\"");
}
