# Long-Term Care Game Analytics Backend

Encore.go backend for collecting Unity gameplay data from the long-term care
assistance game project. The analytics service stores completed game sessions,
scores them consistently on the backend, and exposes summary/trend endpoints for
long-term comparison.

The current game catalog is based on the team's Canva deck for the long-term
care assistance game.

## Analytics API

### List Supported Unity Games

```bash
curl http://localhost:4000/v1/games
```

Stable `game_id` values:

- `memory_cards`
- `body_whack_a_mole`
- `stroop_color`
- `trail_making`
- `pipe_puzzle`
- `life_quiz`
- `supermarket`
- `virtual_pet`

### Submit One Completed Unity Session

```bash
curl -X POST http://localhost:4000/v1/game-sessions \
  -H "Content-Type: application/json" \
  -d '{
    "session_id": "unity-device-001-2026-08-02T15:30:00Z",
    "player_id": "player-1",
    "game_id": "supermarket",
    "domain": "memory",
    "difficulty": 2,
    "correct_count": 8,
    "wrong_count": 1,
    "omitted_count": 1,
    "average_reaction_ms": 1600,
    "duration_seconds": 95,
    "played_at": "2026-08-02T07:30:00Z",
    "timezone_offset_minutes": 480,
    "metrics": {
      "shopping_list_count": 3,
      "wrong_item_count": 1,
      "aisle_visits": 4
    }
  }'
```

`session_id` is an idempotency key. Unity can retry the same request after an
offline failure and the backend will return the already stored session.

Supported `domain` values:

- `attention`
- `memory`
- `spatial_reasoning`
- `processing_speed`
- `executive_function`
- `motor_coordination`
- `wellbeing`

Each `domain` must match the submitted `game_id` primary or secondary domains
from `/v1/games`.

### Player Summary And Trends

```bash
curl "http://localhost:4000/v1/players/player-1/cognitive-summary?range_days=30&timezone_offset_minutes=480"
curl "http://localhost:4000/v1/players/player-1/cognitive-trends?range_days=30&domain=memory&timezone_offset_minutes=480"
```

`range_days` accepts `7`, `30`, or `90`. If omitted, it defaults to `30`.

## Database

Local development uses PostgreSQL managed by Encore. Docker Desktop must be
running before starting the backend so Encore can provision the local database
container and apply migrations automatically.

## Local Development

Install Encore before running the app locally. Docker Desktop is required for the
local PostgreSQL database.

Run from the project root:

```bash
encore run
```

Open the local dashboard while `encore run` is running:

```text
http://localhost:9400/
```

Run tests:

```bash
encore test ./...
```

## Admin Institution Management

The admin dashboard includes institution creation/editing, player and staff
membership, and a shared institution filter. Institution fields are code, name,
address, contact person, notes, and active status; phone numbers are not collected.
Player and staff counts are calculated from current memberships. Existing records
start unassigned, and each player or staff account belongs to at most one institution.
Create staff accounts under the existing access-management panel before assigning them.

The dashboard overview and player lookup endpoints accept `institutionId` (a numeric
institution ID, `unassigned`, or omitted for all institutions). Filtering happens
before aggregation and row limits. Institution staff are always restricted to their assigned active institution;
an omitted filter uses that institution and other scopes are rejected. Inactive institutions retain their
members and history but cannot receive new assignments. Changes are audited.

## Deployment

User preference: verified project changes should also be synchronized to staging
unless the user explicitly requests otherwise.

## Cognitive Date Comparisons

The cognitive-distribution card and player lookup each have independent date
controls (all history, 7, 30, or 90 days, or custom dates up to 366 days). Both default to
30 days and compare with the immediately preceding equal-length period. All history
uses `allHistory=true`, respects institution/player scope, and omits previous-period comparisons. Presets
include today in Asia/Taipei; custom dates include both endpoints. No-data periods
are labeled explicitly and are not interpreted as zero scores.

`GET /api/v1/admin/cognitive-comparison` accepts `institutionId`, optional
`playerId`, and either `rangeDays` or `startDate`/`endDate` (`YYYY-MM-DD`). The player
comparison filters scores, session counts, alerts, and recent sessions; profile
information and wallet balance remain current. Other dashboard cards retain their
existing scope.

## Deployment Commands

Deploy to Encore Cloud with:

```bash
git add -A .
git commit -m "Update analytics backend"
git push encore
```

## Admin Role Permissions

| Role | Permissions |
| --- | --- |
| System administrator | View all reports; manage accounts, roles, institutions, player/staff memberships, and view audit logs |
| Operations administrator | Full permissions, identical to system administrator |
| Viewer | Read reports and player data across institutions |
| Institution staff | Read reports and player data only for their assigned active institution |

The access panel supports adding/editing accounts and assigning their institution.
Institution staff must have an active institution. System and operations administrators may
change staff memberships. Roles and account/institution status are checked in the
database on every admin API request, including requests using existing sessions.
Self-demotion to a restricted role and removal of the last active full-access administrator are rejected.

## Automatic Game Status

Game status uses the average TPI score over the latest 30 Taiwan calendar days,
including today, within the selected institution scope. All reported TPI scores
participate regardless of quality flag. An unrounded average below 60 means
需調整; 60 or above means 正常. No recent scores means 資料不足.
Manual controls and the manual update endpoint are removed; historical manual
settings and audit records remain stored but do not override this calculation.
Recent game records and review tasks use the displayed session TPI average: below 60 shows 需複查; 60 or above shows 完成. Quality flags alone no longer trigger review tasks or dashboard low-score alerts.

## Review Task Processing

Pending tasks show their actual session date, player, score, and owner (未指派
until claimed). Administrators can open a task, claim it with notes, or mark it
resolved. Saving assigns the task to the acting administrator. Resolved tasks
leave the pending list; original scores and historical review labels remain.
Updates are persisted and audited. Other roles may view scoped tasks but cannot
change them.

Resolved alert history is available from the summary card beside pending alerts.
Pending counts exclude resolved sessions; resolved counts and history respect the
selected institution and retain notes, owner, record date, and processing time.
