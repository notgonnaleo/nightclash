-- Each game sends its own row at the end of a match.
CREATE TABLE player_matches (
    match_id    bigint      NOT NULL REFERENCES matches (id),
    player_id   bigint      NOT NULL REFERENCES players (id),
    team        smallint,
    kills       smallint    NOT NULL DEFAULT 0,
    deaths      smallint    NOT NULL DEFAULT 0,
    place       smallint,                          -- Battle Royale: team's place (1 = won)
    rounds_won  smallint,                          -- Arena
    created_at  timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (match_id, player_id)
);
