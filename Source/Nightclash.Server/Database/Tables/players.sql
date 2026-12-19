CREATE TABLE players (
    id bigserial PRIMARY KEY,
    steam_id bigint NOT NULL UNIQUE,
    steam_personaname text null,
    mod_version text,
    created_at timestamptz NOT NULL DEFAULT now()
);
