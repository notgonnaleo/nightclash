using Nightclash.GameApi.Models;
using Nightclash.Shared;

namespace Nightclash.Mod.Tests;

public class PlayerTests
{
    [Fact]
    public void PlayerWithNoHpIsDead()
    {
        Player player = new Player { HealthPoints = 0, CombatState = 0 };

        Assert.True(player.IsDead);
    }

    [Fact]
    public void DownedPlayerIsNotDead()
    {
        Player player = new Player { HealthPoints = 0, CombatState = 1 };

        Assert.False(player.IsDead);
    }

    [Fact]
    public void PlayerWithHpIsNotDead()
    {
        Player player = new Player { HealthPoints = 1, CombatState = 0 };

        Assert.False(player.IsDead);
    }

    [Fact]
    public void PlayerInTheRoundtableMapIsAtTheRoundtable()
    {
        Player player = new Player { MapId = MapIds.Roundtable };

        Assert.True(player.IsPlayerAtRoundtable);
    }
}
