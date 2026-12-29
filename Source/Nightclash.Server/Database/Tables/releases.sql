CREATE TABLE releases (
    id bigserial PRIMARY KEY,
    product_type smallint NOT NULL DEFAULT 0,
    version text NOT NULL,
    channel smallint NOT NULL,
    published date NOT NULL,
    notes text NOT NULL,
    file_name text NOT NULL,
    file_path text,
    url text,
    sha256 text NOT NULL,
    size_bytes bigint NOT NULL,
    seamless_coop_version text,
    seamless_coop_sha256 text,
    created_at timestamptz NOT NULL DEFAULT now(),
    UNIQUE (product_type, version)
);
