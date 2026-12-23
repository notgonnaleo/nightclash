SELECT
    m.id,
    CASE m.mode
        WHEN 1 THEN 'battle_royale'
        WHEN 2 THEN 'arena'
        WHEN 3 THEN 'free_for_all'
        ELSE m.mode::text
    END AS mode,
    CASE m.origin
        WHEN 1 THEN 'queue'
        WHEN 2 THEN 'room'
        ELSE m.origin::text
    END AS origin,
    m.team_size,
    m.player_count,
    m.mod_version,
    m.started_at,
    m.ended_at,
    m.ended_at - m.started_at AS duration
FROM matches AS m
ORDER BY m.id DESC
LIMIT 200;
