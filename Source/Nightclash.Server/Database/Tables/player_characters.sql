CREATE TABLE player_characters (
    id bigserial PRIMARY KEY,
    player_id bigint NOT NULL REFERENCES players (id),
    character_name text NOT NULL,
    save_slot smallint NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    last_seen_at timestamptz NOT NULL DEFAULT now()
);
