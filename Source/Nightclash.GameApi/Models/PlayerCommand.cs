using System.Numerics;

namespace Nightclash.GameApi.Models;

[Flags]
public enum PlayerButtons : ushort
{
    None = 0, Attack = 1, Guard = 2, Dodge = 4, Sprint = 8, Heal = 16, Interact = 32, Skill = 64, WeaponArt = 128, Dismount = 256
}

// Directions are horizontal world axes (X,Z). Target is a match participant ID.
public readonly record struct PlayerCommand(long Tick, Vector2 Move, Vector2 Aim, ulong Target,
    PlayerButtons Pressed, PlayerButtons Held, PlayerButtons Released);
