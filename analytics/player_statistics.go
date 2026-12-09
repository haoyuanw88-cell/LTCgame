package analytics

import (
	"context"
	"math"
	"sort"
	"time"
)

// No playerId parameter: ownership always comes from the verified game token.
type PlayerStatisticsParams struct {
	Days     int    `query:"days"`
	GameCode string `query:"gameCode"`
}
type PlayerGameCount struct {
	GameCode  string `json:"gameCode"`
	Completed int    `json:"completed"`
}
type PlayerTrendPoint struct {
	Date  string  `json:"date"`
	Score float64 `json:"score"`
}
type PlayerCohort struct {
	Status         string  `json:"status"`
	AgeMin         int     `json:"ageMin"`
	AgeMax         int     `json:"ageMax"`
	MinimumPlayers int     `json:"minimumPlayers"`
	Players        int     `json:"players"`
	HasScore       bool    `json:"hasScore"`
	Score          float64 `json:"score"`
	Median         float64 `json:"median"`
	Percentile     float64 `json:"percentile"`
	Bins           []int   `json:"bins"`
}
type PlayerStatisticsResponse struct {
	Days        int                `json:"days"`
	GameCode    string             `json:"gameCode"`
	StartDate   string             `json:"startDate"`
	EndDate     string             `json:"endDate"`
	DateBasis   string             `json:"dateBasis"`
	Completed   int                `json:"completed"`
	ActiveDays7 int                `json:"activeDays7"`
	Games       []PlayerGameCount  `json:"games"`
	Trend       []PlayerTrendPoint `json:"trend"`
	Cohort      PlayerCohort       `json:"cohort"`
}

// GetPlayerStatistics exposes own history and anonymous, same-game age peers.
// This is platform game performance, not a clinical norm or difficulty adjustment.
//
//encore:api auth method=GET path=/api/v1/player/statistics
func GetPlayerStatistics(ctx context.Context, p *PlayerStatisticsParams) (*PlayerStatisticsResponse, error) {
	id, err := currentPlayerID()
	if err != nil {
		return nil, err
	}
	days, game, err := statisticsFilter(p)
	if err != nil {
		return nil, err
	}
	return loadPlayerStatistics(ctx, id, days, game, time.Now().UTC())
}

func statisticsFilter(p *PlayerStatisticsParams) (int, string, error) {
	days := 30
	game := ""
	if p != nil {
		if p.Days != 0 {
			days = p.Days
		}
		if p.GameCode != "" {
			game = compactGameCode(p.GameCode)
			if game == "" {
				return 0, "", invalidArgument("invalid gameCode")
			}
		}
	}
	if days != 7 && days != 30 && days != 90 {
		return 0, "", invalidArgument("days must be 7, 30 or 90")
	}
	return days, game, nil
}

func loadPlayerStatistics(ctx context.Context, id string, days int, game string, now time.Time) (*PlayerStatisticsResponse, error) {
	end := now.UTC().Format("2006-01-02")
	start := now.UTC().AddDate(0, 0, 1-days).Format("2006-01-02")
	r := &PlayerStatisticsResponse{Days: days, GameCode: game, StartDate: start, EndDate: end, DateBasis: "UTC", Games: []PlayerGameCount{}, Trend: []PlayerTrendPoint{}, Cohort: PlayerCohort{Status: "select_game", MinimumPlayers: 10, Bins: []int{}}}
	rows, err := db.Query(ctx, `SELECT s.game_cd, COUNT(*) FROM game_session s WHERE s.p_id=$1 AND EXISTS (SELECT 1 FROM metric m WHERE m.s_id=s.s_id AND `+validHistoryMetric+`) GROUP BY s.game_cd ORDER BY s.game_cd`, id)
	if err != nil {
		return nil, err
	}
	for rows.Next() {
		var g PlayerGameCount
		if err = rows.Scan(&g.GameCode, &g.Completed); err != nil {
			rows.Close()
			return nil, err
		}
		r.Games = append(r.Games, g)
	}
	err = rows.Err()
	rows.Close()
	if err != nil {
		return nil, err
	}
	err = db.QueryRow(ctx, `SELECT COUNT(*) FILTER(WHERE done_dt BETWEEN $2::date AND $3::date), COUNT(DISTINCT done_dt) FILTER(WHERE done_dt BETWEEN $3::date-6 AND $3::date) FROM game_session WHERE p_id=$1 AND ($4='' OR game_cd=$4)`, id, start, end, game).Scan(&r.Completed, &r.ActiveDays7)
	if err != nil {
		return nil, err
	}
	rows, err = db.Query(ctx, `WITH scores AS (SELECT s.s_id,s.done_dt,AVG(m.m_val) score FROM game_session s JOIN metric m ON m.s_id=s.s_id AND m.metric_cd='TPI' AND m.valid_yn=TRUE AND m.m_val BETWEEN 0 AND 100 WHERE s.p_id=$1 AND s.done_dt BETWEEN $2::date AND $3::date AND ($4='' OR s.game_cd=$4) GROUP BY s.s_id,s.done_dt) SELECT done_dt::text,AVG(score) FROM scores GROUP BY done_dt ORDER BY done_dt`, id, start, end, game)
	if err != nil {
		return nil, err
	}
	for rows.Next() {
		var point PlayerTrendPoint
		if err = rows.Scan(&point.Date, &point.Score); err != nil {
			rows.Close()
			return nil, err
		}
		r.Trend = append(r.Trend, point)
	}
	err = rows.Err()
	rows.Close()
	if err != nil {
		return nil, err
	}
	if game == "" {
		return r, nil
	}
	var age int
	err = db.QueryRow(ctx, `SELECT COALESCE(EXTRACT(YEAR FROM age($2::date,birth_dt))::int,-1) FROM player WHERE p_id=$1`, id, end).Scan(&age)
	if err != nil {
		return nil, err
	}
	if age < 18 || age > 120 {
		r.Cohort.Status = "missing_age"
		return r, nil
	}
	r.Cohort.AgeMin = age / 5 * 5
	r.Cohort.AgeMax = r.Cohort.AgeMin + 4
	var ownCount int
	err = db.QueryRow(ctx, `SELECT COUNT(*),COALESCE(AVG(score),0) FROM (SELECT s.s_id,AVG(m.m_val) score FROM game_session s JOIN metric m ON m.s_id=s.s_id AND m.metric_cd='TPI' AND m.valid_yn=TRUE AND m.m_val BETWEEN 0 AND 100 WHERE s.p_id=$1 AND s.game_cd=$2 AND s.done_dt BETWEEN $3::date AND $4::date GROUP BY s.s_id) q`, id, game, start, end).Scan(&ownCount, &r.Cohort.Score)
	if err != nil {
		return nil, err
	}
	r.Cohort.HasScore = ownCount > 0
	// One mean per peer prevents frequent players dominating the reference.
	rows, err = db.Query(ctx, `WITH session_scores AS (SELECT s.p_id,s.s_id,AVG(m.m_val) score FROM game_session s JOIN player p ON p.p_id=s.p_id JOIN metric m ON m.s_id=s.s_id AND m.metric_cd='TPI' AND m.valid_yn=TRUE AND m.m_val BETWEEN 0 AND 100 WHERE s.p_id<>$1 AND s.game_cd=$2 AND s.done_dt BETWEEN $3::date AND $4::date AND EXTRACT(YEAR FROM age($4::date,p.birth_dt)) BETWEEN $5 AND $6 GROUP BY s.p_id,s.s_id) SELECT AVG(score) FROM session_scores GROUP BY p_id`, id, game, start, end, r.Cohort.AgeMin, r.Cohort.AgeMax)
	if err != nil {
		return nil, err
	}
	peers := []float64{}
	for rows.Next() {
		var score float64
		if err = rows.Scan(&score); err != nil {
			rows.Close()
			return nil, err
		}
		peers = append(peers, score)
	}
	err = rows.Err()
	rows.Close()
	if err != nil {
		return nil, err
	}
	summarizePlayerCohort(&r.Cohort, peers)
	return r, nil
}

func summarizePlayerCohort(c *PlayerCohort, peers []float64) {
	c.Players = 0
	c.Bins = []int{}
	c.Median = 0
	c.Percentile = 0
	valid := make([]float64, 0, len(peers))
	for _, v := range peers {
		if !math.IsNaN(v) && !math.IsInf(v, 0) && v >= 0 && v <= 100 {
			valid = append(valid, v)
		}
	}
	if len(valid) == 0 {
		c.Status = "no_peers"
		return
	}
	c.Status = "ready"
	if len(valid) < c.MinimumPlayers {
		c.Status = "small_sample"
	}
	c.Players = len(valid)
	sort.Float64s(valid)
	n := len(valid)
	c.Median = valid[n/2]
	if n%2 == 0 {
		c.Median = (valid[n/2-1] + valid[n/2]) / 2
	}
	c.Bins = make([]int, 5)
	less, equal := 0, 0
	for _, v := range valid {
		bin := int(v / 20)
		if bin > 4 {
			bin = 4
		}
		c.Bins[bin]++
		if v < c.Score {
			less++
		} else if v == c.Score {
			equal++
		}
	}
	if c.HasScore && len(valid) >= c.MinimumPlayers {
		c.Percentile = 100 * (float64(less) + .5*float64(equal)) / float64(n)
	}
}
