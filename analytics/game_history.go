package analytics

import "context"

// Both the card count and paged history use the same eligibility rule.
const validHistoryMetric = `m.metric_cd='TPI' AND m.valid_yn AND m.m_val BETWEEN 0 AND 100`

type GameHistoryQuery struct { Game string `query:"game"`; Page int `query:"page"` }
type GameHistoryRow struct { Date string; Duration int; Score float64; Valid bool }
type GameHistoryPage struct { Rows []GameHistoryRow; More bool }

//encore:api auth method=GET path=/api/v1/player/game-history
func GameHistory(ctx context.Context,p *GameHistoryQuery)(*GameHistoryPage,error){
 id,e:=currentPlayerID();if e!=nil{return nil,e};game:=compactGameCode(p.Game)
 if game==""||p.Page<0||p.Page>100000{return nil,invalidArgument("無效的查詢")}
 rows,e:=db.Query(ctx,`SELECT s.done_dt::text,s.dur_ms,avg(m.m_val),true FROM game_session s JOIN metric m ON m.s_id=s.s_id AND `+validHistoryMetric+` WHERE s.p_id=$1 AND s.game_cd=$2 GROUP BY s.done_dt,s.s_id,s.dur_ms ORDER BY s.done_dt DESC,s.s_id DESC LIMIT 5 OFFSET $3`,id,game,p.Page*4);if e!=nil{return nil,e};defer rows.Close()
 out:=&GameHistoryPage{Rows:[]GameHistoryRow{}};for rows.Next(){var r GameHistoryRow;if e=rows.Scan(&r.Date,&r.Duration,&r.Score,&r.Valid);e!=nil{return nil,e};if len(out.Rows)==4{out.More=true;break};out.Rows=append(out.Rows,r)};return out,rows.Err()
}
