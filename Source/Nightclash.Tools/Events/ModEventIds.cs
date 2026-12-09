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

    public static class Arena
    {
        public const int WarpEvent = 99100900; // waits for WarpFlag, then warps (aka teleports) this game's player into the arena
        public const int EmptyArenaEvent = 99100901;  // keeps Heolstor and his group disabled in m18
        public const int BlackScreenEvent = 99100902; // BlackScreenFlag: black at once, player frozen
        public const int FadeInEvent = 99100903;      // FadeInFlag: back in 1 s, player free
        public const int CameraSpawnAEvent = 99100904; // CameraSpawnAFlag: look from spawn A to spawn B
        public const int CameraSpawnBEvent = 99100905; // CameraSpawnBFlag: look from spawn B to spawn A
        public const int HealEvent = 99100906;        // HealFlag: HP / FP / flasks refilled as at a Site of Grace
        public const int RefillFlasksEvent = 99100907; // RefillFlasksFlag: the flasks refilled
        public const int ImmortalEvent = 99100908;    // ImmortalFlag: the player stays immortal while the flag is ON
        public const int WinEvent = 99100909;         // WinFlag: frozen, victory banner, then the expedition ends as a win
        public const int LoseEvent = 99100910;        // LoseFlag: frozen, failure banner, then the expedition ends as a loss
        public const int InvincibleEvent = 99100911;  // InvincibleFlag: the player takes no damage while the flag is ON
        public const int ReturnToRoundtableEvent = 99100912;
        public const int HeolstorNightlordBoss_Phase1 = 18000800;
        
        // These below are assumptions just FYI but still works to what we need anyways
        public const int HeolstorNightlordBoss_Phase2 = 18000801;
        public const int HeolstorNightlordBoss_Group = 18005800; // Can be like a pack of enemies with him or anything else that's together with the boss
        public const int HeolstorNightlordBoss_FightCharacter = 18000810;
    }
}