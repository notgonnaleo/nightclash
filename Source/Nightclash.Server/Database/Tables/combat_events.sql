CREATE TABLE combat_events (
    id bigserial PRIMARY KEY,
    match_id bigint NOT NULL REFERENCES matches (id),
    by_player_id bigint REFERENCES players (id),
    by_bot smallint,
    player_id bigint NOT NULL REFERENCES players (id),
    seq integer NOT NULL,
    type smallint NOT NULL,
    round smallint,
    occurred_at timestamptz NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    UNIQUE (match_id, player_id, seq)
);