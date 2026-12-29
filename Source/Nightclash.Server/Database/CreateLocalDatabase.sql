\set ON_ERROR_STOP on
CREATE ROLE nightclash_local LOGIN PASSWORD 'nightclash_local';
CREATE DATABASE nightclash_local OWNER nightclash_local;
\connect nightclash_local
SET ROLE nightclash_local;
\ir Tables/players.sql
\ir Tables/matches.sql
\ir Tables/player_characters.sql
\ir Tables/player_matches.sql
\ir Tables/player_presence.sql
\ir Tables/log_files.sql
\ir Tables/releases.sql
\ir Tables/player_sessions.sql
\ir Tables/player_loadouts.sql
\ir Tables/character_events.sql
\ir Tables/combat_events.sql
\ir Tables/match_events.sql
