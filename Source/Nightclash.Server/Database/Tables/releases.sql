CREATE TABLE releases (
    id bigserial PRIMARY KEY,
    version text NOT NULL UNIQUE,
    channel smallint NOT NULL,
    published date NOT NULL,
    notes text NOT NULL,
    file_name text NOT NULL,
    file_path text,
    url text,
    sha256 text NOT NULL,
    size_bytes bigint NOT NULL,
    seamless_coop_version text NOT NULL,
    seamless_coop_sha256 text NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    CHECK ((file_path IS NULL) <> (url IS NULL))
);
