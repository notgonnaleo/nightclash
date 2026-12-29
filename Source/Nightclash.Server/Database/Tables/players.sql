CREATE TABLE players (
    id bigserial PRIMARY KEY,
    steam_id bigint NOT NULL UNIQUE,
    steam_personaname text null,
    mod_version text,
    has_beta_access boolean NOT NULL DEFAULT false,
    is_admin boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL DEFAULT now()
);
