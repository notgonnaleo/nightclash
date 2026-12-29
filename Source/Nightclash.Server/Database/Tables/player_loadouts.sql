CREATE TABLE player_loadouts (
    player_id bigint NOT NULL REFERENCES players (id),
    slot smallint NOT NULL,
    name text,
    loadout jsonb NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (player_id, slot)
);
