SELECT
    e.id,
    p.steam_personaname AS player,
    c.character_name AS character,
    CASE e.type
        WHEN 1 THEN 'room_created'
        WHEN 2 THEN 'room_joined'
        WHEN 3 THEN 'room_left'
        WHEN 4 THEN 'invite_sent'
        WHEN 5 THEN 'invite_accepted'
        WHEN 6 THEN 'queue_started'
        WHEN 7 THEN 'queue_stopped'
        WHEN 8 THEN 'queue_matched'
        WHEN 9 THEN 'loadout_loaded'
        ELSE e.type::text
    END AS event,
    e.data,
    e.occurred_at
FROM character_events AS e
JOIN player_characters AS c ON c.id = e.character_id
JOIN players AS p ON p.id = c.player_id
ORDER BY e.occurred_at DESC
LIMIT 200;
