using Nightclash.Mod.Models;
using System.Numerics;

namespace Nightclash.Mod.Modules;

// Room data is writable only by the room owner. Member data lets each guest
// acknowledge its own native roster. Scope every value to this room start.
internal sealed class BotMatchSync(int start, RoomTeams teams, bool host,
    Func<string, string> read, Func<string, string, bool> write,
    Func<ulong, string> member, Action<string> announce, Func<bool> ownerPresent)
{
    internal const string MemberKey = "botRoster";
    const string StatusKey = "botMatch";
    readonly string prefix = $"{start}:";
    readonly ulong[] humans = [.. teams.Humans];
    readonly HashSet<int> sides = [.. teams.Players.Select(id => teams.TeamOf(id)!.Value)];
    long? waitingSince;
    long nextPoll, nextAnnouncement;
    int sequence;
    public uint Life { get; private set; } = 1;
    string ReadyValue => $"{prefix}ready:{Life}";
    internal void NextLife()
    {
        Life++;
        Ready = false;
        waitingSince = null;
        nextPoll = nextAnnouncement = 0;
    }
    public bool Ready { get; private set; }
    public bool Failed { get; private set; }
    public bool Host => host;

    // A separate record for each bot allows late readers to skip missed lives
    // without resetting the input streams of surviving teammates.
    internal bool PublishRespawn(ulong id, uint life, Vector3 launch, Vector3 landing) =>
        host && Ready && !Failed && life > 1 && teams.Bots.Contains(id) &&
        write($"botLife{id}", $"{prefix}{life}:" + IslandBotSpawns.Encode([launch, landing]));

    internal bool TryRespawn(ulong id, uint current, out uint life, out Vector3 launch, out Vector3 landing)
    {
        launch = landing = default;
        life = 0;
        if (host || !Ready || Failed || !teams.Bots.Contains(id))
            return false;
        string value = read($"botLife{id}");
        if (!value.StartsWith(prefix, StringComparison.Ordinal))
            return false;
        var parts = value[prefix.Length..].Split(':', 2);
        if (parts.Length != 2 || !uint.TryParse(parts[0], out life) || life <= current ||
            IslandBotSpawns.Decode(parts[1], 2) is not { } points)
            return false;
        launch = points[0];
        landing = points[1];
        return true;
    }

    internal bool PublishSpawns(string value) => host && !Failed && write("botSpawns", prefix + value);
    internal string? Spawns()
    {
        string data = read("botSpawns");
        return data.StartsWith(prefix, StringComparison.Ordinal) ? data[prefix.Length..] : null;
    }

    public void Poll(long now, bool bound, bool failed)
    {
        bool firstFailure = failed && !Failed;
        if (now < nextPoll && !firstFailure)
            return;
        if (firstFailure)
        {
            Failed = true;
            Ready = false;
            nextAnnouncement = 0;
        }
        nextPoll = now + 200;
        waitingSince ??= now;
        if (!ownerPresent())
        {
            Failed = true;
            Ready = false;
            return;
        }
        if (!Ready && now - waitingSince >= 90000)
            Failed = true;

        if (host)
        {
            if (!Failed && humans.Any(id => member(id) == prefix + "failed"))
                Failed = true;
            if (Failed)
            {
                Ready = false;
                if (read(StatusKey) != prefix + "failed")
                    write(StatusKey, prefix + "failed");
                return;
            }
            if (!Ready && bound && humans.All(id => member(id) == ReadyValue))
                Ready = write(StatusKey, ReadyValue);
        }
        else
        {
            string state = read(StatusKey);
            Failed |= state == prefix + "failed";
            Ready = !Failed && bound && (Ready || state == ReadyValue);
        }

        if (!Ready && (bound || Failed) && now >= nextAnnouncement)
        {
            announce(Failed ? prefix + "failed" : ReadyValue);
            nextAnnouncement = now + 1000;
        }
    }

    // A draw repeats the score, so the round number on the HUD cannot be
    // used as a message sequence. Retain each result for slower peers.
    string ResultKey => $"botResult{sequence}";

    internal bool Publish(int winner, bool timed)
    {
        if (!host || !Ready || (winner != -1 && !sides.Contains(winner)))
            return false;
        if (!write(ResultKey, $"{prefix}{winner}:{(timed ? 1 : 0)}"))
            return false;
        sequence++;
        return true;
    }

    internal bool TryReceive(out int winner, out bool timed)
    {
        winner = -1;
        timed = false;
        if (host || !Ready)
            return false;
        string value = read(ResultKey);
        if (!value.StartsWith(prefix, StringComparison.Ordinal))
            return false;
        string[] fields = value[prefix.Length..].Split(':');
        if (fields.Length != 2 || !int.TryParse(fields[0], out winner) ||
            (winner != -1 && !sides.Contains(winner)) || fields[1] is not ("0" or "1"))
            return false;
        timed = fields[1] == "1";
        sequence++;
        return true;
    }
}
