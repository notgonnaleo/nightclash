using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Nightclash.GameApi.Game;
using Nightclash.GameApi.Models;

namespace Nightclash.GameApi.Repositories;

/// <summary>
/// The game's own AI Nightfarers (MEMORY_MAP §15, §18, §42). The game was made for up to two of them as teammates of a player
/// alone, and never uses them. Its AI plays a whole Nightfarer: attacks, skill, ultimate, items, dodges. We create them without
/// the game's bot manager, so there can be more than two and each one where we want.
/// Its script (030000_logic) does one of two things: it follows an order to walk to a place and ignores everything else, or it
/// follows "the host player" and fights the enemies near it. Here the mod gives the order and says who that player is.
/// A bot of CreateBot only exists on the game that created it. For CreateSharedBot every game of the session creates its own copy in the
/// same place, one game plays it, and the games keep its position and HP the same.
/// </summary>
public static unsafe class BotRepository
{
    private const int BotPlaces = 20; // the places of the list after these are the players' companions (CompanionRepository)

    /// <summary>
    /// The bots with an opponent, read on the game thread by the hook: no lock, nothing allocated.
    /// </summary>
    private const int MaxOpponents = 20;
    private static readonly nint[] opponentAis = new nint[MaxOpponents];
    private static readonly ulong[] opponentHandles = new ulong[MaxOpponents];
    private static delegate* unmanaged<nint, byte> isInParty;

    /// <summary>
    /// The bots with these Handles that are in the game, each with who it is. A bot is only in the game once its body is loaded: the
    /// game itself touches none before that. Their slots come after the players' (Player.FirstBotSlot).
    /// </summary>
    public static List<Player> GetBots(Dictionary<ulong, BotIdentity> identities)
    {
        var bots = new List<Player>();
        if (identities.Count == 0)
        {
            return bots;
        }

        nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
        if (worldCharacterManager == 0)
        {
            return bots;
        }

        nint localPlayer = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.LocalPlayer);
        uint capacity = GameMemory.Read<uint>(worldCharacterManager + Offsets.WorldCharacterManager.CompanionListCapacity);
        nint entries = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.CompanionListEntries);
        if (localPlayer == 0 || entries == 0 || capacity < BotPlaces)
        {
            return bots;
        }

        Vector3 gridOrigin = GameMemory.Read<Vector3>(localPlayer + Offsets.Character.GridOrigin);
        for (int place = 0; place < BotPlaces; place++)
        {
            try
            {
                nint address = GameMemory.Read<nint>(entries + place * Offsets.WorldCharacterManager.PlayerListEntrySize);
                if (address == 0)
                {
                    continue;
                }

                ulong handle = GameMemory.Read<ulong>(address + Offsets.Character.Handle);
                bool hasBody = (GameMemory.Read<byte>(address + Offsets.Character.LoadState) & Offsets.Character.BodyLoadedBit) != 0;
                if (hasBody && identities.TryGetValue(handle, out BotIdentity? identity))
                {
                    bots.Add(PlayerRepository.GetPlayer(Player.FirstBotSlot + place, address, gridOrigin, identity));
                }
            }
            catch (InvalidOperationException)
            {
                // Still loading, or it left the game while we were reading it.
            }
        }
        return bots;
    }

    /// <summary>
    /// GAME THREAD. Creates a bot, on the team of the players in an expedition. `character` is a row of CharaInitParam: the
    /// Nightfarer with its weapons and level; not the Revenant, whose family the game makes in a step of its own. The bot loads over
    /// the next seconds and is in GetBots then. Returns its Handle, or null when there is no world, no free place, or the game build
    /// does not match (nothing is called).
    /// </summary>
    public static ulong? CreateBot(int character, Vector3 position, float facingDegrees)
    {
        return CreateBot(character, position, facingDegrees, null);
    }

    /// <summary>
    /// GAME THREAD. Creates a bot that is the same character on every game of the session: each game calls this with the same place, and
    /// the game that plays it says so. The place is among the companions of the player whose game plays the bot, the only ones whose HP
    /// the games keep the same. Null as in CreateBot, and when the place is taken.
    /// `bornAt`: where the game that plays the bot created it (UpdateBirthplace).
    /// </summary>
    public static ulong? CreateSharedBot(int character, Vector3 position, float facingDegrees, SharedBotPlace place, Vector3 bornAt)
    {
        ulong? handle = CreateBot(character, position, facingDegrees, place);
        nint address = handle == null ? 0 : GetListedAddress(handle.Value);
        if (address != 0 && !place.IsPlayedHere)
        {
            WriteBirthplace(address, bornAt);
        }
        return handle;
    }

    /// <summary>
    /// GAME THREAD. Tells the game where a bot that another game plays was created there, in the same meters as Player.Position. The games
    /// send each other how far a bot is from its birthplace: with another one here it would stand somewhere else than in the other game.
    /// False when the bot is no longer in the game.
    /// </summary>
    public static bool UpdateBirthplace(Player bot, Vector3 bornAt)
    {
        if (GetBotAddress(bot.Handle) != bot.Address)
        {
            return false;
        }
        WriteBirthplace(bot.Address, bornAt);
        return true;
    }

    private static void WriteBirthplace(nint address, Vector3 bornAt)
    {
        nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
        nint localPlayer = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.LocalPlayer);
        if (localPlayer != 0)
        {
            Vector3 gridOrigin = GameMemory.Read<Vector3>(localPlayer + Offsets.Character.GridOrigin);
            GameMemory.Write(address + Offsets.Character.Birthplace, bornAt + gridOrigin);
        }
    }

    private static ulong? CreateBot(int character, Vector3 position, float facingDegrees, SharedBotPlace? place)
    {
        const int BotParam = 600040000; // the row of NpcParam and NpcThinkParam the game made for its bots
        const string ModelName = "c0000"; // every Nightfarer's
        const int Scales = 8;

        nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
        if (worldCharacterManager == 0 || !HasKnownGameFunctions())
        {
            return null;
        }

        nint localPlayer = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.LocalPlayer);
        if (localPlayer == 0)
        {
            return null;
        }

        Vector3 gridOrigin = GameMemory.Read<Vector3>(localPlayer + Offsets.Character.GridOrigin);

        // The game reads the vectors with instructions that need an address that is a multiple of 16.
        byte* memory = stackalloc byte[Offsets.CharacterRequest.Size + 16];
        new Span<byte>(memory, Offsets.CharacterRequest.Size + 16).Clear();
        byte* request = (byte*)(((nint)memory + 15) & ~(nint)15);

        *(Vector4*)(request + Offsets.CharacterRequest.Position) = new Vector4(position + gridOrigin, 1f);
        *(float*)(request + Offsets.CharacterRequest.Facing) = facingDegrees * MathF.PI / 180f;
        for (int index = 0; index < Scales; index++)
        {
            *(float*)(request + Offsets.CharacterRequest.Scales + index * sizeof(float)) = 1f;
        }
        *(int*)(request + Offsets.CharacterRequest.NpcParam) = BotParam;
        *(int*)(request + Offsets.CharacterRequest.NpcThink) = BotParam;
        *(int*)(request + Offsets.CharacterRequest.CharaInit) = character;

        nint bot;
        fixed (char* modelName = ModelName)
        {
            *(char**)(request + Offsets.CharacterRequest.ModelName) = modelName;
            nint list = worldCharacterManager + Offsets.WorldCharacterManager.BotList;
            if (place == null)
            {
                var createCharacter = (delegate* unmanaged<nint, byte*, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.CreateCharacter);
                bot = createCharacter(list, request);
            }
            else
            {
                var createCompanion = (delegate* unmanaged<nint, byte*, byte, int, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.CreateCompanion);
                bot = createCompanion(list, request, place.PlayerNumber, place.Slot);
            }
        }
        if (bot == 0)
        {
            return null;
        }

        *(byte*)(bot + Offsets.Character.CreatedByBotManager) |= Offsets.Character.BotManagerBit; // as the game does with its own

        // The game takes the body of a character far from the local player away. A bot plays its match wherever that player is. Where
        // the ground itself is not loaded it still loses its body.
        const float KeptWithin = 1000f;
        *(float*)(bot + Offsets.Character.LoadsWithin) = KeptWithin * KeptWithin;
        *(float*)(bot + Offsets.Character.UnloadsBeyond) = KeptWithin * KeptWithin;

        // In a session the game loads no body for a character that nobody plays. Offline it does this step by itself.
        nint owners = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.CharacterOwners);
        if (owners != 0 && (place == null || place.IsPlayedHere))
        {
            const byte PlayedByThisGame = 1;
            var registerOwner = (delegate* unmanaged<nint, nint, byte, void>)(GameMemory.ExeBase + Offsets.GameFunctions.RegisterOwner);
            registerOwner(owners, bot + Offsets.Character.SessionId, PlayedByThisGame);
        }
        if (owners != 0 && place != null && place.IsPlayedHere)
        {
            const uint HighestPriority = 0xFFF; // what the game uses for the companions it creates in a match
            var claimCharacter = (delegate* unmanaged<nint, nint, uint, void>)(GameMemory.ExeBase + Offsets.GameFunctions.ClaimCharacter);
            claimCharacter(owners, bot + Offsets.Character.SessionId, HighestPriority);
        }
        if (place != null && !place.IsPlayedHere)
        {
            // The games of a session keep handing characters to each other. This one never asks for the bot, as with a player's companions.
            *(byte*)(bot + Offsets.Character.ClaimMarks) &= unchecked((byte)~Offsets.Character.MayClaimBit);
            *(byte*)(bot + Offsets.Character.CompanionMarks) |= Offsets.Character.CompanionBit;
        }

        return GameMemory.Read<ulong>(bot + Offsets.Character.Handle);
    }

    /// <summary>
    /// The bot CreateSharedBot made in this place, or null while its body is not loaded.
    /// </summary>
    public static Player? GetSharedBot(SharedBotPlace place, BotIdentity identity)
    {
        try
        {
            nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
            nint localPlayer = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.LocalPlayer);
            nint entries = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.CompanionListEntries);
            nint address = GameMemory.Read<nint>(entries + place.ListIndex * Offsets.WorldCharacterManager.PlayerListEntrySize);
            if (localPlayer == 0 || address == 0 || (GameMemory.Read<byte>(address + Offsets.Character.LoadState) & Offsets.Character.BodyLoadedBit) == 0)
            {
                return null;
            }

            Vector3 gridOrigin = GameMemory.Read<Vector3>(localPlayer + Offsets.Character.GridOrigin);
            return PlayerRepository.GetPlayer(Player.FirstBotSlot + place.ListIndex, address, gridOrigin, identity);
        }
        catch (InvalidOperationException)
        {
            return null; // still loading, or it left the game while we were reading it
        }
    }

    /// <summary>
    /// GAME THREAD. This game plays the bot again. For one that must be played here and is not: the games settle the owners every few
    /// seconds, and until the first time after its creation nobody plays it, so it stands still. False when it is no longer in the game.
    /// </summary>
    public static bool UpdateOwnerToThisGame(Player bot)
    {
        if (!HasKnownGameFunctions() || GetBotAddress(bot.Handle) != bot.Address)
        {
            return false;
        }

        nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
        nint owners = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.CharacterOwners);
        if (owners == 0)
        {
            return false;
        }

        const byte PlayedByThisGame = 1;
        var registerOwner = (delegate* unmanaged<nint, nint, byte, void>)(GameMemory.ExeBase + Offsets.GameFunctions.RegisterOwner);
        registerOwner(owners, bot.Address + Offsets.Character.SessionId, PlayedByThisGame);
        return true;
    }

    /// <summary>
    /// Whether this game plays the bot in this place now. False also when it cannot be read.
    /// </summary>
    public static bool IsPlayedHere(SharedBotPlace place)
    {
        try
        {
            return GetOwnerFlags(place) is uint flags && (flags & Offsets.CharacterOwnerGroup.PlayedHereBit) != 0;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// The bits of Offsets.CharacterOwnerGroup of the bot in this place, null when it is not in the table of the owners.
    /// </summary>
    private static uint? GetOwnerFlags(SharedBotPlace place)
    {
        nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
        nint entries = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.CompanionListEntries);
        nint address = GameMemory.Read<nint>(entries + place.ListIndex * Offsets.WorldCharacterManager.PlayerListEntrySize);
        nint owners = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.CharacterOwners);
        if (address == 0 || owners == 0)
        {
            return null;
        }

        // The upper half of the id: the number of the list from bit 11 up, the place in it below.
        int list = (int)(GameMemory.Read<ulong>(address + Offsets.Character.SessionId) >> 43) & 0x7F;
        if (list >= GameMemory.Read<int>(owners + Offsets.CharacterOwnerTable.GroupCount))
        {
            return null;
        }

        nint group = GameMemory.Read<nint>(owners + Offsets.CharacterOwnerTable.Groups + list * sizeof(long));
        if (group == 0 || place.ListIndex >= GameMemory.Read<int>(group + Offsets.CharacterOwnerGroup.CharacterCount))
        {
            return null;
        }
        return GameMemory.Read<uint>(GameMemory.Read<nint>(group + Offsets.CharacterOwnerGroup.Flags) + place.ListIndex * sizeof(uint));
    }

    /// <summary>
    /// Which game plays the bot in this place, as this game sees it, for the log.
    /// </summary>
    public static string GetOwnerState(SharedBotPlace place)
    {
        try
        {
            nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
            nint entries = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.CompanionListEntries);
            nint address = GameMemory.Read<nint>(entries + place.ListIndex * Offsets.WorldCharacterManager.PlayerListEntrySize);
            uint? flags = GetOwnerFlags(place);
            if (address == 0 || flags == null)
            {
                return address == 0 ? "no character" : "not in the owners";
            }

            bool isKnown = (flags.Value & Offsets.CharacterOwnerGroup.KnownBit) != 0;
            bool isPlayedHere = (flags.Value & Offsets.CharacterOwnerGroup.PlayedHereBit) != 0;
            return $"known {isKnown}, played here {isPlayedHere}, AI {(GetAiAddress(address) != 0 ? "yes" : "no")}";
        }
        catch (InvalidOperationException)
        {
            return "unreadable";
        }
    }

    /// <summary>
    /// GAME THREAD. The bot appears the way the game lets a summoned player or its own bots appear. For a bot whose body just loaded.
    /// False when it is no longer in the game or the game build does not match.
    /// </summary>
    public static bool PlayArrival(Player bot)
    {
        const int SummonAnimation = 63000;

        if (!HasKnownGameFunctions() || GetBotAddress(bot.Handle) != bot.Address)
        {
            return false;
        }

        nint modules = GameMemory.Read<nint>(bot.Address + Offsets.Character.Modules);
        nint eventModule = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Event);
        if (eventModule == 0)
        {
            return false;
        }

        int animation = SummonAnimation;
        ((delegate* unmanaged<nint, int*, void>)(GameMemory.ExeBase + Offsets.GameFunctions.PlayAnimation))(eventModule, &animation);
        return true;
    }

    /// <summary>
    /// What decides whether the game loads, draws and moves a bot, for the log. Also for a bot that is not in GetBots yet.
    /// </summary>
    public static string GetDrawState(ulong handle)
    {
        const int FlagCount = 12;
        const int OpacityCount = 6;

        try
        {
            nint address = GetListedAddress(handle);
            if (address == 0)
            {
                return "gone";
            }

            var flags = new byte[FlagCount];
            for (int index = 0; index < FlagCount; index++)
            {
                flags[index] = GameMemory.Read<byte>(address + Offsets.Character.Flags + index);
            }
            var opacities = new string[OpacityCount];
            for (int index = 0; index < OpacityCount; index++)
            {
                float opacity = GameMemory.Read<float>(address + Offsets.Character.Opacities + index * sizeof(float));
                opacities[index] = opacity.ToString("F2", CultureInfo.InvariantCulture);
            }
            int updateRate = GameMemory.Read<int>(address + Offsets.Character.UpdateRate);
            uint loadReasons = GameMemory.Read<uint>(address + Offsets.Character.LoadReasons);
            ulong sessionId = GameMemory.Read<ulong>(address + Offsets.Character.SessionId);
            nint entry = GameMemory.Read<nint>(address + Offsets.Character.ListEntry);
            byte loadStep = GameMemory.Read<byte>(entry + Offsets.CharacterListEntry.LoadStep);
            byte wantedStep = GameMemory.Read<byte>(entry + Offsets.CharacterListEntry.WantedStep);
            return $"load step {loadStep} of {wantedStep}, reasons {loadReasons:X}, id {sessionId:X}, flags {Convert.ToHexString(flags)}, opacity {string.Join(" ", opacities)}, update {updateRate}";
        }
        catch (InvalidOperationException)
        {
            return "gone";
        }
    }

    /// <summary>
    /// The game still has this bot in its list, with or without a body. One without a body keeps its place until RemoveBot.
    /// </summary>
    public static bool IsBotListed(ulong handle)
    {
        try
        {
            return GetListedAddress(handle) != 0;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// How many places for bots are taken, and how many of the records every computer-played Nightfarer needs, for the log when the game
    /// creates no bot.
    /// </summary>
    public static string GetTakenPlaces()
    {
        try
        {
            nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
            nint entries = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.CompanionListEntries);
            int places = 0;
            for (int place = 0; place < BotPlaces; place++)
            {
                if (GameMemory.Read<nint>(entries + place * Offsets.WorldCharacterManager.PlayerListEntrySize) != 0)
                {
                    places++;
                }
            }

            nint gameDataManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.GameDataMan);
            nint npcRecords = GameMemory.Read<nint>(gameDataManager + Offsets.GameDataMan.NpcPlayerRecords);
            int records = 0;
            for (int index = 0; index < Offsets.GameDataMan.NpcPlayerRecordCount; index++)
            {
                if (GameMemory.Read<nint>(npcRecords + index * sizeof(long)) != 0)
                {
                    records++;
                }
            }
            return $"{places} of {BotPlaces} places and {records} of {Offsets.GameDataMan.NpcPlayerRecordCount} records taken";
        }
        catch (InvalidOperationException)
        {
            return "places unknown";
        }
    }

    /// <summary>
    /// Where the bot with this Handle is in the game's list of bots and companions, 0 when it is not in it. Only reads memory: from any
    /// thread.
    /// </summary>
    private static nint GetListedAddress(ulong handle)
    {
        nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
        nint entries = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.CompanionListEntries);
        uint capacity = GameMemory.Read<uint>(worldCharacterManager + Offsets.WorldCharacterManager.CompanionListCapacity);
        for (int place = 0; place < capacity; place++)
        {
            nint character = GameMemory.Read<nint>(entries + place * Offsets.WorldCharacterManager.PlayerListEntrySize);
            if (character != 0 && GameMemory.Read<ulong>(character + Offsets.Character.Handle) == handle)
            {
                return character;
            }
        }
        return 0;
    }

    /// <summary>
    /// GAME THREAD. Takes the bot with this Handle out of the game at once, also one that never finished loading. False when it is no
    /// longer there or the game build does not match.
    /// </summary>
    public static bool RemoveBot(ulong handle)
    {
        nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
        if (worldCharacterManager == 0 || !HasKnownGameFunctions())
        {
            return false;
        }

        nint address = GetBotAddress(handle);
        if (address == 0)
        {
            return false;
        }

        nint ai = GetAiAddress(address);
        int index = ai != 0 ? Array.IndexOf(opponentAis, ai) : -1;
        if (index >= 0)
        {
            Volatile.Write(ref opponentAis[index], 0);
        }
        ((delegate* unmanaged<nint, nint, void>)(GameMemory.ExeBase + Offsets.GameFunctions.DestroyCharacter))(worldCharacterManager, address);
        return true;
    }

    /// <summary>
    /// GAME THREAD. Puts a bot at a position at once, in the same meters as Player.Position. False when it is no longer in the game.
    /// </summary>
    public static bool UpdatePosition(Player bot, Vector3 position)
    {
        if (GetBotAddress(bot.Handle) != bot.Address)
        {
            return false;
        }

        nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
        nint localPlayer = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.LocalPlayer);
        nint physicsModule = PlayerRepository.GetPhysicsModuleAddress(bot);
        if (localPlayer == 0 || physicsModule == 0)
        {
            return false;
        }

        // Every position counts from the origin of this game's own player, a bot's too (see GetBots).
        Vector3 gridOrigin = GameMemory.Read<Vector3>(localPlayer + Offsets.Character.GridOrigin);
        GameMemory.Write(physicsModule + Offsets.CharacterPhysicsModule.Position, position + gridOrigin);
        return true;
    }

    /// <summary>
    /// GAME THREAD. Sends a bot to a place, by the game's own paths. It fights nobody on the way and waits there, until the
    /// destination is null again. False when the bot is no longer in the game or its AI is still loading.
    /// </summary>
    public static bool UpdateDestination(Player bot, Vector3? destination)
    {
        const float NoOrder = 0f;
        const float GoToDestination = 10f;
        const uint FirstOrderChanged = 1;

        nint ai = GetAiAddress(bot);
        if (ai == 0)
        {
            return false;
        }

        float order = NoOrder;
        if (destination != null)
        {
            nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
            nint localPlayer = GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.LocalPlayer);
            if (localPlayer == 0)
            {
                return false;
            }

            Vector3 gridOrigin = GameMemory.Read<Vector3>(localPlayer + Offsets.Character.GridOrigin);
            GameMemory.Write(ai + Offsets.Ai.Destination, new Vector4(destination.Value + gridOrigin, 1f));
            order = GoToDestination;
        }

        if (GameMemory.Read<float>(ai + Offsets.Ai.Order) != order)
        {
            GameMemory.Write(ai + Offsets.Ai.Order, order);
            uint changed = GameMemory.Read<uint>(ai + Offsets.Ai.OrderChanged);
            GameMemory.Write(ai + Offsets.Ai.OrderChanged, changed | FirstOrderChanged);
        }
        return true;
    }

    /// <summary>
    /// GAME THREAD. Who a bot without a destination goes after, by Handle; null = this game's own player, the game's default. The bot
    /// comes close to them from any distance and attacks when they are an enemy of its team. False when the bot is no longer in the
    /// game, its AI is still loading, or the hook is not installed.
    /// </summary>
    public static bool UpdateOpponent(Player bot, ulong? opponent)
    {
        nint ai = GetAiAddress(bot);
        if (ai == 0 || isInParty == null)
        {
            return false;
        }

        int index = Array.IndexOf(opponentAis, ai);
        if (opponent == null)
        {
            if (index >= 0)
            {
                Volatile.Write(ref opponentAis[index], 0);
            }
            return true;
        }

        if (index < 0)
        {
            index = Array.IndexOf(opponentAis, 0);
        }
        if (index < 0)
        {
            return false;
        }

        Volatile.Write(ref opponentHandles[index], opponent.Value);
        Volatile.Write(ref opponentAis[index], ai);
        return true;
    }

    /// <summary>
    /// Forgets every opponent. For when the world is loaded again: the bots are gone and their memory is used for something else.
    /// </summary>
    public static void ClearOpponents()
    {
        for (int index = 0; index < MaxOpponents; index++)
        {
            Volatile.Write(ref opponentAis[index], 0);
        }
    }

    /// <summary>
    /// Lets UpdateOpponent choose who each bot goes after. Without it they all follow this game's own player. Throws when the game's
    /// code is not the one of game 1.03.3.
    /// </summary>
    public static void InstallOpponentHook()
    {
        byte[] passAi = [0x48, 0x89, 0xDA]; // mov rdx, rbx: the AI that asks becomes the hook's second argument

        nint callee = GameMemory.ExeBase + Offsets.GameFunctions.IsInParty;
        CallSitePatcher.Redirect(GameMemory.ExeBase + Offsets.CallSites.AiHostPlayer, callee, (nint)(delegate* unmanaged<nint, nint, byte>)&OnHostPlayerAsked, passAi);
        isInParty = (delegate* unmanaged<nint, byte>)callee;
    }

    /// <summary>
    /// GAME THREAD, when the AI of any character asks who "the host player" is. For a bot with an opponent: writes the opponent where
    /// the game just wrote this game's own player, and answers "no party" so that the game uses it. The game's own answer for the rest.
    /// </summary>
    [UnmanagedCallersOnly]
    private static byte OnHostPlayerAsked(nint party, nint ai)
    {
        for (int index = 0; index < MaxOpponents; index++)
        {
            if (Volatile.Read(ref opponentAis[index]) != ai)
            {
                continue;
            }

            nint opponent = FindCharacter(Volatile.Read(ref opponentHandles[index]));
            if (opponent == 0)
            {
                break;
            }

            *(nint*)(GameMemory.ExeBase + Offsets.Executable.AiHostTarget) = *(nint*)(opponent + Offsets.Character.ListEntry);
            return 0;
        }
        return ((delegate* unmanaged<nint, byte>)(GameMemory.ExeBase + Offsets.GameFunctions.IsInParty))(party);
    }

    /// <summary>
    /// GAME THREAD. The character with this Handle, player, bot or enemy, or 0 when it is no longer in the game.
    /// </summary>
    private static nint FindCharacter(ulong handle)
    {
        nint worldCharacterManager = *(nint*)(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
        if (worldCharacterManager == 0)
        {
            return 0;
        }

        var findCharacterByHandle = (delegate* unmanaged<nint, ulong*, nint>)(GameMemory.ExeBase + Offsets.GameFunctions.FindCharacterByHandle);
        return findCharacterByHandle(worldCharacterManager, &handle);
    }

    /// <summary>
    /// GAME THREAD. Where a bot is in memory now, or 0 when it is no longer in the game.
    /// </summary>
    private static nint GetBotAddress(ulong handle)
    {
        nint address = FindCharacter(handle);
        if (address == 0 || GameMemory.Read<nint>(address) != GameMemory.ExeBase + Offsets.Executable.PlayerClassTable)
        {
            return 0;
        }
        return address;
    }

    /// <summary>
    /// GAME THREAD. The AI that plays a bot, or 0 when the bot is no longer in the game, is still loading, or no AI plays it.
    /// </summary>
    private static nint GetAiAddress(Player bot)
    {
        nint address = GetBotAddress(bot.Handle);
        if (address == 0 || address != bot.Address)
        {
            return 0;
        }
        return GetAiAddress(address);
    }

    private static nint GetAiAddress(nint address)
    {
        nint controller = GameMemory.Read<nint>(address + Offsets.Player.Controller);
        if (controller == 0 || GameMemory.Read<nint>(controller) != GameMemory.ExeBase + Offsets.Executable.AiControllerClassTable)
        {
            return 0;
        }
        return GameMemory.Read<nint>(controller + Offsets.AiController.Ai);
    }

    /// <summary>
    /// True when the game functions called here are the ones of game 1.03.3: calling a wrong address crashes.
    /// </summary>
    private static bool HasKnownGameFunctions()
    {
        return PlayerRepository.HasExpectedBytes(Offsets.GameFunctions.CreateCharacter, [0x48, 0x89, 0x5C, 0x24, 0x08, 0x48, 0x89, 0x74, 0x24, 0x10, 0x55, 0x57, 0x41, 0x54, 0x41, 0x56])
            && PlayerRepository.HasExpectedBytes(Offsets.GameFunctions.DestroyCharacter, [0x48, 0x85, 0xD2, 0x0F, 0x84, 0x28, 0x02, 0x00, 0x00, 0x48, 0x89, 0x5C, 0x24, 0x08])
            && PlayerRepository.HasExpectedBytes(Offsets.GameFunctions.RegisterOwner, [0x48, 0x89, 0x5C, 0x24, 0x08, 0x48, 0x89, 0x74, 0x24, 0x10, 0x57, 0x48, 0x83, 0xEC, 0x30, 0x41, 0x0F, 0xB6, 0xF0])
            && PlayerRepository.HasExpectedBytes(Offsets.GameFunctions.CreateCompanion, [0x48, 0x89, 0x5C, 0x24, 0x10, 0x48, 0x89, 0x74, 0x24, 0x20, 0x55, 0x57, 0x41, 0x54, 0x41, 0x56])
            && PlayerRepository.HasExpectedBytes(Offsets.GameFunctions.ClaimCharacter, [0x48, 0x89, 0x5C, 0x24, 0x08, 0x48, 0x89, 0x74, 0x24, 0x10, 0x57, 0x48, 0x83, 0xEC, 0x30, 0x41, 0x8B, 0xD8])
            && PlayerRepository.HasExpectedBytes(Offsets.GameFunctions.PlayAnimation, [0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83, 0xEC, 0x20, 0x48, 0x8B, 0xFA, 0x48, 0x8B, 0xD9])
            && PlayerRepository.HasExpectedBytes(Offsets.GameFunctions.FindCharacterByHandle, [0x48, 0x89, 0x5C, 0x24, 0x18, 0x56, 0x48, 0x83, 0xEC, 0x20, 0x83, 0x3A, 0xFF]);
    }
}
