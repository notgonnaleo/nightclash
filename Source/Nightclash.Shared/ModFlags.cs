namespace Nightclash.Shared.ModFlags;

/// <summary>
/// All game flags (10007xxx), both the Tool and Mod project uses it to identify triggers. 
/// </summary>
public static class GameFlags
{
    public static class Arena
    {
        /// <summary>
        /// the mod turns it ON, used with event 99100900 then warps this player into the arena
        /// </summary>
        public const uint WarpFlag = 10007500;
    }
}

