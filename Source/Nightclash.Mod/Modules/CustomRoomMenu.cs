using Nightclash.GameApi.UI;
using Nightclash.Mod.Models;
using Nightclash.Mod.Services;
using Nightclash.Shared;
using Nightclash.Shared.ModFlags;
using Nightclash.Shared.UI.Names;

namespace Nightclash.Mod.Modules;

/// <summary>
/// The screens of custom matches, opened by "Custom Matches" at the Roundtable's table: make a room or find one, the list of
/// public rooms, the room. They only show CustomRoomModule and call it; leaving a screen never leaves the room.
/// Once the owner started, the players meet at the owner's Roundtable and the table's own menu takes over: its first row is Ready,
/// and the owner has Force start and Cancel match there (MatchmakingModule, Ready).
/// The table's dialogue and this module talk through event flags (GameFlags.CustomMatch): the dialogue asks, and waits while one
/// of these screens is open.
/// </summary>
public static class CustomRoomMenu
{
    const long RefreshListEveryMs = 5000;
    const long NoticeMs = 4000;
    const long ClosedAfterMs = 300; // between two screens none is open for a moment: the table keeps waiting
    const int RowNameLength = 18;

    // The boxes of the room's screen for each way to split the players. They lie one over the other.
    internal static readonly RoomBox[] TwoTeams =
    [
        new RoomBox { Background = RoomNames.TeamABox, Title = RoomNames.TeamATitle, Players = RoomNames.TeamAPlayers },
        new RoomBox { Background = RoomNames.TeamBBox, Title = RoomNames.TeamBTitle, Players = RoomNames.TeamBPlayers },
    ];
    private static readonly RoomBox[] ThreeTeams =
    [
        new RoomBox { Background = RoomNames.ThirdABox, Title = RoomNames.ThirdATitle, Players = RoomNames.ThirdAPlayers },
        new RoomBox { Background = RoomNames.ThirdBBox, Title = RoomNames.ThirdBTitle, Players = RoomNames.ThirdBPlayers },
        new RoomBox { Background = RoomNames.ThirdCBox, Title = RoomNames.ThirdCTitle, Players = RoomNames.ThirdCPlayers },
    ];
    private static readonly RoomBox[] NoTeams = [new RoomBox { Background = RoomNames.EveryoneBox, Title = RoomNames.EveryoneTitle, Players = RoomNames.EveryonePlayers }];

    static Menu? open; // the last one opened
    static Screen? roomScreen; // the same one, when it is the room
    static Menu? listMenu; // the last list of rooms opened
    static bool searching; // the list opens when Steam answers
    static bool fromList; // the player is entering a room of the list: if it fails, back to the list
    static bool wasBusy, wasInRoom;

    static IReadOnlyList<RoomListing> listed = []; // the rows of the open list
    static readonly List<Button> listRows = [];
    static long listAtMs;

    static string notice = ""; // why the last press did nothing, shown for a moment
    static long noticeAtMs;

    static readonly Button Start = Action("Start match", CustomRoomModule.Start);
    static readonly Button Loadout = new("", OpenLoadouts);
    static readonly Button Match = Action("", CustomRoomModule.NextMatch);
    static readonly Button Split = Action("", CustomRoomModule.NextSplit);
    static readonly Button Size = Action("", CustomRoomModule.NextSize);
    static readonly Button Bots = Action("", CustomRoomModule.ChangeBots);
    static readonly Button Team = Action("", CustomRoomModule.ChangeTeam);
    static readonly Button Invite = Action("Invite friends", () => CustomRoomModule.Invite());
    static readonly Button Access = Action("", () => CustomRoomModule.SetPrivate(CustomRoomModule.Current?.IsPrivate != true));

    static long busyAtMs; // the last time a screen was open or on its way

    public static void Update(GameSnapshot session)
    {
        if (session.Local is not { IsPlayerAtRoundtable: true })
        {
            CloseAll(); // no table and no screens out of the Roundtable; a flag left ON goes OFF back here
            wasInRoom = CustomRoomModule.Current is not null;
            return;
        }

        if (EventFlagRepository.IsFlagOn(GameFlags.CustomMatch.OpenRequested) == true)
        {
            // The table waits from the moment its request goes OFF: tell it first that a screen is coming.
            busyAtMs = Environment.TickCount64;
            SetFlag(GameFlags.CustomMatch.MenuOpen, true);
            EventFlagRepository.UpdateFlag(GameFlags.CustomMatch.OpenRequested, false);
            OpenFirst();
        }

        OnTableRow(GameFlags.CustomMatch.ReadyPressed, "Ready", MatchmakingModule.ToggleReady);
        OnTableRow(GameFlags.CustomMatch.ForcePressed, "Force start", MatchmakingModule.ForceStart);
        OnTableRow(GameFlags.CustomMatch.LeavePressed, "Cancel match / Leave room", CustomRoomModule.LeaveMatch);

        FollowRoom();
        FollowList();
        TellTable();
    }

    /// <summary>
    /// A row of the table's own menu was pressed while a match waits for its players.
    /// </summary>
    static void OnTableRow(uint flag, string row, Func<string?> act)
    {
        if (EventFlagRepository.IsFlagOn(flag) != true)
            return;
        Log.Info($"[ROOM] table: {row}");
        if (act() is { } refused)
            ToastRepository.ShowToast(refused);
        TellTable(); // before the answer: the menu may open again at once, with the new rows
        EventFlagRepository.UpdateFlag(flag, false);
    }

    // ---- The way in ----

    static void OpenFirst()
    {
        if (CustomRoomModule.Current is not null)
            OpenRoom();
        else if (CustomRoomModule.IsBusy)
            ToastRepository.ShowToast("Getting into a room...");
        else
            Show(new Menu("CUSTOM MATCHES")
            {
                new Button("Create public room", () => Create(isPrivate: false)),
                new Button("Create private room", () => Create(isPrivate: true)),
                new Button("Browse rooms", Browse),
            });
    }

    static void Create(bool isPrivate)
    {
        fromList = false;
        if (CustomRoomModule.Create(isPrivate) is { } refused)
            ToastRepository.ShowToast(refused);
    }

    // ---- The list of public rooms ----

    static void Browse()
    {
        searching = true;
        if (CustomRoomModule.Search(OpenList) is { } refused)
        {
            searching = false;
            ToastRepository.ShowToast(refused);
        }
    }

    static void OpenList(IReadOnlyList<RoomListing> rooms)
    {
        if (!searching)
            return; // the player went somewhere else meanwhile
        searching = false;
        listed = rooms.Take(Menu.MaxRows - 2).ToArray();
        listAtMs = Environment.TickCount64;

        listRows.Clear();
        foreach (RoomListing room in listed)
            listRows.Add(new Button(RowOf(room), () => Enter(room)));

        var menu = new Menu("OPEN ROOMS") { Cancelled = OpenFirst };
        menu.Add(new Button(listed.Count == 0 ? "No open rooms. Search again" : "Search again", Browse));
        foreach (Button row in listRows)
            menu.Add(row);
        menu.Add(new Button("Back", OpenFirst));
        Show(menu);
        listMenu = menu;
    }

    /// <summary>
    /// While the list is open its rooms are searched again: the rows say what changed, and stay where they are so that nobody
    /// presses the wrong one. New rooms come in with "Search again", or at once when the list was empty.
    /// </summary>
    static void FollowList()
    {
        if (listMenu is not { IsOpen: true } list || Environment.TickCount64 - listAtMs < RefreshListEveryMs)
            return;
        listAtMs = Environment.TickCount64;
        CustomRoomModule.Search(rooms =>
        {
            if (listMenu != list || !list.IsOpen)
                return;
            if (listed.Count == 0 && rooms.Count > 0)
            {
                searching = true;
                OpenList(rooms);
                return;
            }
            for (int index = 0; index < listed.Count; index++)
                listRows[index].Text = rooms.FirstOrDefault(room => room.Lobby == listed[index].Lobby) is { } room
                    ? RowOf(room)
                    : $"{Short(listed[index].OwnerName)}'s room: full or closed";
        });
    }

    internal static string RowOf(RoomListing room) => $"{Short(room.OwnerName)}'s room   {room.Mode.ShortName}   {room.Players}/{room.Size}";

    static void Enter(RoomListing room)
    {
        fromList = true;
        if (CustomRoomModule.Join(room.Lobby) is { } refused)
            ToastRepository.ShowToast(refused);
    }

    // ---- The room ----

    /// <summary>
    /// The room opens by itself when the player gets into one (made, chosen in the list, or by an invite), and its screens go away
    /// with it and when the match starts.
    /// </summary>
    static void FollowRoom()
    {
        bool busy = CustomRoomModule.IsBusy;
        if (CustomRoomModule.Current is not { } room)
        {
            if (wasInRoom)
                CloseAll();
            else if (wasBusy && !busy && fromList)
                Browse(); // the room did not let the player in (the toast said why)
            if (!busy)
                fromList = false;
            wasInRoom = false;
            wasBusy = busy;
            return;
        }

        if (!wasInRoom)
        {
            fromList = false;
            OpenRoom();
        }
        wasInRoom = wasBusy = true;

        if (CustomRoomModule.IsPlaying)
            CloseAll();
        else if (roomScreen is { IsOpen: true } screen)
            Write(screen, room);
    }

    static void OpenRoom()
    {
        if (CustomRoomModule.Current is not { } room)
            return;
        if (CustomRoomModule.IsPlaying)
        {
            ToastRepository.ShowToast("The match is starting");
            return;
        }

        notice = "";
        var screen = new Screen(RoomNames.File, "CUSTOM MATCH");
        Button[] rows = CustomRoomModule.IsOwner
            ? [Start, Loadout, Match, Split, Size, Bots, Team, Invite, Access, new Button("Players", OpenPlayers), new Button("Close room", AskToClose)]
            : [Team, Loadout, Invite, new Button("Leave room", Leave)];
        foreach (Button row in rows)
            screen.Add(row);
        Write(screen, room);
        Show(screen);
        roomScreen = screen;
    }

    static void Write(Screen screen, CustomRoom room)
    {
        Loadout.Text = room.Mode.Match == MatchMode.BattleRoyale ? "Loadout: not in Battle Royale" : $"Loadout: {LoadoutModule.GetSelectedLoadoutText()}";
        Match.Text = $"Mode: {room.Mode.MatchName}";
        Split.Text = $"Teams: {room.Mode.Split}";
        Size.Text = $"Room size: {room.Size}";
        Bots.Text = room.HasBots ? "Fill with bots: yes" : "Fill with bots: no";
        Team.Text = room.Mode.HasTeams ? "Change team" : "Change team: no teams";
        Access.Text = room.IsPrivate ? "Room: private" : "Room: public";

        if (room.Mode.HasTeams)
            WriteTeams(screen, room);
        else
            WriteEveryone(screen, room);

        string status = room.Missing() ?? (CustomRoomModule.IsOwner ? "You can start the match" : "Waiting for the owner to start");
        if (notice != "" && Environment.TickCount64 - noticeAtMs < NoticeMs)
            status = notice;
        string access = room.IsPrivate ? "Private" : "Public";
        screen.Label(RoomNames.Info).Text =
            $"{Short(room.OwnerName)}'s room   {room.Mode.Name}   {access}   {room.Players.Count}/{room.Size} players\n{room.Mode.Goal}\n{status}";
    }

    internal static string PlayerName(RoomPlayer player) =>
        player.IsOwner ? $"* {Short(player.Name)}" : Short(player.Name);

    static void WriteTeams(Screen screen, CustomRoom room)
    {
        RoomBox[] boxes = room.Mode.TeamCount == 2 ? TwoTeams : ThreeTeams;
        ShowBoxes(screen, boxes);
        int[] open = room.Teams.OpenPlaces(room.Mode.TeamCount, room.Mode.PlacesIn(room.Size), room.Size);
        for (int team = 0; team < boxes.Length; team++)
        {
            RoomPlayer[] players = [.. room.Players.Where(player => player.Team == team)];
            screen.Label(boxes[team].Title).Text = $"{CustomRoomModule.TeamName(team).ToUpperInvariant()}   {players.Length}/{players.Length + open[team]}";
            screen.Label(boxes[team].Players).Text = GetPlayersText(players, open[team]);
        }
    }

    static void WriteEveryone(Screen screen, CustomRoom room)
    {
        ShowBoxes(screen, NoTeams);
        screen.Label(RoomNames.EveryoneTitle).Text = $"PLAYERS   {room.Players.Count}/{room.Size}";
        screen.Label(RoomNames.EveryonePlayers).Text = GetPlayersText(room.Players, Math.Max(0, room.Size - room.Players.Count));
    }

    /// <summary>
    /// The players of a box, one per line, then a line for each place nobody took.
    /// </summary>
    internal static string GetPlayersText(IEnumerable<RoomPlayer> players, int openPlaces)
    {
        return string.Join('\n', players.Select(PlayerName).Concat(Enumerable.Repeat("Open", openPlaces)));
    }

    /// <summary>
    /// The room's boxes lie one over the other: shows these and hides the rest.
    /// </summary>
    internal static void ShowBoxes(Screen screen, RoomBox[] shown)
    {
        foreach (RoomBox box in (RoomBox[])[.. TwoTeams, .. ThreeTeams, .. NoTeams])
        {
            bool visible = shown.Contains(box);
            screen.Find(box.Background).Visible = visible;
            foreach (Label label in (Label[])[screen.Label(box.Title), screen.Label(box.Players)])
            {
                label.Visible = visible;
                if (!visible)
                    label.Text = "";
            }
        }
    }

    /// <summary>
    /// The "Loadout" row: which saved loadout this player takes to the room's match. Loadouts are made and edited at the table.
    /// </summary>
    static void OpenLoadouts()
    {
        if (CustomRoomModule.Current is { Mode.Match: MatchMode.BattleRoyale })
        {
            BackToRoom("Battle Royale does not use a loadout");
        }
        else if (!LoadoutModule.HasSavedLoadouts)
        {
            BackToRoom("No saved loadouts yet: make one at the table, in Loadouts");
        }
        else
        {
            Show(LoadoutModule.GetArenaLoadoutMenu(OpenRoom, OpenRoom));
        }
    }

    // ---- The owner's menus ----

    static void OpenPlayers()
    {
        RoomPlayer[] others = [.. (CustomRoomModule.Current?.Players ?? []).Where(player => !player.IsOwner)];
        bool hasTeams = CustomRoomModule.Current is { Mode.HasTeams: true };
        var menu = new Menu(others.Length == 0 ? "NOBODY ELSE IS HERE" : "PLAYERS") { Cancelled = OpenRoom };
        foreach (RoomPlayer player in others)
            menu.Add(new Button(hasTeams ? $"{Short(player.Name)}   {CustomRoomModule.TeamName(player.Team)}" : Short(player.Name), () => OpenPlayer(player)));
        menu.Add(new Button("Back", OpenRoom));
        Show(menu);
    }

    static void OpenPlayer(RoomPlayer player)
    {
        var menu = new Menu(Short(player.Name)) { Cancelled = OpenPlayers };
        if (CustomRoomModule.Current is { Mode.HasTeams: true } room)
            foreach (int team in Enumerable.Range(0, room.Mode.TeamCount).Where(team => team != player.Team))
                menu.Add(new Button($"Move to {CustomRoomModule.TeamName(team)}", () => BackToRoom(CustomRoomModule.Move(player.SteamId, team))));
        if (!player.IsBot)
        {
            menu.Add(new Button("Remove from the room", () => BackToRoom(CustomRoomModule.Remove(player.SteamId))));
        }
        menu.Add(new Button("Back", OpenPlayers));
        Show(menu);
    }

    static void AskToClose()
    {
        int people = CustomRoomModule.Current?.Players.Count(player => !player.IsBot) ?? 0;
        if (people <= 1)
        {
            Leave();
            return;
        }
        var menu = new Menu("CLOSE THE ROOM FOR EVERYONE?") { Cancelled = OpenRoom };
        menu.Add(new Button("No", OpenRoom));
        menu.Add(new Button("Yes, close it", Leave));
        Show(menu);
    }

    static void Leave()
    {
        if (CustomRoomModule.Leave() is { } refused)
            ToastRepository.ShowToast(refused);
    }

    static void BackToRoom(string? refused)
    {
        OpenRoom();
        Notice(refused);
    }

    // ---- Shared ----

    /// <summary>
    /// A row of the room that leaves the screen open; when it cannot be done the screen says why.
    /// </summary>
    static Button Action(string text, Func<string?> act) => new(text, () => Notice(act())) { StaysOpen = true };

    static void Notice(string? refused)
    {
        notice = refused ?? "";
        noticeAtMs = Environment.TickCount64;
    }

    static void Show(Menu menu)
    {
        roomScreen = null;
        open = menu;
        menu.Open();
    }

    static void CloseAll()
    {
        searching = false;
        open?.Close();
        open = null;
        roomScreen = null;
    }

    static void TellTable()
    {
        long now = Environment.TickCount64;
        if (open is { IsOpen: true } || searching || (CustomRoomModule.IsBusy && CustomRoomModule.Current is null))
            busyAtMs = now;
        SetFlag(GameFlags.CustomMatch.MenuOpen, now - busyAtMs < ClosedAfterMs);
        SetFlag(GameFlags.CustomMatch.MatchWaiting, MatchmakingModule.WaitsForReady);
        SetFlag(GameFlags.CustomMatch.IsReady, MatchmakingModule.WaitsForReady && MatchmakingModule.IsReady);
        SetFlag(GameFlags.CustomMatch.IsOwner, MatchmakingModule.WaitsForReady && CustomRoomModule.IsOwner);
        SetFlag(GameFlags.CustomMatch.InRoom, CustomRoomModule.IsBusy);
    }

    static void SetFlag(uint flag, bool on)
    {
        // Read, not remembered: a save can hold a flag ON from a game that was closed at a bad moment.
        if (EventFlagRepository.IsFlagOn(flag) != on)
            EventFlagRepository.UpdateFlag(flag, on);
    }

    internal static string Short(string name) => name.Length <= RowNameLength ? name : name[..(RowNameLength - 1)] + "…";
}
