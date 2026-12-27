using Nightclash.GameApi.Repositories;
using Nightclash.Shared.UI;
using Nightclash.Shared.UI.Models;

namespace Nightclash.GameApi.UI;

/// <summary>
/// A Menu with more on the screen than its rows: the pieces of one of our screen files (Nightclash.Shared/UI/Screens, UI_EDITOR.md). They can
/// change at any time, also while the screen is open. Their names are constants made from the file.
/// <code>
/// var room = new Screen(RoomNames.File, "CUSTOM MATCH") { new Button("Start", Start) };
/// room.Label(RoomNames.TeamATitle).Text = "TEAM A";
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

    /// <param name="fileName">The screen file, without ".json".</param>
    /// <param name="title">What the side menu shows over its rows.</param>
    public Screen(string fileName, string title) : base(title)
    {
        Layout = ScreenFileRepository.GetScreenFile(fileName);
        AddParts(Layout.Pieces, "");
    }

    internal ScreenFile Layout { get; }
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
    /// Opens the game's typing box over that part of the screen (the box is 460x57 pixels), with `text` in it. When the player
    /// confirms, `typed` runs on the mod thread with what is in the box; not when the player cancels or leaves it empty.
    /// Nothing happens when the screen is not open or already asks for a text.
    /// </summary>
    public void AskText(string part, string text, Action<string> typed)
    {
        int x = 0;
        int y = 0;
        for (int end = part.Length; end != -1; end = part.LastIndexOf('/', end - 1)) // the part, and the groups it is in
        {
            Part place = Find(part[..end]);
            x += place.X;
            y += place.Y;
        }
        if (IsOpen && question is null)
            question = new TextQuestion(x, y, text, typed, Environment.TickCount64);
    }

    /// <summary>
    /// A picture of the screen. Throws when it has no picture with that name.
    /// </summary>
    public Picture Picture(string name) => Find(name) as Picture ?? throw new ArgumentException($"\"{name}\" of {Layout.File} is not a picture");

    /// <summary>
    /// A text of the screen. Throws when it has no text with that name.
    /// </summary>
    public Label Label(string name) => Find(name) as Label ?? throw new ArgumentException($"\"{name}\" of {Layout.File} is not a text");

    /// <summary>
    /// A part with an animation. Throws when the screen has none with that name.
    /// </summary>
    public Animation Animation(string name) => Find(name) as Animation ?? throw new ArgumentException($"\"{name}\" of {Layout.File} is not an animation");

    /// <summary>
    /// Any part of the screen, also a group. Throws when it has none with that name.
    /// </summary>
    public Part Find(string name) => parts.TryGetValue(name, out Part? part) ? part : throw new ArgumentException($"{Layout.File} has no part \"{name}\"");

    /// <summary>
    /// Fills the texts with the examples its file has for the editor, and every picture with `icon`: to see a screen that has no code yet.
    /// </summary>
    public void ShowSamples(Icon icon)
    {
        ShowSamples(Layout.Pieces, "", icon);
    }

    private void ShowSamples(Piece[] pieces, string group, Icon icon)
    {
        foreach (Piece piece in pieces)
        {
            if (piece.Name == null || piece.Animate != null)
            {
                continue;
            }
            if (piece is GroupPiece inside)
            {
                for (int copy = 0; copy < (inside.Repeat?.Count ?? 1); copy++)
                {
                    string number = inside.Repeat != null ? copy.ToString() : "";
                    ShowSamples(inside.Pieces, $"{group}{piece.Name}{number}/", icon);
                }
            }
            else if (piece is TextPiece text)
            {
                Label(group + piece.Name).Text = text.Sample ?? "";
            }
            else if (piece is PicturePiece)
            {
                Picture(group + piece.Name).Icon = icon;
            }
        }
    }

    /// <summary>
    /// `group`: the name of the group the pieces are in and a '/', or nothing.
    /// </summary>
    private void AddParts(Piece[] pieces, string group)
    {
        foreach (Piece piece in pieces)
        {
            if (piece.Name == null)
            {
                continue;
            }
            if (piece is GroupPiece { Repeat: not null } repeated)
            {
                for (int copy = 0; copy < repeated.Repeat.Count; copy++)
                {
                    string name = $"{group}{piece.Name}{copy}";
                    parts.Add(name, new Part(name, piece.X + copy * repeated.Repeat.X, piece.Y + copy * repeated.Repeat.Y));
                    AddParts(repeated.Pieces, name + "/");
                }
                continue;
            }

            Part part = GetPart(piece, group + piece.Name);
            parts.Add(part.Name, part);
            if (piece is GroupPiece { Animate: null } single)
            {
                AddParts(single.Pieces, part.Name + "/");
            }
        }
    }

    private static Part GetPart(Piece piece, string name)
    {
        if (piece.Animate != null)
        {
            return new Animation(name, piece.X, piece.Y, piece.Animate);
        }
        (double cornerX, double cornerY) = PieceShape.GetCorner(piece, 1, piece.Rotation);
        var corner = new PartPosition { X = (int)Math.Round(cornerX), Y = (int)Math.Round(cornerY) };
        if (piece is TextPiece)
        {
            return new Label(name, piece.X, piece.Y) { Corner = corner };
        }
        if (piece is PicturePiece)
        {
            return new Picture(name, piece.X, piece.Y) { Corner = corner };
        }
        return new Part(name, piece.X, piece.Y) { Corner = corner };
    }
}
