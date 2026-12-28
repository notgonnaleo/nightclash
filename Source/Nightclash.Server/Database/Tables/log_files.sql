CREATE TABLE log_files (
    id bigserial PRIMARY KEY,
    player_id bigint NOT NULL REFERENCES players (id),
    file_name text NOT NULL,
    file_path text NOT NULL,
    size_bytes integer NOT NULL,
    created_at timestamptz NOT NULL,
    uploaded_at timestamptz NOT NULL DEFAULT now()
);
