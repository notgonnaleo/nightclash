CREATE TABLE player_presence (
    player_id bigint PRIMARY KEY REFERENCES players (id),
    character_id bigint REFERENCES player_characters (id),
    state smallint NOT NULL,
    mode smallint,
    team_size smallint,
    heartbeat_at timestamptz NOT NULL DEFAULT now()
);
