package analytics

import (
	"context"
	"encoding/json"
	"strings"
	"unicode"
	"unicode/utf8"
)

type LevelProgressRequest struct {
	Catalog string   `json:"catalog"`
	Cleared []string `json:"cleared"`
}

type LevelProgressResponse struct {
	Cleared []string `json:"cleared"`
}

// SyncLevelProgress unions the installation's level completions with the current player's save.
// These markers are used for level selection and do not change scores or rewards.
//
//encore:api auth method=POST path=/api/v1/player/level-progress
func SyncLevelProgress(ctx context.Context, req *LevelProgressRequest) (*LevelProgressResponse, error) {
	playerID, err := currentPlayerID()
	if err != nil {
		return nil, err
	}
	if req == nil || len(req.Cleared) > 128 {
		return nil, invalidArgument("invalid level progress")
	}
	switch req.Catalog {
	case "PipeLevelCatalog", "CardLevelCatalog", "SupermarketLevelCatalog":
	default:
		return nil, invalidArgument("unknown level catalog")
	}
	for _, level := range req.Cleared {
		if level == "" || len(level) > 128 || !utf8.ValidString(level) ||
			strings.TrimSpace(level) != level || strings.ContainsFunc(level, unicode.IsControl) {
			return nil, invalidArgument("invalid level ID")
		}
	}
	if len(req.Cleared) > 0 {
		payload, err := json.Marshal(req.Cleared)
		if err != nil {
			return nil, err
		}
		if _, err = db.Exec(ctx, `
			INSERT INTO level_progress (p_id, catalog, level_id)
			SELECT $1, $2, value FROM jsonb_array_elements_text($3::jsonb)
			ON CONFLICT DO NOTHING
		`, playerID, req.Catalog, string(payload)); err != nil {
			return nil, err
		}
	}
	rows, err := db.Query(ctx, `
		SELECT level_id FROM level_progress
		WHERE p_id=$1 AND catalog=$2 ORDER BY level_id
	`, playerID, req.Catalog)
	if err != nil {
		return nil, err
	}
	defer rows.Close()
	result := &LevelProgressResponse{Cleared: []string{}}
	for rows.Next() {
		var level string
		if err = rows.Scan(&level); err != nil {
			return nil, err
		}
		result.Cleared = append(result.Cleared, level)
	}
	return result, rows.Err()
}
