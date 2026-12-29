CREATE TABLE player_matches (
    match_id bigint NOT NULL REFERENCES matches (id),
    player_id bigint NOT NULL REFERENCES players (id),
    character_id bigint REFERENCES player_characters (id),
    team smallint,
    party_leader_id bigint REFERENCES players (id),
    party_size smallint,
    kills smallint NOT NULL DEFAULT 0,
    deaths smallint NOT NULL DEFAULT 0,
    rounds_won smallint,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (match_id, player_id)
);
