SELECT
    e.match_id,
    e.round,
    p.steam_personaname AS player,
    CASE e.type
        WHEN 1 THEN 'downed'
        WHEN 2 THEN 'killed'
        WHEN 3 THEN 'died'
        WHEN 4 THEN 'revived'
        ELSE e.type::text
    END AS event,
    other.steam_personaname AS by_player,
    e.occurred_at
FROM combat_events AS e
JOIN players AS p ON p.id = e.player_id
LEFT JOIN players AS other ON other.id = e.by_player_id
ORDER BY e.match_id DESC, e.round, e.occurred_at
LIMIT 200;
