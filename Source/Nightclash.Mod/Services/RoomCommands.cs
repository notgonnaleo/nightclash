using Nightclash.Mod.Models;
using Nightclash.Mod.Modules;

namespace Nightclash.Mod.Services;

/// <summary>
/// The console commands of custom matches (CustomRoomModule). What happens later (entered, left, removed) comes as toasts;
/// room_status prints the last one.
/// </summary>
internal static class RoomCommands
{
    public static void Register(ConsoleCommands commands, Action<string> print)
    {
        // Null = done; otherwise why not.
        void Answer(string? refused, string done) => print(refused ?? done);

        void OnPlayer(string[] args, string command, Func<ulong, string?> act, string done)
        {
            IReadOnlyList<RoomPlayer> players = CustomRoomModule.Current?.Players ?? [];
            if (args.Length == 1 && int.TryParse(args[0], out int number) && number >= 1 && number <= players.Count)
                Answer(act(players[number - 1].SteamId), $"{players[number - 1].Name}: {done}");
            else
                print($"Usage: {command} <player number, see room_status>");
        }

        commands.Register("room_create", "Make a custom match room: room_create public | private", args =>
        {
            if (args is ["public"] or ["private"])
                Answer(CustomRoomModule.Create(args[0] == "private"), "Creating the room (see room_status)...");
            else
                print("Usage: room_create public | private");
        });
        commands.Register("room_list", "Search the public rooms with a free place", _ =>
            Answer(CustomRoomModule.Search(rooms => print(rooms.Count == 0
                ? "No open rooms."
                : string.Join('\n', rooms.Select((room, index) =>
                    $" {index + 1}. {room.OwnerName}'s room   {room.Mode.Name}   {room.Players}/{room.Mode.Places}")))), "Searching..."));
        commands.Register("room_join", "Enter a room: room_join <number from room_list | lobby id>", args =>
        {
            if (args.Length != 1 || !ulong.TryParse(args[0], out ulong room) || room == 0)
            {
                print("Usage: room_join <number from room_list | lobby id>");
                return;
            }
            IReadOnlyList<RoomListing> rooms = CustomRoomModule.Rooms;
            Answer(CustomRoomModule.Join(room <= (ulong)rooms.Count ? rooms[(int)room - 1].Lobby : room), "Entering the room (see room_status)...");
        });
        commands.Register("room_status", "Print the room: players, teams, ready, what is missing", _ => print(Describe()));
        commands.Register("room_team", "Go to the other team", _ => Answer(CustomRoomModule.ChangeSide(), "Changing teams..."));
        commands.Register("room_ready", "Ready / not ready", _ => Answer(CustomRoomModule.ToggleReady(), "Changed (see room_status)."));
        commands.Register("room_invite", "Open Steam's invite window, or invite one friend: room_invite [steam id]", args =>
        {
            ulong friend = 0;
            if (args.Length > 1 || (args.Length == 1 && !ulong.TryParse(args[0], out friend)))
                print("Usage: room_invite [steam id]");
            else
                Answer(CustomRoomModule.Invite(friend), friend == 0 ? "Steam's invite window is opening..." : "Invite sent.");
        });
        commands.Register("room_access", "Owner: room_access public | private", args =>
        {
            if (args is ["public"] or ["private"])
                Answer(CustomRoomModule.SetPrivate(args[0] == "private"), $"The room is {args[0]}.");
            else
                print("Usage: room_access public | private");
        });
        commands.Register("room_move", "Owner: move a player to the other team: room_move <number>", args =>
            OnPlayer(args, "room_move", CustomRoomModule.Move, "moved"));
        commands.Register("room_remove", "Owner: take a player out of the room: room_remove <number>", args =>
            OnPlayer(args, "room_remove", CustomRoomModule.Remove, "removed"));
        commands.Register("room_start", "Owner: start the match", _ => Answer(CustomRoomModule.Start(), "Starting the match..."));
        commands.Register("room_leave", "Leave the room (the owner leaving closes it)", _ => Answer(CustomRoomModule.Leave(), "Out of the room."));
    }

    internal static string Describe()
    {
        string news = CustomRoomModule.LastNews == "" ? "" : $"\nLast: {CustomRoomModule.LastNews}";
        if (CustomRoomModule.Current is not { } room)
            return (CustomRoomModule.IsBusy ? "Getting into a room..." : "Not in a room.") + news;

        var players = room.Players.Select((player, index) =>
            $" {index + 1}. {CustomRoomModule.TeamName(player.InTeamB)}   {player.Name}   {(player.IsOwner ? "owner" : player.Ready ? "ready" : "not ready")}");
        return $"{room.OwnerName}'s room   {(room.IsPrivate ? "private" : "public")}   {room.Mode.Name}   {room.Players.Count}/{room.Mode.Places}   lobby {room.Lobby}\n" +
               $"{string.Join('\n', players)}\n{room.Missing() ?? "Everyone is ready"}{news}";
    }
}
