1.
    public static void UpdateLastAttacker(Player victim)
    {
        GameMemory.Write(victim.Address + Offsets.Character.LastAttacker, ulong.MaxValue);
    }
esse metodo idiota do caralho nao era pra ta em playerrepository em sim algo como CombatRepository ou Service em algum lugar 

2.
    public static unsafe void UpdateLevel(nint gameData, int level)
    {
        var setLevel = (delegate* unmanaged<nint, int, ulong>)(GameMemory.ExeBase + Offsets.GameFunctions.SetLevel);
        var recalculateStats = (delegate* unmanaged<nint, ulong>)(GameMemory.ExeBase + Offsets.GameFunctions.RecalculateStats);

        setLevel(gameData, level);
        GameMemory.Write(gameData + Offsets.PlayerGameData.LevelReached, level);
        recalculateStats(gameData);
    }
cade aonde caralho eu falo o plaeyr q eu quero mexer no nivel?

3.
    public static unsafe void SendPlayerData()
    {
        byte[] SendPlayerDataSignature = [0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x81, 0xEC, 0x40, 0x02, 0x00];

        for (int index = 0; index < SendPlayerDataSignature.Length; index++)
            if (GameMemory.Read<byte>(GameMemory.ExeBase + Offsets.GameFunctions.SendPlayerData + index) != SendPlayerDataSignature[index])
                throw new InvalidOperationException("SendPlayerData signature does not match this game build");

        var sendPlayerData = (delegate* unmanaged<byte>)(GameMemory.ExeBase + Offsets.GameFunctions.SendPlayerData);
        sendPlayerData();
    }
ou renomiea isso pra algo q faz mais sentido ou migra isso pra algo tipo OutboxRepository ou algo do tipo 

4.

    public static void UpdatePosition(Player player, Vector3 worldPosition, float? yawDegrees)
    {
        nint physicsModule = LocalPhysicsModule(player);
        Vector3 gridOrigin = GameMemory.Read<Vector3>(player.Address + Offsets.Character.GridOrigin);
        GameMemory.Write(physicsModule + Offsets.CharacterPhysicsModule.Position, worldPosition + gridOrigin);

        if (yawDegrees is { } yaw)
        {
            UpdateYaw(physicsModule, yaw);
        }
    }

    public static void UpdateLocalYaw(Player local, float yawDegrees) =>
        WriteYaw(LocalPhysicsModule(local), yawDegrees);

    static void UpdateYaw(nint physicsModule, float yawDegrees)
    {
        float half = yawDegrees * MathF.PI / 360f;
        GameMemory.Write(physicsModule + Offsets.CharacterPhysicsModule.Orientation, new Quaternion(0f, MathF.Sin(half), 0f, MathF.Cos(half)));
    }

    // NAO SEI QUE PORRA E ESSA E NEM OQ ISSO FAZ NAO FAZ SENTIDO EU ACHEI Q ISSO RETORNASSE XYZ
    static nint GetPlayerPhysics(Player player)
    {
        RequireLocal(local);
        if (GameMemory.Read<nint>(player.Address) != GameMemory.ExeBase + Offsets.Executable.PlayerClassTable)
            throw new InvalidOperationException($"0x{player.Address:X} is no longer a player, position not written");

        nint modules = GameMemory.Read<nint>(player.Address + Offsets.Character.Modules);
        nint physicsModule = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Physics);
        if (GameMemory.Read<nint>(physicsModule) != GameMemory.ExeBase + Offsets.Executable.PhysicsModuleClassTable)
            throw new InvalidOperationException("physics module layout does not match, position not written");

        return physicsModule;
    }

NAO sei oq essas porra faz e nem oq significa mto complexo nomes horriveis, aassinaturas pessimas 

5. 
    public static void SetLocalControls(bool on)
    {
        if (!IsLocalPlayerLoaded())
            return;
        nint entries = GameMemory.Read<nint>(GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot) + Offsets.WorldCharacterManager.PlayerListEntries);
        nint flags = GameMemory.Read<nint>(entries) + Offsets.Character.ControlFlags;
        const byte Off = Offsets.Character.NoActions | Offsets.Character.NoMovement;
        byte now = GameMemory.Read<byte>(flags);
        byte wanted = (byte)(on ? now & ~Off : now | Off);
        if (wanted != now)
            GameMemory.Write(flags, wanted);
    }

n sei q porra e essa tb

6. 
    internal static nint GetGameData(nint playerAddress)
    {
        nint modules = GameMemory.Read<nint>(playerAddress + Offsets.Character.Modules);
        nint physicsModule = GameMemory.Read<nint>(modules + Offsets.CharacterModule.Physics);
        if (GameMemory.Read<nint>(physicsModule) != GameMemory.ExeBase + Offsets.Executable.PhysicsModuleClassTable)
            return 0;

        return GameMemory.Read<nint>(playerAddress + Offsets.Player.GameData);
    }

    internal static nint GetGameDataUnchecked(Player player)
    {
        RequireLocal(player);
        return GameMemory.Read<nint>(player.Address + Offsets.Player.GameData);
    }

    public static (uint MapId, Vector3 Local)? GetMapLocation(Player player)
    {
        nint location = GameMemory.Read<nint>(player.Address + Offsets.Player.MapLocation);
        if (location == 0)
            return null;
        return (GameMemory.Read<uint>(location + Offsets.CharacterMapLocation.MapId),
            GameMemory.Read<Vector3>(location + Offsets.CharacterMapLocation.LocalPosition));
    }

    static void RequireLocal(Player player)
    {
        if (!player.IsLocalPlayer)
            throw new InvalidOperationException($"slot {player.Slot}: only the local player (slot 0) can be changed here");
    }
    
arranquei isso tudo pq vsf q decisao pessima de nome e funcoes porra vsf

sla tem essa porra tb

    /// <summary>
    /// No fucking idea why we need this
    /// </summary>
    /// <returns></returns>
    public static bool IsLocalPlayerLoaded()
    {
        nint worldCharacterManager = GameMemory.Read<nint>(GameMemory.ExeBase + Offsets.Executable.WorldChrManSlot);
        nint entries = worldCharacterManager == 0 ? 0 : GameMemory.Read<nint>(worldCharacterManager + Offsets.WorldCharacterManager.PlayerListEntries);
        return entries != 0 && GameMemory.Read<nint>(entries) != 0;
    }
