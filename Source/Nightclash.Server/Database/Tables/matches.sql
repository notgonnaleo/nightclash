CREATE TABLE matches (
    id bigserial PRIMARY KEY,
    match_uuid uuid NOT NULL UNIQUE,
    mode smallint NOT NULL,
    team_size smallint NOT NULL,
    started_at timestamptz,
    ended_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now()
);
