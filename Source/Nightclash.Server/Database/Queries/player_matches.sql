SELECT
    pm.match_id,
    p.steam_personaname AS player,
    c.character_name AS character,
    'Team ' || chr(65 + pm.team) AS team,
    leader.steam_personaname AS party_leader,
    pm.party_size,
    pm.kills,
    pm.deaths,
    pm.rounds_won
FROM player_matches AS pm
JOIN players AS p ON p.id = pm.player_id
LEFT JOIN player_characters AS c ON c.id = pm.character_id
LEFT JOIN players AS leader ON leader.id = pm.party_leader_id
ORDER BY pm.match_id DESC, pm.team, p.steam_personaname
LIMIT 200;
