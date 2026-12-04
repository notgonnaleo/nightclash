CREATE TABLE matches (
    id          bigserial   PRIMARY KEY,
    match_key   text        NOT NULL UNIQUE,       -- the same in every game of one match (hash of the lobby id)
    mode        smallint    NOT NULL,              -- C# enum MatchMode (the API owns the values)
    team_size   smallint    NOT NULL,              -- 1 solo, 2 duo, 3 trio
    started_at  timestamptz,
    ended_at    timestamptz,
    created_at  timestamptz NOT NULL DEFAULT now()
);
