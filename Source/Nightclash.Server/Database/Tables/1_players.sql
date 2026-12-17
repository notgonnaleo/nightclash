CREATE TABLE players (
    id            bigserial   PRIMARY KEY,
    steam_id      bigint      NOT NULL UNIQUE,     -- SteamID64, as the game reports it
    name          text,                            -- Steam name at the last visit
    instance_id   uuid,                            -- the launcher's random instance id
    mod_version   text,                            -- last version seen
    created_at    timestamptz NOT NULL DEFAULT now(),
    last_seen_at  timestamptz NOT NULL DEFAULT now(),
    state         smallint,                        -- C# enum PresenceState from the last heartbeat; null = never sent one
    mode          smallint,                        -- C# enum GameMode from the last heartbeat; null = none (menu) or not known
    team_size     smallint,                        -- players per team of that mode (1..3); null = not known
    heartbeat_at  timestamptz                      -- last heartbeat from the mod; online = under 5 minutes old
);
