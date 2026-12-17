using Nightclash.Mod.Network;
using Nightclash.GameApi.Models;
using Nightclash.Mod.Modules;
using System.Numerics;
using Nightclash.Mod.Models;

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

int cases = 0;
foreach (RoomMode mode in new[] { RoomMode.Arena, RoomMode.Solo, RoomMode.Duo, RoomMode.Trio })
for (int size = RoomMode.MinPlayers; size <= RoomMode.MaxPlayers; size++)
{
    RoomTeams teams = new();
    foreach (int count in Enumerable.Range(1, size).Concat(Enumerable.Range(1, size - 1).Reverse()))
    {
        ulong[] humans = [.. Enumerable.Range(100, count).Select(n => (ulong)n)];
        teams.Seat(humans, mode, size, true);
        Check(teams.Humans.Order().SequenceEqual(humans), "Lost human");
        Check(teams.Bots.Order().SequenceEqual(Enumerable.Range(1, size - count).Select(n => (ulong)n)), "Reservation mismatch");
        int[] counts = [.. Enumerable.Range(0, mode.TeamCount).Select(t => teams.Team(t).Count)];
        Check(counts.Max() <= mode.PlacesIn(size) && counts.Max() - counts.Min() <= 1, "Team balance");
        string saved = teams.ToString();
        teams = RoomTeams.Parse(saved);
        teams.Seat(humans.Reverse().ToArray(), mode, size, true);
        Check(saved == teams.ToString(), "Lobby order changed seats");
        cases++;
    }
    teams.Seat([100], mode, size, false);
    Check(teams.Players.SequenceEqual([100UL]), "Unfilled room retained bots");
}

RoomTeams duo = RoomTeams.Parse("100,101;1,102;103,104");
Check(duo.Move(101, 1, 2, false) && duo.TeamOf(102) == 1 && duo.TeamOf(1) == 0, "Guest displaced human");
Check(!duo.Move(101, 2, 2, false), "Guest moved another human");
duo.Seat([100,101,102,103,104], RoomMode.Duo, 6, true);
Check(duo.TeamOf(101) == 1, "Guest choice lost");
Console.WriteLine($"Passed {cases} room transitions, fill toggles and guest swaps.");

var controller = new BotController(1, 0);
BotObservation self = new(Vector3.Zero, 200, 200, 1, true, true, null, false);
VisiblePlayer ally = new(101, 0, Vector3.UnitX, false, false);
VisiblePlayer rival = new(102, 1, Vector3.UnitZ * 2, false, false);
var hit = controller.Step(0, self, [ally, rival]);
Check(hit.Target == rival.Id && hit.Pressed == PlayerButtons.Attack, "Attack");
Check(controller.Step(16, self, [ally, rival]).Released == PlayerButtons.Attack, "Release");
Check(controller.Step(100, self, [ally, rival]).Pressed == 0, "Recovery");
Check(controller.Step(500, self, [rival]).Target == 0, "Stale input");
Check(controller.Step(516, self, [rival with { Attacking = true }]).Pressed == PlayerButtons.Dodge, "Dodge");
Check(controller.Step(532, self with { CanAct = false }, []).Released == PlayerButtons.Dodge, "Lost control");
Check(controller.Step(548, self, [ally with { Downed = true }]).Held == PlayerButtons.Interact, "Revive");
var escape = controller.Step(564, self with { EscapeZone = true, NextWaypoint = Vector3.UnitX }, [rival]);
Check(escape.Move == Vector2.UnitX && escape.Target == 0 && escape.Released == PlayerButtons.Interact, "Zone priority");
Check(controller.Step(580, self with { Health = 25 }, [rival with { Position = Vector3.UnitZ * 9 }]).Pressed == PlayerButtons.Heal, "Heal");
var wounded = self with { Health = 65 };
var retreat = new BotController(1, 0);
var enemyBot = rival with { Id = 2 };
var flee = retreat.Step(0, wounded, [enemyBot, ally]);
Check(flee.Target == 2 && flee.Move == -Vector2.UnitY && flee.Held == PlayerButtons.Sprint, "Retreat from enemy bot");
Check(retreat.Step(110, wounded, [enemyBot with { Position = Vector3.UnitZ * 8 }]).Pressed == PlayerButtons.Heal, "Drink after retreat");
Check(retreat.Step(120, wounded, [enemyBot]).Released == PlayerButtons.Heal, "Release flask");
var skiller = new BotController(1, 0);
var midRange = enemyBot with { Position = Vector3.UnitZ * 4 };
Check(skiller.Step(0, self, [midRange]).Pressed == PlayerButtons.Skill, "Use skill against bot");
Check(PlayerInputBuffer.Actions(PlayerButtons.Skill) == 1UL << 16, "Character skill request");
for (int tick = 100; tick <= 1000; tick += 100)
    Check(skiller.Step(tick, self, [midRange]).Held != PlayerButtons.Skill, "Skill cooldown");
Check(new BotController(1, 0).Step(1, wounded with { HasFlask = false }, [enemyBot]).Held == PlayerButtons.Attack,
    "Fight without flask");
Console.WriteLine("Passed host command checks.");

RoomTeams roster = RoomTeams.Parse("100,1;101,2");
BotInputs sender = new(12, 3, 100, 100, roster);
BotInputs receiver = new(12, 3, 100, 101, roster);
Check(!sender.Bind(100, 1) && !sender.Bind(3, 1), "Invalid bot");
Check(sender.Bind(1, 1) && receiver.Bind(1, 1), "First life");
Check(!receiver.Publish(1, 1, hit, 10), "Guest issued input");
var attack = hit with { Target = 101 };
Check(sender.Publish(1, 1, attack, 10), "Host attack");
Check(sender.Publish(1, 1, attack with { Tick = 1, Held = 0 }, 11), "Host release");
Check(sender.Publish(1, 1, attack with { Tick = 2, Held = 0, Move = Vector2.UnitX }, 12), "Movement");
byte[][] packets = [.. sender.Drain(20)];
Check(packets.Length == 2, "Lost edges or redundant movement");
Check(!receiver.Receive(101, packets[0], 500) && !receiver.Receive(100, packets[0][..20], 500), "Sender or size");
Check(receiver.Receive(100, packets[0], 500) && !receiver.Receive(100, packets[0], 501), "Duplicate");
Check(receiver.Receive(100, packets[1], 502), "Movement packet");
Check(receiver.TryRead(1, 1, 503, out var first) && first.Pressed == PlayerButtons.Attack, "Guest attack");
Check(receiver.TryRead(1, 1, 504, out var second) && second.Released == PlayerButtons.Attack &&
    second.Move == Vector2.UnitX, "Guest release");
Check(receiver.TryRead(1, 1, 800, out var stop) && stop.Move == default &&
    !receiver.TryRead(1, 1, 801, out _), "Stopped on silence");
Check(sender.Publish(1, 1, attack with { Tick = 3, Held = PlayerButtons.Skill }, 801) &&
    receiver.Receive(100, sender.Drain(802).Single(), 803) &&
    receiver.TryRead(1, 1, 804, out var skillInput) && skillInput.Pressed == PlayerButtons.Skill,
    "Skill transport");
Check(receiver.Bind(1, 2) && !receiver.Receive(100, packets[0], 900), "Old life");
BotInputs rematch = new(12, 4, 100, 101, roster);
Check(rematch.Bind(1, 1) && !rematch.Receive(100, packets[0], 1000), "Old match");
Check(!sender.Publish(1, 1, attack with { Tick = 4, Move = new(float.NaN, 0) }, 30), "Invalid axes");
Console.WriteLine("Passed host-to-guest command transport checks.");

var teamsForSession = RoomTeams.Parse("100,1;101");
using var hostSession = new BotSession(12, 3, 100, 100, teamsForSession);
using var guestSession = new BotSession(12, 3, 100, 101, teamsForSession);
PlayerSlot owned = new(2, 73, PlayerSessionKind.Debug, true, false, false, 0, false, false, PlayerInputKind.Gamepad, 42);
SessionSlots Snapshot(PlayerSlot player) => new(6, [100, 101], [player]);
foreach (var bad in new[] { owned with { SharedData = true }, owned with { SharedSession = true },
    owned with { NetworkId = 101 }, owned with { Input = PlayerInputKind.Computer },
    owned with { IsMember = true }, owned with { LocalSerial = null }, owned with { Input = PlayerInputKind.Network }, owned with { Kind = PlayerSessionKind.Null } })
    Check(!hostSession.Bind(1, 1, 2, 42, Snapshot(bad)), "Unsafe binding");
Check(!hostSession.Bind(1, 1, 2, 41, Snapshot(owned)), "Foreign local player");
Check(!hostSession.Bind(1, 1, 2, 42, new(6, [100, 101], [owned, owned with { Index = 0, SessionId = 74 }])), "Shared serial");
Check(hostSession.Bind(1, 1, 2, 42, Snapshot(owned)), "Host bind");
Check(guestSession.Bind(1, 1, 3, 17, Snapshot(owned with { Index = 3, LocalSerial = 17 })), "Peer-local slot");
Check(hostSession.Participant(2, 73) == 1 && guestSession.Participant(3, 73) == 1 &&
    hostSession.Participant(2, 74) == 0 && guestSession.Participant(2, 73) == 0, "Local slot reuse");
Check(hostSession.TryCommand(1, 1, 1000, self, [ally with { Team = 1 }], out var hostHit), "Session command");
Check(guestSession.Inputs.Receive(100, hostSession.Inputs.Drain(1010).Single(), 2000), "Session packet");
Check(guestSession.TryCommand(1, 1, 2010, default, [], out var guestHit) &&
    guestHit == hostHit && guestHit.Pressed == PlayerButtons.Attack, "Command mismatch");
hostSession.Reconcile(Snapshot(owned with { SessionId = 74 }));
Check(!hostSession.Ready && !hostSession.Bind(1, 1, 2, 42, Snapshot(owned)), "Stale life");
Check(hostSession.Bind(1, 2, 2, 42, Snapshot(owned)), "Rebind");
Check(hostSession.Bind(1, 3, 2, 44, Snapshot(owned with { LocalSerial = 44, SessionId = 75 }), replacing: true),
    "Replace dead player without resetting session");
Check(hostSession.Participant(2, 75) == 1 && hostSession.Participant(2, 73) == 0 &&
    !hostSession.TryCommand(1, 2, 1200, self, [], out _), "Reject previous life");
hostSession.Dispose();
Check(!hostSession.Ready && !hostSession.TryCommand(1, 2, 1100, self, [], out _), "Disposed session");
Console.WriteLine("Passed bot session lifecycle checks with synthetic slot snapshots.");

var input = new PlayerInputBuffer();
input.Submit(hostHit, 100);
input.Submit(hostHit with { Held = 0 }, 105);
Check(input.Frame(110).Held == PlayerButtons.Attack && input.Frame(120).Held == 0, "Short button press");
input.Submit(hostHit with { Held = PlayerButtons.Guard }, 130);
Check(input.Frame(150).Held == PlayerButtons.Guard && input.Frame(381).Held == 0, "Stuck guard");
Check(PlayerInputBuffer.Actions(PlayerButtons.Attack | PlayerButtons.Guard | PlayerButtons.Interact |
    PlayerButtons.Sprint | PlayerButtons.Heal | PlayerButtons.Dodge) == 0x800B5, "Game action IDs");
Console.WriteLine("Passed action encoding and frame buffer checks.");

Check(PlayerInputBuffer.Direction(new(.25f, -.5f), false) == new Vector4(.25f, 0, -.5f, 0), "Analog travel");
Check(PlayerInputBuffer.Direction(new(0, -.25f), true) == -Vector4.UnitZ, "World facing");
Check(PlayerInputBuffer.Direction(new(float.NaN, 1), false) == default, "Invalid movement");
Check(PlayerInputBuffer.Direction(Vector2.Zero, true) == default, "Neutral aim");
Check(Math.Abs(PlayerInputBuffer.Direction(Vector2.One, false).Length() - 1) < .0001f, "Diagonal travel");
Console.WriteLine("Passed movement and facing conversion checks.");

Dictionary<string, string> lobby = [];
Dictionary<ulong, string> acknowledgements = [];
bool ownerPresent = true;
bool writeAllowed = true;
BotMatchSync Client(int start, ulong id) => new(start, teamsForSession, id == 100,
    key => lobby.GetValueOrDefault(key, ""),
    (key, value) =>
    {
        Check(id == 100, "Guest wrote a verdict");
        if (!writeAllowed) return false;
        lobby[key] = value;
        return true;
    },
    participant => acknowledgements.GetValueOrDefault(participant, ""),
    value => acknowledgements[id] = value, () => ownerPresent);
var owner = Client(9, 100);
var peer = Client(9, 101);
owner.Poll(0, true, false);
peer.Poll(0, false, false);
Check(!owner.Ready && !peer.Ready && !owner.Publish(1, false), "Premature match");
peer.Poll(200, true, false);
owner.Poll(400, true, false);
peer.Poll(600, true, false);
Check(owner.Ready && peer.Ready && !peer.Publish(0, false), "Round authority");
Vector3 lift = new(42, 190, -57), landing = new(66, 40, -22);
Check(!peer.PublishRespawn(1, 2, lift, landing) && owner.PublishRespawn(1, 2, lift, landing), "Host controls respawns");
Check(peer.TryRespawn(1, 1, out uint generation, out var startPoint, out var endPoint) &&
    generation == 2 && startPoint == lift && endPoint == landing &&
    !peer.TryRespawn(1, 2, out _, out _, out _), "Respawn once per life");
var timer = new BotRespawnTimer();
Check(!timer.Due(0, true, false) && !timer.Due(100, false, false) && !timer.Due(8000, false, false),
    "Downed transition cancels respawn");
Check(!timer.Due(9000, true, false) && !timer.Due(15999, true, false) && timer.Due(16000, true, false),
    "Respawn after seven seconds");
Check(!timer.Due(16050, false, false) && !timer.Due(17000, true, true) && !timer.Due(50000, true, true),
    "Final-circle deaths are permanent");
Check(!timer.Due(51000, true, false) && timer.Due(52000, true, true), "Honor an earlier death at the cutoff");
Console.WriteLine("Passed Battle Royale bot respawn checks.");
writeAllowed = false;
Check(!owner.Publish(0, false), "Dropped verdict");
writeAllowed = true;
Check(!owner.Publish(2, false) && owner.Publish(-1, true) && owner.Publish(1, false), "Host round sequence");
Check(peer.TryReceive(out int side, out bool timedRound) && side == -1 && timedRound, "Draw verdict");
Check(peer.TryReceive(out side, out timedRound) && side == 1 && !timedRound &&
    !peer.TryReceive(out _, out _), "Duplicate or missing round");
var nextOwner = Client(10, 100);
var nextPeer = Client(10, 101);
nextOwner.Poll(0, true, false);
Check(!nextOwner.Ready, "Stale guest readiness");
nextPeer.Poll(0, true, false);
nextOwner.Poll(200, true, false);
nextPeer.Poll(400, true, false);
Check(nextPeer.Ready && !nextPeer.TryReceive(out _, out _), "Old verdict leaked");
nextPeer.Poll(401, false, true);
Check(acknowledgements[101] == "10:failed", "Failure suppressed by announcement interval");
nextOwner.Poll(402, true, false);
Check(nextOwner.Failed && !nextOwner.Ready && nextPeer.Failed, "Roster failure");
var timeout = Client(11, 100);
timeout.Poll(0, false, false);
timeout.Poll(90001, false, false);
Check(timeout.Failed, "Infinite load");
ownerPresent = false;
peer.Poll(2000, true, false);
Check(peer.Failed && !peer.Ready, "Host migration");
Console.WriteLine("Passed roster readiness, verdict ordering, rematch and failure checks.");

var soloRoomTeams = RoomTeams.Parse("100;1");
var soloRoom = new CustomRoom(12, 100, "Host", true, RoomMode.Arena, 2, soloRoomTeams,
    [new(100, "Host", 0, true), new(1, "Bot 1", 1, false)], []);
Check(soloRoom.Missing() == null, "One human plus a bot could not start");
Check((soloRoom with { Away = ["guest"] }).Missing() != null, "Ignored missing human");
Vector3 anchor = new(823, 97, -340);
Vector3 shift = new(256, 0, -512);
for (int count = 1; count <= 5; count++)
{
    var landings = IslandBotSpawns.Select(anchor, count, [anchor], p => p.X > 844 ? null : ((short)96, (short)97));
    if (landings == null) throw new Exception("No landing on valid terrain");
    var absolute = IslandBotSpawns.Encode(landings.Select(p => p - shift));
    var restored = IslandBotSpawns.Decode(absolute, count);
    if (restored == null) throw new Exception("Lost spawns");
    for (int i = 0; i < count; i++)
    {
        Check(Vector3.Distance(landings[i], restored[i] + shift) < .001f, "Wrong map frame");
        Check(landings[i].X <= 844 && Vector3.Distance(anchor, landings[i]) >= 10, "Unsafe landing");
        for (int j = 0; j < i; j++)
            Check(Vector3.Distance(landings[i], landings[j]) >= 10, "Overlapping players");
    }
}
Check(IslandBotSpawns.Select(anchor, 2, [anchor], _ => ((short)60, (short)100)) == null, "Stacked floors");
Check(IslandBotSpawns.Decode("NaN,1,2", 1) == null && IslandBotSpawns.Decode("1,2,3;1,2,3", 2) == null,
    "Invalid peer spawn");
Console.WriteLine("Passed room admission, spawn spacing and map frame checks.");

Check(soloRoomTeams.ValidForStart(RoomMode.Arena, 2, 100), "Valid host with bot");
Check(!RoomTeams.Parse("100,1;1").ValidForStart(RoomMode.Arena, 3, 100), "Duplicate bot");
Check(!RoomTeams.Parse("100;5").ValidForStart(RoomMode.Arena, 2, 100), "Invalid bot sequence");
Check(RoomTeams.Parse("100;101").ValidForStart(RoomMode.Arena, 6, 100), "Human room with free seats");
Check(!RoomTeams.Parse("100;101").ValidForStart(RoomMode.Arena, 2, 102), "Absent owner");

ownerPresent = true;
var hostRound = Client(12, 100);
var peerRound = Client(12, 101);
peerRound.Poll(0, true, false);
hostRound.Poll(0, true, false);
hostRound.Poll(200, true, false);
peerRound.Poll(200, true, false);
Check(hostRound.Publish(-1, false), "Round one verdict");
hostRound.NextLife();
hostRound.Poll(300, true, false);
Check(!hostRound.Ready && hostRound.Life == 2, "Stale readiness after reset");
Check(peerRound.TryReceive(out side, out _) && side == -1, "Late draw");
peerRound.NextLife();
peerRound.Poll(400, true, false);
hostRound.Poll(600, true, false);
peerRound.Poll(800, true, false);
Check(hostRound.Ready && peerRound.Ready && peerRound.Life == 2, "Respawn sync");
Console.WriteLine("Passed Arena round replacement checks.");

var straight = PlayerInputBuffer.Pad(-Vector2.UnitY, -Vector4.UnitZ, 0);
Check(straight.Rotation == default && straight.Stick == -Vector4.UnitZ, "Forward pad");
var lateral = PlayerInputBuffer.Pad(Vector2.UnitX, Vector4.UnitX * .5f, -MathF.PI / 2);
Check(lateral.Rotation == default && lateral.Stick.Z == -.5f, "Aligned lateral travel");
var wrapped = PlayerInputBuffer.Pad(Vector2.UnitY, default, MathF.PI - .02f);
Check(MathF.Abs(wrapped.Rotation.Y - .02f) < .0001f && wrapped.Stick == default, "Turn across yaw seam");
var turn = PlayerInputBuffer.Turn(Vector2.UnitX, Vector2.UnitY, 16);
Check(turn.X > .99f && turn.Y > 0 && turn.Y < .11f, "Bounded turn");
Check(PlayerInputBuffer.Turn(turn, Vector2.Zero, 16) == default, "Neutral direction");
Check(PlayerInputBuffer.Turn(turn, -Vector2.UnitX, 300) == -Vector2.UnitX, "Stale turn");
var approach = new BotController(1, 0);
var advance = approach.Step(1, self, [rival with { Position = Vector3.UnitZ * 36 }]);
Check(advance.Move == Vector2.UnitY, "Crossing the Arena");
Check(approach.Step(102, self with { StaminaFraction = .4f }, [rival]).Held == PlayerButtons.Attack,
    "Attack after approaching");
var freshRound = new BotController(5, 1);
Check(freshRound.Step(0, self with { NextWaypoint = Vector3.UnitZ * 16 }, []).Move == Vector2.UnitY,
    "Leave spawn while waiting for opponent snapshot");
Check(freshRound.Step(20, self, [ally]).Target == ally.Id, "Acquire enemy during second round");
Console.WriteLine("Passed local controller approach and turning checks.");

var archer = new BotController(3, 0);
var shot = rival with { Position = Vector3.UnitZ * 15 };
Check(archer.Step(0, self, [rival]).Move.Y < 0, "Ironeye opens distance");
Check(archer.Step(100, self, [shot]).Move == default, "Stop to aim");
archer.Step(300, self, [shot]);
Check(archer.Step(500, self, [shot]).Pressed == PlayerButtons.Attack, "Bow shot");
for (int tick = 600; tick < 1300; tick += 100)
    archer.Step(tick, self, [shot]);
Check(archer.Step(1300, self, [shot]).Move.X != 0, "Reposition after shot");
Check(new BotController(5, 0).Step(0, self with { RightWeapon = 41750002 }, [rival]).Move.Y < 0,
    "Bow overrides frontline class");
var closing = rival with { Position = Vector3.UnitZ * 7 };
Check(new BotController(2, 0).Step(0, self, [closing]).Move == Vector2.UnitY, "Guardian closes directly");
var duchess = new BotController(4, 0);
Check(duchess.Step(0, self, [closing]).Move.X != 0, "Flank");
duchess.Step(100, self, [rival]);
for (int tick = 200; tick < 800; tick += 100)
    duchess.Step(tick, self, [rival]);
Check(duchess.Step(800, self, [rival]).Move.Y < 0, "Duchess breaks away");
var tank = new BotController(2, 0);
for (int tick = 0; tick < 700; tick += 100)
    tank.Step(tick, self, [rival]);
Check(tank.Step(700, self, [rival]).Pressed == PlayerButtons.WeaponArt &&
    PlayerInputBuffer.Actions(PlayerButtons.WeaponArt) == 8, "Use weapon art on followup");
Check(new BotController(5, 0).Step(0, self with { FieldEnemy = Vector3.UnitX }, []).Pressed == PlayerButtons.Attack,
    "Attack field boss without a player target");
Check(sender.Publish(1, 1, attack with { Tick = 5, Held = PlayerButtons.WeaponArt }, 910) &&
    sender.Drain(911).Single()[19] == 128, "Weapon art transport");
Console.WriteLine("Passed bot spacing, field targeting and weapon art checks.");

var empty = new BotController(1, 0);
empty.Step(0, wounded, [rival]);
var noCharge = empty.Step(110, wounded with { HasFlask = false }, [shot]);
Check(!noCharge.Held.HasFlag(PlayerButtons.Heal) && noCharge.Move.Y > 0, "Empty during retreat");
using (var gridReader = new BinaryReader(typeof(Program).Assembly.GetManifestResourceStream("island.navgrid")!))
{
    Check(gridReader.ReadUInt32() == 0x474E434E && gridReader.ReadInt32() == 1, "Island grid header");
    float size = gridReader.ReadSingle(), ox = gridReader.ReadSingle(), oz = gridReader.ReadSingle();
    int width = gridReader.ReadInt32(), height = gridReader.ReadInt32();
    Vector3 frame = new(-512, 0, -256);
    Vector3 flight = new(218, 300, -474);
    (short Low, short High)? CellAt(Vector3 p)
    {
        int x = (int)MathF.Floor((p.X - frame.X - ox) / size);
        int z = (int)MathF.Floor((p.Z - frame.Z - oz) / size);
        if ((uint)x >= width || (uint)z >= height) return null;
        gridReader.BaseStream.Position = 28 + 4 * (z * width + x);
        short low = gridReader.ReadInt16(), high = gridReader.ReadInt16();
        return low == short.MinValue ? null : (low, high);
    }
    var formation = IslandBotSpawns.Formation(flight, 5);
    Check(formation.All(p => p.Y == flight.Y && Vector3.Distance(p, flight) > 10) &&
        IslandBotSpawns.Decode(IslandBotSpawns.Encode(formation.Select(p => p - frame)), 5) != null,
        "Independent airborne formation");
    var points = IslandBotSpawns.Landings(flight + new Vector3(-160, 0, 160), 5, [], CellAt, size);
    Check(points?.Length == 5 && points.All(p => CellAt(p) is { } c && p.Y == c.High + .8f),
        "Five terrain landings during Duo hawk drop");
    Check(IslandBotSpawns.Decode(IslandBotSpawns.Encode(points!.Select(p => p - frame)), 5) != null,
        "Duo guest landing payload");
    Check(IslandBotSpawns.Landings(flight, 5, [flight], _ => null, size) == null, "No invalid fallback");
}
var ride = new Nightclash.GameApi.Services.HawkRideService.BotRide();
ride.Request(10);
Check(ride.Answer(377, 0, 20) == 1 && ride.Answer(377, 0, 21) == 0, "One hawk request");
Check(ride.Answer(339, 0, 30) == 1 && ride.Answer(384, 2400, 500) == 1999, "Enter flight loop");
ride.Update(5000, true);
Check(ride.Answer(377, 0, 5010) == 2, "Native hawk release");
ride.Update(8001, true);
Check(!ride.Active && ride.Answer(377, 0, 8002) == 0, "Release ends");
var rider = new BotController(1, 0);
var steering = rider.Step(0, wounded with { Flight = new(Vector2.UnitX, false) }, [rival]);
Check(steering.Move == Vector2.UnitX && steering.Held == 0 && steering.Target == 0, "Steer without fighting");
var leaving = rider.Step(1100, wounded with { Flight = new(default, true) }, [rival]);
Check(leaving.Held == PlayerButtons.Dismount && leaving.Move == default, "Exit hawk");
var flightGuest = new BotInputs(12, 3, 100, 101, roster);
Check(flightGuest.Bind(1, 1) && sender.Publish(1, 1, leaving, 1200) &&
    flightGuest.Receive(100, sender.Drain(1201).Single(), 80) &&
    flightGuest.TryRead(1, 1, 81, out var guestExit) && guestExit.Pressed == PlayerButtons.Dismount,
    "Hawk exit transport");
Check(rider.Step(1200, self, [rival]).Held == PlayerButtons.Attack, "Fight after landing");
Console.WriteLine("Passed empty flask and Battle Royale drop checks.");
var duoTeams = RoomTeams.Parse("100,3;1,4;2,5");
Check(RoomBot.CombatTeam(duoTeams, 100, 3, false) == TeamType.Coop, "Duo bot ally");
foreach (ulong bot in new ulong[] { 1, 2, 4, 5 })
    Check(RoomBot.CombatTeam(duoTeams, 100, bot, false) == TeamType.Indiscriminate, "Duo bot rival");
Check(RoomBot.CombatTeam(duoTeams, 100, 1, true) == TeamType.Enemy, "Arena bot rival");
Check(RoomBot.CombatTeam(duoTeams, 0, 1, false) == null &&
    RoomBot.CombatTeam(duoTeams, 100, 100, false) == null, "Never assign an unknown or human slot");
Console.WriteLine("Passed bot combat team checks.");
