SELECT
    e.match_id,
    CASE e.type
        WHEN 1 THEN 'round_ended'
        WHEN 2 THEN 'match_ended'
        WHEN 3 THEN 'player_left'
        ELSE e.type::text
    END AS event,
    e.round,
    p.steam_personaname AS player,
    (
        SELECT string_agg(COALESCE(w.steam_personaname, winner.steam_id), ', ')
        FROM jsonb_array_elements_text(e.data -> 'winners') AS winner (steam_id)
        LEFT JOIN players AS w ON w.steam_id = winner.steam_id::bigint
    ) AS winners,
    (e.data ->> 'timed')::boolean AS timed,
    e.occurred_at
FROM match_events AS e
LEFT JOIN players AS p ON p.id = e.player_id
ORDER BY e.match_id DESC, e.occurred_at
LIMIT 200;
