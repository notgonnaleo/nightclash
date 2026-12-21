CREATE TABLE player_events (
    id bigserial PRIMARY KEY,
    player_id bigint NOT NULL REFERENCES players (id),
    type smallint NOT NULL,
    match_id bigint REFERENCES matches (id),
    data jsonb,
    occurred_at timestamptz NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now()
);
