using Nightclash.GameApi.Repositories;
using Nightclash.Shared;

namespace Nightclash.GameApi.UI;

/// <summary>
/// A Menu with more on the screen than its rows: the boxes, textures, pictures and texts of a layout (ScreenLayouts). They can change at any time,
/// also while the screen is open.
/// <code>
/// var room = new Screen(ScreenLayouts.Room, "CUSTOM MATCH") { new Button("Start", Start) };
/// room.Label("TeamATitle").Text = "TEAM A";
/// room.Open();
/// </code>
/// </summary>
public sealed class Screen : Menu
{
    /// <summary>
    /// The longest text AskText takes.
    /// </summary>
    public const int MaxTyped = TextInputRepository.MaxTypedLength;

    /// <summary>
    /// A question AskText made. `Shown`: the typing box is open.
    /// </summary>
    internal sealed record TextQuestion(int X, int Y, string Text, Action<string> Typed, long AskedMs)
    {
        public bool Shown { get; set; }
    }

    readonly Dictionary<string, Part> parts = [];
    volatile TextQuestion? question;

    public Screen(ScreenLayout layout, string title) : base(title)
    {
        Layout = layout;
        foreach (BoxShape box in layout.Boxes)
            parts.Add(box.Name, new Part(box.Name));
        foreach (TextureShape texture in layout.Textures)
            parts.Add(texture.Name, new Part(texture.Name));
        foreach (PictureShape picture in layout.Pictures)
            parts.Add(picture.Name, new Picture(picture.Name));
        foreach (TextShape text in layout.Texts)
            parts.Add(text.Name, new Label(text.Name));
        foreach (AnimatedText text in layout.Animations)
        {
            parts.Add(text.Name, new Animation(text));
        }
    }

    internal ScreenLayout Layout { get; }
    internal IEnumerable<Part> Parts => parts.Values;

    /// <summary>
    /// The game's window was seen with this layout since the last Open.
    /// </summary>
    internal bool Appeared { get; set; }

    internal TextQuestion? Question
    {
        get => question;
        set => question = value;
    }

    /// <summary>
    /// Opens the game's typing box over that part of the layout (the box is 460x57 pixels), with `text` in it. When the player
    /// confirms, `typed` runs on the mod thread with what is in the box; not when the player cancels or leaves it empty.
    /// Nothing happens when the screen is not open or already asks for a text.
    /// </summary>
    public void AskText(string part, string text, Action<string> typed)
    {
        (int x, int y) = Layout.PositionOf(Find(part).Name);
        if (IsOpen && question is null)
            question = new TextQuestion(x, y, text, typed, Environment.TickCount64);
    }

    /// <summary>
    /// A picture of the layout. Throws when the layout has no picture with that name.
    /// </summary>
    public Picture Picture(string name) => Find(name) as Picture ?? throw new ArgumentException($"\"{name}\" of {Layout.FileName} is not a picture");

    /// <summary>
    /// A text of the layout. Throws when the layout has no text with that name.
    /// </summary>
    public Label Label(string name) => Find(name) as Label ?? throw new ArgumentException($"\"{name}\" of {Layout.FileName} is not a text");

    /// <summary>
    /// A text with an animation. Throws when the layout has none with that name.
    /// </summary>
    public Animation Animation(string name) => Find(name) as Animation ?? throw new ArgumentException($"\"{name}\" of {Layout.FileName} is not an animation");

    /// <summary>
    /// A box, a texture, a picture or a text of the layout. Throws when the layout has no part with that name.
    /// </summary>
    public Part Find(string name) => parts.TryGetValue(name, out Part? part) ? part : throw new ArgumentException($"{Layout.FileName} has no part \"{name}\"");
}
