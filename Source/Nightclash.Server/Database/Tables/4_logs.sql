CREATE TABLE logs (
    id          bigserial   PRIMARY KEY,
    code        uuid        NOT NULL UNIQUE DEFAULT gen_random_uuid(),  -- what the player copies to Discord
    player_id   bigint      NOT NULL REFERENCES players (id),
    match_id    bigint      REFERENCES matches (id), -- the last match in the log, if known
    file_path   text        NOT NULL,
    created_at  timestamptz NOT NULL DEFAULT now()
);
