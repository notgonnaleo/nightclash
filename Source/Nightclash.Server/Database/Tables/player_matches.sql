CREATE TABLE player_matches (
    match_id bigint NOT NULL REFERENCES matches (id),
    player_id bigint NOT NULL REFERENCES players (id),
    team smallint,
    kills smallint NOT NULL DEFAULT 0,
    deaths smallint NOT NULL DEFAULT 0,
    place smallint,
    rounds_won smallint,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (match_id, player_id)
);
