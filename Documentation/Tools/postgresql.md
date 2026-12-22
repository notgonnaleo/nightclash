# PostgreSQL

> These are the steps we used for **version 17**, checked on 2026-12-22.
> If something here does not match what you see, follow the official page instead: https://www.postgresql.org/download/windows/

The database of `Nightclash.Server`. You only need it to work on the server.

## Install
1. Open the page above, download the Windows installer of version 17 and run it.
2. Choose a password for the `postgres` user and keep the port `5432`. You do not need Stack Builder at the end.

## Create the database
Run these from the repository's root folder. Change `choose-a-password`, and type the `postgres` password when it asks:
```powershell
$env:PATH += ";C:\Program Files\PostgreSQL\17\bin"
psql -h localhost -U postgres -c "CREATE USER nightclash WITH PASSWORD 'choose-a-password'"
psql -h localhost -U postgres -c "CREATE DATABASE nightclash OWNER nightclash"
```
Then the tables, in this order:
```powershell
$env:PGPASSWORD = "choose-a-password"
"players", "matches", "player_characters", "player_matches", "player_presence", "log_files", "releases", "player_sessions", "player_loadouts", "character_events", "combat_events", "match_events" | ForEach-Object { psql -h localhost -U nightclash -d nightclash -v ON_ERROR_STOP=1 -f "Source/Nightclash.Server/Database/Tables/$_.sql" }
```

## Connect the server
The settings go into user secrets, never into a file of the repository:
```powershell
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5432;Database=nightclash;Username=nightclash;Password=choose-a-password" --project Source/Nightclash.Server
dotnet user-secrets set "Blobs:Directory" "blobs" --project Source/Nightclash.Server
dotnet user-secrets set "Releases:PublishKey" "any-key-for-your-pc" --project Source/Nightclash.Server
```

## Check
```powershell
dotnet run --project Source/Nightclash.Server --launch-profile http
```
Open http://localhost:5126/v1/stats. It must show the player counts, all zero.

## Problems
- **"ConnectionStrings:Postgres is not set":** the first `user-secrets` command did not run.
- **"password authentication failed":** the password in the user secret is not the one of the `nightclash` user.
- **"relation ... does not exist":** a table is missing. Run its file.
- **Only use a database on your own PC**, never the live one: a test there changes what the players use.
