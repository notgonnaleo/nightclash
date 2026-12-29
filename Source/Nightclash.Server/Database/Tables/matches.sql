CREATE TABLE matches (
    id bigserial PRIMARY KEY,
    match_guid uuid NOT NULL UNIQUE,
    steam_lobby_id bigint NOT NULL,
    mode smallint NOT NULL,
    origin smallint NOT NULL,
    team_size smallint NOT NULL,
    player_count smallint NOT NULL,
    mod_version text,
    started_at timestamptz NOT NULL,
    ended_at timestamptz NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now()
);

