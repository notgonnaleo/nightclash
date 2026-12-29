namespace Nightclash.Tools.Events;

/// <summary>
/// Our event ids which the game uses flags to start them in game. Our events use the 9910xxxx range and our flags the 10007xxx group.
/// </summary>
public static class ModEventIds
{
    public static class MatchMode
    {
        public const int CardEvent = 99101100; // keeps the GameFlags.MatchMode flag of the expedition's card ON
    }

    public static class BattleRoyale
    {
        public const int DeathmatchSoundEvent = 99101200; // DeathmatchSoundFlag: the sound of the night's arrival
    }

    public static class Arena
    {
        public const int WarpEvent = 99100900; // waits for WarpFlag, then warps (aka teleports) this game's player into the arena
        // The game runs the events from the highest id to the lowest, and the last fade to run is the one on screen. Fade-in has the
        // lower id so that it wins over the black screen when both flags are ON in the same frame (MEMORY_MAP §27).
        public const int FadeInEvent = 99100901;      // FadeInFlag: back in 1 s, player free
        public const int BlackScreenEvent = 99100902; // BlackScreenFlag: black at once, player frozen
        public const int CameraSpawnAEvent = 99100904; // CameraSpawnAFlag: look from spawn A to spawn B
        public const int CameraSpawnBEvent = 99100905; // CameraSpawnBFlag: look from spawn B to spawn A
        public const int HealEvent = 99100906;        // HealFlag: HP / FP / flasks refilled as at a Site of Grace
        public const int RefillFlasksEvent = 99100907; // RefillFlasksFlag: the flasks refilled
        public const int ImmortalEvent = 99100908;    // ImmortalFlag: the player stays immortal while the flag is ON
        public const int WinEvent = 99100909;         // WinFlag: frozen, victory banner, then the expedition ends as a win
        public const int LoseEvent = 99100910;        // LoseFlag: frozen, failure banner, then the expedition ends as a loss
        public const int InvincibleEvent = 99100911;  // InvincibleFlag: the player takes no damage while the flag is ON
        public const int ReturnToRoundtableEvent = 99100912;
        public const int FreezeEvent = 99100913;      // FreezeFlag: the player frozen, the screen clear. Higher id than both fades: they win
        public const int GhostEvent = 99100914;       // GhostFlag: no collision and no gravity while the flag is ON
        public const int HideEvent = 99100915;        // HideFlag: the player's character disabled while the flag is ON
        public const int CameraYaw90Event = 99100916;  // CameraYaw90Flag: a Free-for-All spawn's camera, yaw 90
        public const int CameraYaw270Event = 99100917; // CameraYaw270Flag: a Free-for-All spawn's camera, yaw 270
        public const int DeathBannerEvent = 99100918;  // DeathBannerFlag: the "YOU DIED" banner on this game's screen
        public const int RoundWonBannerEvent = 99100919; // RoundWonBannerFlag: the "RIVAL FELLED" banner on this game's screen
        public const int CountdownEvent = 99100920;    // CountdownFlag: the round's countdown on this game's screen
        public const int ScoreEvent = 99100921;        // ScoreFlag: the player frozen, the score on black on this game's screen
        public const int DismissSummonsEvent = 99100922; // DismissSummonsFlag: the Revenant's family away while the flag is ON

        // The Arena map: the Raider's Tourney arena m13_20_00_00 (MEMORY_MAP §31).
        public const uint TourneyStartPoint = 13202100; // the remembrance's start point, given to our warp (it lands at the map's player part, (0, 0, -24))
        public const int TourneyOpponentsEvent = 132002800;     // disables the opponents, then enables one of them (Raider only)
        public const int TourneyResultEvent = 132002801;        // the opponent dead: buff, flags, back to the Roundtable
        public const int TourneyLeaveOnFlagEvent = 132002802;   // flag 72100: back to the Roundtable
        public const int TourneyLeaveOnDeathEvent = 132002810;  // the player dead: back to the Roundtable after 3 s
        public static readonly int[] TourneyOpponents =
        [
            13200800, // Grave Warden Duelist (c3400)
            13200801, // Elder Lion (c4270)
            13200802, // human champion (c0000)
            13200803, // Ulcerated Tree Spirit (c4640)
            13200700, // c0000 behind the arena (z 44), the final match's boss bar
        ];

        // LEGACY: Heolstor's arena m18, the Arena map until 2026-12-09 (MEMORY_MAP §27). Used only by the commented m18 patch.
        // public const int HeolstorNightlordBoss_Phase1 = 18000800;

        // These below are assumptions just FYI but still works to what we need anyways
        // public const int HeolstorNightlordBoss_Phase2 = 18000801;
        // public const int HeolstorNightlordBoss_Group = 18005800; // Can be like a pack of enemies with him or anything else that's together with the boss
        // public const int HeolstorNightlordBoss_FightCharacter = 18000810;
    }
}