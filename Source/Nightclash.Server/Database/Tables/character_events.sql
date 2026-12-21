CREATE TABLE character_events (
    id bigserial PRIMARY KEY,
    character_id bigint NOT NULL REFERENCES player_characters (id),
    type smallint NOT NULL,
    match_id bigint REFERENCES matches (id),
    data jsonb,
    occurred_at timestamptz NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now()
);
