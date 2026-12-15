namespace Nightclash.Shared.ModFlags;

/// <summary>
/// All game flags (10007xxx), both the Tool and Mod project uses it to identify triggers. 
/// </summary>
public static class GameFlags
{
    public static class ExpeditionBots
    {
        public const int Count = 5;
        public const uint Map = 0x3C000063; // m60_00_00_99, persistent expedition layer
        public static int Entity(int slot) => 60009800 + slot;
        public static int Think(int slot) => 600030000 + 100 * slot;
        public static int Npc(int slot) => Think(slot) + 10;
        public static uint Present(int slot) => 10007310u + (uint)slot;
        public static uint Fighting(int slot) => 10007320u + (uint)slot;
    }

    public static class Matchmaking
    {
        // The mod sets this flag to request a blinking message. The Roundtable event clears it.
        public const uint Searching = 10007200;
    }

    /// <summary>
    /// Flags that we use for Arena mode, it's the Nightlord Arena so I'm pretty sure it's re-usable.
    /// </summary>
    public static class Arena
    {
        /// <summary>
        /// the mod turns it ON, used with event 99100900 then warps this player into the arena.
        /// </summary>
        public const uint WarpFlag = 10007500;

        /// <summary>
        /// The mod turns it ON: this game's screen goes black at once and the player is frozen (the event turns it OFF).
        /// </summary>
        public const uint BlackScreenFlag = 10007501;

        /// <summary>
        /// The mod turns it ON: this game's screen comes back in 1 s and the player can move again (the event turns it OFF).
        /// </summary>
        public const uint FadeInFlag = 10007502;

        /// <summary>
        /// The mod turns one ON after a spawn move: this game's camera turns to look at the other spawn (the event turns it OFF).
        /// </summary>
        public const uint CameraSpawnAFlag = 10007503;
        public const uint CameraSpawnBFlag = 10007504;

        /// <summary>
        /// The mod turns it ON: this game's player gets HP / FP / flasks back as at a Site of Grace (the event turns it OFF).
        /// </summary>
        public const uint HealFlag = 10007505;

        /// <summary>
        /// The mod turns it ON: this game's player gets its flasks back (the event turns it OFF).
        /// </summary>
        public const uint RefillFlasksFlag = 10007506;

        /// <summary>
        /// The mod holds it ON for the whole Arena match: this game's player cannot drop below 1 HP, so a round ends at 1 HP
        /// instead of a down. The event re-applies it every half second (a recovery or a level change can clear it).
        /// </summary>
        public const uint ImmortalFlag = 10007507;

        /// <summary>
        /// The mod turns one ON when the match is decided: this game's player is frozen, sees the victory or failure banner,
        /// and 10 s later the expedition ends as a win or a loss (the result screen, then the Roundtable).
        /// </summary>
        public const uint WinFlag = 10007508;
        public const uint LoseFlag = 10007509;

        /// <summary>
        /// The mod holds it ON between two rounds (from the round end to shortly after the screen is back): hits take no HP,
        /// so an attack thrown at the end of a round cannot land in the next one. The mod never holds it longer than a few seconds.
        /// </summary>
        public const uint InvincibleFlag = 10007510;

        /// <summary>A matchmade arena uses this mode override because it has no expedition card.</summary>
        public const uint DirectMatchFlag = 10007511;

        /// <summary>Returns the local player to the Roundtable after a direct match.</summary>
        public const uint ReturnToRoundtableFlag = 10007512;

        /// <summary>
        /// A player out of a round who watches a teammate (ArenaSpectateModule). Freeze: the mod turns it ON, the player cannot move until
        /// the next FadeInFlag (the event turns it OFF). Ghost and Hide: while the mod holds them ON the player has no collision and no
        /// gravity, and is not drawn on this game (for the others they stay where they were).
        /// </summary>
        public const uint FreezeFlag = 10007513;
        public const uint GhostFlag = 10007514;
        public const uint HideFlag = 10007515;

        public const int BotSlots = 5;
        public static int BotEntity(int slot) => slot == 0 ? 13200802 : 13200810 + slot;
        public static uint BotPresent(int slot) => 10007520u + (uint)slot;
        public static uint BotFighting(int slot) => 10007530u + (uint)slot;
    }

    /// <summary>
    /// Which of our cards the current expedition was started from. Event 99101100 (common) reads the expedition's target card
    /// once a second and keeps exactly one of these ON (or none for any other card). Every game of the session runs it.
    /// </summary>
    public static class MatchMode
    {
        public const uint Arena = 10007600;
        public const uint BattleRoyale = 10007601;
        public const uint FreeForAll = 10007602;

        /// <summary>
        /// The mod holds it ON from the departure of a Battle Royale match until the Roundtable. It counts as the Battle Royale
        /// card: a custom match departs without anyone choosing a card, and the expedition then comes from none of ours.
        /// </summary>
        public const uint DirectBattleRoyale = 10007603;
    }

    /// <summary>
    /// The expedition card list (NightBossMenuParam in regulation.bin).
    /// </summary>
    public static class ExpeditionCards
    {
        public const int ArenaRow = 8;
        public const int BattleRoyaleRow = 9; // the Battle Royale card (Nightclash.Tools ExpeditionCards.BattleRoyaleRow)
        /// <summary>
        /// NEVER turned on. A card shows only while its unlock flag is ON, so pointing a card's unlock flag here hides it.
        /// </summary>
        public const uint Hidden = 10007900;
    }

    /// <summary>
    /// The saved-loadout menu at the Sparring Equipment: the dialogue asks, the mod answers. Each "First..." flag starts a
    /// row of SlotCount flags, one per slot (slot 1 = First + 0).
    /// </summary>
    public static class Loadout
    {
        public const int SlotCount = 10;

        public const uint FirstSaveRequest = 10007800;  // dialogue -> mod: save into slot N
        public const uint FirstLoadRequest = 10007810;  // dialogue -> mod: load slot N
        public const uint FirstOccupiedSlot = 10007820; // mod -> dialogue: slot N holds a saved loadout ("Saved", not "Empty")
        public const uint MenuReady = 10007830;         // mod -> dialogue: Save and Load are shown only while this is ON
        public const uint RequestSucceeded = 10007831;  // mod -> dialogue: the last request worked
        public const uint EditHasChanges = 10007833;
        public const uint RequestFailed = 10007832;     // mod -> dialogue: the last request failed
        public const uint ReviewSideMenu = 10007834;
        public const uint CustomSideMenu = 10007835;     // dialogue -> mod: use the Nightclash title for this side menu
        public const uint LibrarySideMenu = 10007836;
        public const uint NameRequestActive = 10007837;
        public const uint RequestCancelled = 10007838;
        public const uint FirstEquippedSlot = 10007880;
        public const uint FirstReviewRequest = 10007890;
        public const uint FirstCreateRequest = 10007840;
        public const uint FirstRenameRequest = 10007850;
        public const uint FirstDeleteRequest = 10007860;
        public const uint FirstDetailTitle = 10007870;

    }

    /// <summary>
    /// "Custom Matches" of the Roundtable table's menu: the dialogue asks, the mod opens its own menus.
    /// </summary>
    public static class CustomMatch
    {
        // 10007950 on: the loadout menus use 10007800..10007899.
        public const uint OpenRequested = 10007950; // dialogue -> mod: open the custom match menus (the mod turns it OFF)
        public const uint MenuOpen = 10007951;      // mod -> dialogue: ON while one of those menus is open; the table waits

        // A started match waits for its players to be ready: the table's menu starts with Ready. Mod -> dialogue:
        public const uint MatchWaiting = 10007952;
        public const uint IsReady = 10007953; // this player is
        public const uint IsOwner = 10007954; // this player owns the room

        // Dialogue -> mod, the row pressed (the mod turns it OFF once it is done):
        public const uint ReadyPressed = 10007955;
        public const uint ForcePressed = 10007956;
        public const uint LeavePressed = 10007957;

        // Mod -> dialogue: this player is in a room. Open room takes Commence's place at the table: with the room's party held, the
        // game's own Commence would start a party expedition outside the room.
        public const uint InRoom = 10007958;
    }
}

