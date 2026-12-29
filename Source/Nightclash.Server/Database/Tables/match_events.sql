CREATE TABLE match_events (
    id bigserial PRIMARY KEY,
    match_id bigint NOT NULL REFERENCES matches (id),
    type smallint NOT NULL,
    round smallint,
    player_id bigint REFERENCES players (id),
    data jsonb,
    occurred_at timestamptz NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    UNIQUE NULLS NOT DISTINCT (match_id, type, round, player_id)
);
