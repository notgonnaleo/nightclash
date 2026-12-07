CREATE TABLE players (
    id            bigserial   PRIMARY KEY,
    steam_id      bigint      NOT NULL UNIQUE,     -- SteamID64, as the game reports it
    name          text,                            -- Steam name at the last visit
    instance_id   uuid,                            -- the launcher's random instance id
    mod_version   text,                            -- last version seen
    created_at    timestamptz NOT NULL DEFAULT now(),
    last_seen_at  timestamptz NOT NULL DEFAULT now(),
    state         smallint,                        -- C# enum PresenceState from the last heartbeat; null = never sent one
    heartbeat_at  timestamptz,                     -- last heartbeat from the mod; online = under 5 minutes old
    mode          smallint,                        -- C# enum GameMode from the last heartbeat (1 br, 2 arena, 3 ffa); null in the menu
    team_size     smallint                         -- players per team from the last heartbeat (1..3); null when unknown
);

-- CLOUD-6 (2026-12-07), for a database made before mode and team_size:
-- ALTER TABLE players ADD COLUMN mode smallint, ADD COLUMN team_size smallint;
