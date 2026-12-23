using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Nightclash.Mod.Services;

public static unsafe partial class SteamService
{
    [LibraryImport("steam_api64")]
    private static partial nint SteamAPI_SteamUser_v021();

    [LibraryImport("steam_api64")]
    private static partial ulong SteamAPI_ISteamUser_GetSteamID(nint user);

    public static ulong GetLocalInstanceSteamId()
    {
        try
        {
            nint user = SteamAPI_SteamUser_v021();

            if(user != 0)
                return SteamAPI_ISteamUser_GetSteamID(user);

            return 0;
        }
        catch(Exception)
        {
            // Means Steam might not be running in the process we are in.
            // This is very straight-forward, no other type of issue should happen here unless someone changes this code block.
            return 0;
        }
    }

    // Lobbies: what the matchmaking uses.
    // Steam lobbies through the flat API of the steam_api64.dll the game already loaded. We never start, pump or shut Steam
    // down: the game does (its own SteamAPI_RunCallbacks). Calls that answer later (search, create, join) return a call handle,
    // polled with TryGetResult. The lobbies the game itself enters (its multiplayer lobby, taken over by Seamless Co-op) are
    // seen through a LobbyEnter_t callback (EnteredLobbies).
    // Signatures and struct layouts: Steamworks SDK headers steam_api_flat.h / isteammatchmaking.h / isteamutils.h.

    public const uint NightreignAppId = 2622380;

    public const int LobbyTypeInvisible = 3; // found by a search, not shown to friends
    const int ComparisonEqual = 0;
    const int DistanceWorldwide = 3;

    // Callback ids and struct sizes (pack 8).
    const int LobbyEnterId = 504; // u64 lobby @0, u32 permissions @8, bool locked @12, u32 response @16 (1 = success)
    const int LobbyEnterSize = 24;
    const int LobbyMatchListId = 510; // u32 count @0
    const int LobbyCreatedId = 513; // i32 result @0 (1 = OK), u64 lobby @8
    const int GameJoinRequestedId = 337; // GameRichPresenceJoinRequested_t: u64 friend @0, char[256] connect text @8
    const int GameJoinRequestedSize = 264;
    const int ResultOk = 1;

    static nint matchmaking, utils, friends;

    /// <summary>
    /// Lobby ids the local game entered (any lobby: ours, the game's), oldest first. Filled on the game thread by Steam.
    /// </summary>
    public static readonly ConcurrentQueue<ulong> EnteredLobbies = new();

    /// <summary>
    /// The connect texts of the game invites the player accepted in Steam while the game runs (OpenInviteWindow, InviteToGame),
    /// oldest first. Filled on the game thread by Steam.
    /// </summary>
    public static readonly ConcurrentQueue<string> AcceptedInvites = new();

    /// <summary>
    /// Finds the Steam interfaces and starts the listeners. False when Steam is not there.
    /// </summary>
    public static bool Init()
    {
        if (matchmaking != 0)
            return true;
        matchmaking = SteamAPI_SteamMatchmaking_v009();
        utils = SteamAPI_SteamUtils_v010();
        friends = SteamAPI_SteamFriends_v017();
        if (matchmaking == 0 || utils == 0 || friends == 0)
        {
            matchmaking = 0;
            return false;
        }
        RegisterCallback(LobbyEnterId, "LobbyEnter_t", &OnLobbyEnter, &LobbyEnterSizeBytes);
        RegisterCallback(GameJoinRequestedId, "GameRichPresenceJoinRequested_t", &OnGameJoinRequested, &GameJoinRequestedSizeBytes);
        return true;
    }

    public static uint AppId => SteamAPI_ISteamUtils_GetAppID(utils);

    /// <summary>
    /// Steam's clock in seconds, the same for every player. 0 before Init.
    /// </summary>
    public static uint ServerTime => utils != 0 ? SteamAPI_ISteamUtils_GetServerRealTime(utils) : 0;

    public static bool OverlayEnabled => SteamAPI_ISteamUtils_IsOverlayEnabled(utils) != 0;

    /// <summary>
    /// Starts a search for lobbies whose data holds every (key, value) of `filters`, with at least `freeSlots` free.
    /// </summary>
    public static ulong RequestLobbyList(IEnumerable<(string Key, string Value)> filters, int freeSlots)
    {
        foreach ((string key, string value) in filters)
        {
            SteamAPI_ISteamMatchmaking_AddRequestLobbyListStringFilter(matchmaking, key, value, ComparisonEqual);
        }
        
        SteamAPI_ISteamMatchmaking_AddRequestLobbyListFilterSlotsAvailable(matchmaking, freeSlots);
        SteamAPI_ISteamMatchmaking_AddRequestLobbyListDistanceFilter(matchmaking, DistanceWorldwide);
        SteamAPI_ISteamMatchmaking_AddRequestLobbyListResultCountFilter(matchmaking, 50);
        return SteamAPI_ISteamMatchmaking_RequestLobbyList(matchmaking);
    }

    public static ulong CreateLobby(int type, int maxMembers) => SteamAPI_ISteamMatchmaking_CreateLobby(matchmaking, type, maxMembers);
    public static ulong JoinLobby(ulong lobby) => SteamAPI_ISteamMatchmaking_JoinLobby(matchmaking, lobby);
    /// <summary>
    /// How many players Steam lets into a lobby of ours. Who is inside stays.
    /// </summary>
    public static bool SetMemberLimit(ulong lobby, int players) => SteamAPI_ISteamMatchmaking_SetLobbyMemberLimit(matchmaking, lobby, players) != 0;
    public static void LeaveLobby(ulong lobby) => SteamAPI_ISteamMatchmaking_LeaveLobby(matchmaking, lobby);
    public static ulong GetLobbyByIndex(int index) => SteamAPI_ISteamMatchmaking_GetLobbyByIndex(matchmaking, index);
    public static ulong GetOwner(ulong lobby) => SteamAPI_ISteamMatchmaking_GetLobbyOwner(matchmaking, lobby);
    public static int GetMemberCount(ulong lobby) => SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(matchmaking, lobby);
    public static ulong GetMember(ulong lobby, int index) => SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex(matchmaking, lobby, index);
    public static bool SetData(ulong lobby, string key, string value) => SteamAPI_ISteamMatchmaking_SetLobbyData(matchmaking, lobby, key, value) != 0;
    public static void SetMemberData(ulong lobby, string key, string value) =>
        SteamAPI_ISteamMatchmaking_SetLobbyMemberData(matchmaking, lobby, key, value);

    public static string GetMemberData(ulong lobby, ulong member, string key) =>
        Marshal.PtrToStringUTF8(SteamAPI_ISteamMatchmaking_GetLobbyMemberData(matchmaking, lobby, member, key)) ?? "";

    public static bool SetJoinable(ulong lobby, bool joinable) => SteamAPI_ISteamMatchmaking_SetLobbyJoinable(matchmaking, lobby, (byte)(joinable ? 1 : 0)) != 0;
    public static bool Invite(ulong lobby, ulong user) => SteamAPI_ISteamMatchmaking_InviteUserToLobby(matchmaking, lobby, user) != 0;

    /// <summary>
    /// Opens Steam's own window to invite friends to this game. A friend who accepts gets `connectText` (AcceptedInvites), not a
    /// lobby: with a lobby invite the game itself would try to enter the lobby.
    /// </summary>
    public static void OpenInviteWindow(string connectText) => SteamAPI_ISteamFriends_ActivateGameOverlayInviteDialogConnectString(friends, connectText);

    /// <summary>
    /// The same invite to one friend, with no window. False when Steam did not send it (not a friend, text too long).
    /// </summary>
    public static bool InviteToGame(ulong friend, string connectText) => SteamAPI_ISteamFriends_InviteUserToGame(friends, friend, connectText) != 0;

    /// <summary>
    /// A player's Steam name, "" while Steam does not know it yet (it is asked for). Steam knows the friends and the members of our lobbies.
    /// </summary>
    public static string GetName(ulong user)
    {
        string name = Marshal.PtrToStringUTF8(SteamAPI_ISteamFriends_GetFriendPersonaName(friends, user)) ?? "";
        if (name is not ("" or "[unknown]"))
            return name;
        SteamAPI_ISteamFriends_RequestUserInformation(friends, user, 1);
        return "";
    }

    /// <summary>
    /// A lobby data value, "" when the key is not set (or the lobby is not known to this game).
    /// </summary>
    public static string GetData(ulong lobby, string key) =>
        Marshal.PtrToStringUTF8(SteamAPI_ISteamMatchmaking_GetLobbyData(matchmaking, lobby, key)) ?? "";

    public static List<ulong> GetMembers(ulong lobby)
    {
        int count = Math.Clamp(GetMemberCount(lobby), 0, 64);
        var members = new List<ulong>(count);
        for (int index = 0; index < count; index++)
            members.Add(GetMember(lobby, index));
        return members;
    }

    /// <summary>
    /// A finished search: how many lobbies it found (read them with GetLobbyByIndex). Null while it runs; -1 when it failed.
    /// </summary>
    public static int? TryGetLobbyListResult(ulong call)
    {
        int count;
        bool? ok = TryGetResult(call, &count, sizeof(int), LobbyMatchListId);
        return ok is null ? null : ok.Value ? count : -1;
    }

    /// <summary>
    /// A finished CreateLobby: the new lobby (0 = failed). Null while it runs.
    /// </summary>
    public static ulong? TryGetCreateResult(ulong call)
    {
        byte* result = stackalloc byte[16];
        bool? ok = TryGetResult(call, result, 16, LobbyCreatedId);
        return ok is null ? null : ok.Value && *(int*)result == ResultOk ? *(ulong*)(result + 8) : 0;
    }

    /// <summary>
    /// A finished JoinLobby: true when Steam let us in. Null while it runs.
    /// </summary>
    public static bool? TryGetJoinResult(ulong call)
    {
        byte* result = stackalloc byte[LobbyEnterSize];
        bool? ok = TryGetResult(call, result, LobbyEnterSize, LobbyEnterId);
        return ok is null ? null : ok.Value && *(uint*)(result + 16) == 1;
    }

    /// <summary>
    /// Null while the call runs; false when it failed; true with `size` bytes of the result struct in `buffer`.
    /// </summary>
    static bool? TryGetResult(ulong call, void* buffer, int size, int callbackId)
    {
        byte failed = 0;
        if (SteamAPI_ISteamUtils_IsAPICallCompleted(utils, call, &failed) == 0)
            return failed != 0 ? false : null;
        return SteamAPI_ISteamUtils_GetAPICallResult(utils, call, buffer, size, callbackId, &failed) != 0 && failed == 0;
    }

    // A listener: a hand-built CCallbackBase (steam_api_common.h): vtable pointer, u8 flags, i32 callback id.
    // Virtuals in declaration order: Run(void*), Run(void*, bool, SteamAPICall_t), GetCallbackSizeBytes(). Both Run slots hold the
    // same function, which reads only `this` and the struct pointer, so the order of the two overloads does not matter.
    // It lives as long as the game: its memory is never freed.
    static void RegisterCallback(int callbackId, string name, delegate* unmanaged<nint, nint, void> run, delegate* unmanaged<nint, int> size)
    {
        nint* vtable = (nint*)NativeMemory.AllocZeroed(3, (nuint)sizeof(nint));
        vtable[0] = (nint)run;
        vtable[1] = (nint)run;
        vtable[2] = (nint)size;

        nint callback = (nint)NativeMemory.AllocZeroed(32);
        *(nint*)callback = (nint)vtable;
        *(int*)(callback + 12) = callbackId;

        // On the game thread, where Steam's callbacks are pumped.
        GameThread.Enqueue(() =>
        {
            SteamAPI_RegisterCallback(callback, callbackId);
            bool registered = (*(byte*)(callback + 8) & 1) != 0; // k_ECallbackFlagsRegistered
            Log.Info($"[STEAM] {name} listener {(registered ? "registered" : "NOT registered")}");
        });
    }

    /// <summary>
    /// GAME THREAD, inside Steam's callback pump: copy the lobby id and return. Never throws.
    /// </summary>
    [UnmanagedCallersOnly]
    static void OnLobbyEnter(nint self, nint data)
    {
        if (data != 0)
            EnteredLobbies.Enqueue(*(ulong*)data);
    }

    [UnmanagedCallersOnly]
    static int LobbyEnterSizeBytes(nint self) => LobbyEnterSize;

    /// <summary>
    /// GAME THREAD, inside Steam's callback pump: copy the connect text and return. Never throws.
    /// </summary>
    [UnmanagedCallersOnly]
    static void OnGameJoinRequested(nint self, nint data)
    {
        if (data == 0)
            return;
        ReadOnlySpan<byte> text = new((byte*)data + 8, GameJoinRequestedSize - 8);
        int end = text.IndexOf((byte)0);
        AcceptedInvites.Enqueue(System.Text.Encoding.UTF8.GetString(end < 0 ? text : text[..end]));
    }

    [UnmanagedCallersOnly]
    static int GameJoinRequestedSizeBytes(nint self) => GameJoinRequestedSize;

    const string Dll = "steam_api64";

    [LibraryImport(Dll)] private static partial nint SteamAPI_SteamMatchmaking_v009();
    [LibraryImport(Dll)] private static partial nint SteamAPI_SteamUtils_v010();
    [LibraryImport(Dll)] private static partial nint SteamAPI_SteamFriends_v017();
    [LibraryImport(Dll)] private static partial void SteamAPI_RegisterCallback(nint callback, int callbackId);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)] private static partial void SteamAPI_ISteamMatchmaking_AddRequestLobbyListStringFilter(nint self, string key, string value, int comparison);
    [LibraryImport(Dll)] private static partial void SteamAPI_ISteamMatchmaking_AddRequestLobbyListFilterSlotsAvailable(nint self, int slots);
    [LibraryImport(Dll)] private static partial void SteamAPI_ISteamMatchmaking_AddRequestLobbyListDistanceFilter(nint self, int distance);
    [LibraryImport(Dll)] private static partial void SteamAPI_ISteamMatchmaking_AddRequestLobbyListResultCountFilter(nint self, int count);
    [LibraryImport(Dll)] private static partial ulong SteamAPI_ISteamMatchmaking_RequestLobbyList(nint self);
    [LibraryImport(Dll)] private static partial ulong SteamAPI_ISteamMatchmaking_GetLobbyByIndex(nint self, int index);
    [LibraryImport(Dll)] private static partial ulong SteamAPI_ISteamMatchmaking_CreateLobby(nint self, int type, int maxMembers);
    [LibraryImport(Dll)] private static partial ulong SteamAPI_ISteamMatchmaking_JoinLobby(nint self, ulong lobby);
    [LibraryImport(Dll)] private static partial void SteamAPI_ISteamMatchmaking_LeaveLobby(nint self, ulong lobby);
    [LibraryImport(Dll)] private static partial byte SteamAPI_ISteamMatchmaking_SetLobbyMemberLimit(nint self, ulong lobby, int players);
    [LibraryImport(Dll)] private static partial ulong SteamAPI_ISteamMatchmaking_GetLobbyOwner(nint self, ulong lobby);
    [LibraryImport(Dll)] private static partial int SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(nint self, ulong lobby);
    [LibraryImport(Dll)] private static partial ulong SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex(nint self, ulong lobby, int index);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)] private static partial nint SteamAPI_ISteamMatchmaking_GetLobbyData(nint self, ulong lobby, string key);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)] private static partial byte SteamAPI_ISteamMatchmaking_SetLobbyData(nint self, ulong lobby, string key, string value);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)] private static partial void SteamAPI_ISteamMatchmaking_SetLobbyMemberData(nint self, ulong lobby, string key, string value);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)] private static partial nint SteamAPI_ISteamMatchmaking_GetLobbyMemberData(nint self, ulong lobby, ulong member, string key);
    [LibraryImport(Dll)] private static partial byte SteamAPI_ISteamMatchmaking_SetLobbyJoinable(nint self, ulong lobby, byte joinable);
    [LibraryImport(Dll)] private static partial byte SteamAPI_ISteamMatchmaking_InviteUserToLobby(nint self, ulong lobby, ulong user);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)] private static partial void SteamAPI_ISteamFriends_ActivateGameOverlayInviteDialogConnectString(nint self, string connectText);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)] private static partial byte SteamAPI_ISteamFriends_InviteUserToGame(nint self, ulong friend, string connectText);
    [LibraryImport(Dll)] private static partial nint SteamAPI_ISteamFriends_GetFriendPersonaName(nint self, ulong user);
    [LibraryImport(Dll)] private static partial byte SteamAPI_ISteamFriends_RequestUserInformation(nint self, ulong user, byte nameOnly);
    [LibraryImport(Dll)] private static partial byte SteamAPI_ISteamUtils_IsAPICallCompleted(nint self, ulong call, byte* failed);
    [LibraryImport(Dll)] private static partial byte SteamAPI_ISteamUtils_GetAPICallResult(nint self, ulong call, void* callback, int size, int callbackId, byte* failed);
    [LibraryImport(Dll)] private static partial uint SteamAPI_ISteamUtils_GetAppID(nint self);
    [LibraryImport(Dll)] private static partial uint SteamAPI_ISteamUtils_GetServerRealTime(nint self);
    [LibraryImport(Dll)] private static partial byte SteamAPI_ISteamUtils_IsOverlayEnabled(nint self);
}
