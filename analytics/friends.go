package analytics

import (
 "context"
 "strings"
 "time"
 "encore.dev/beta/errs"
)

type FriendQuery struct { Name string `query:"name"` }
type FriendEntry struct { ID string; Name string; Avatar string; Status string }
type FriendDirectory struct { Players []FriendEntry }
type FriendAction struct { ID string; Action string }
type FriendSummary struct { Completed int; ActiveDays int; Week []FriendDay }
type FriendDay struct { Date string; Count int }

type FriendTrend struct { Start string; End string; Points []PlayerTrendPoint }
//encore:api auth method=GET path=/api/v1/friends/:id/trend
func GetFriendTrend(ctx context.Context,id string,p *PlayerStatisticsParams)(*FriendTrend,error){
 me,e:=currentPlayerID();if e!=nil{return nil,e}
 days,game,e:=statisticsFilter(p);if e!=nil{return nil,e};if game==""{return nil,invalidArgument("請選擇遊戲")}
 check:=func()error{var ok bool;e:=db.QueryRow(ctx,`SELECT EXISTS(SELECT FROM player_friendship WHERE accepted AND ((sender=$1 AND recipient=$2) OR (sender=$2 AND recipient=$1)))`,me,id).Scan(&ok);if e!=nil{return e};if !ok{return &errs.Error{Code:errs.PermissionDenied,Message:"僅限好友"}};return nil}
 if e=check();e!=nil{return nil,e};r,e:=loadPlayerStatistics(ctx,id,days,game,time.Now().UTC());if e!=nil{return nil,e};if e=check();e!=nil{return nil,e};return &FriendTrend{r.StartDate,r.EndDate,r.Trend},nil
}

//encore:api auth method=GET path=/api/v1/friends
func FindFriends(ctx context.Context,p *FriendQuery)(*FriendDirectory,error){
 me,e:=currentPlayerID(); if e!=nil{return nil,e}
 q:=strings.TrimSpace(p.Name)
 rows,e:=db.Query(ctx,`SELECT p.p_id,coalesce(p.p_name,''),coalesce(p.avatar,'cat'),CASE WHEN f.accepted THEN 'friend' WHEN f.sender=$1 THEN 'sent' WHEN f.recipient=$1 THEN 'received' ELSE 'none' END FROM player p LEFT JOIN player_friendship f ON (f.sender=$1 AND f.recipient=p.p_id) OR (f.recipient=$1 AND f.sender=p.p_id) WHERE p.p_id<>$1 AND (($2='' AND f.sender IS NOT NULL) OR ($2<>'' AND (p.p_id=upper($2) OR lower(p.p_name)=lower($2)))) ORDER BY p.p_id LIMIT 100`,me,q); if e!=nil{return nil,e}; defer rows.Close()
 out:=&FriendDirectory{Players:[]FriendEntry{}}; for rows.Next(){var f FriendEntry;if e=rows.Scan(&f.ID,&f.Name,&f.Avatar,&f.Status);e!=nil{return nil,e};out.Players=append(out.Players,f)};return out,rows.Err()
}

//encore:api auth method=POST path=/api/v1/friends/action
func ChangeFriend(ctx context.Context,p *FriendAction) error {
 me,e:=currentPlayerID();if e!=nil{return e};if !validPlayerID(p.ID)||me==p.ID{return invalidArgument("無效的玩家編號")}
 var sql string
 switch p.Action {
 case "invite":sql=`INSERT INTO player_friendship(sender,recipient) SELECT $1,p_id FROM player WHERE p_id=$2 ON CONFLICT DO NOTHING`
 case "accept":sql=`UPDATE player_friendship SET accepted=true WHERE recipient=$1 AND sender=$2 AND NOT accepted`
 case "remove":sql=`DELETE FROM player_friendship WHERE (sender=$1 AND recipient=$2) OR (sender=$2 AND recipient=$1)`
 default:return invalidArgument("無效的操作")
 };r,e:=db.Exec(ctx,sql,me,p.ID);if e!=nil{return e};if r.RowsAffected()==0{return invalidArgument("玩家或邀請狀態已變更")};return nil
}

//encore:api auth method=GET path=/api/v1/friends/:id/statistics
func FriendStatistics(ctx context.Context,id string)(*FriendSummary,error){
 me,e:=currentPlayerID();if e!=nil{return nil,e};var allowed bool;var out FriendSummary
 e=db.QueryRow(ctx,`WITH permitted AS (SELECT 1 FROM player_friendship WHERE accepted AND ((sender=$1 AND recipient=$2) OR (sender=$2 AND recipient=$1))) SELECT EXISTS(SELECT FROM permitted),count(*),count(distinct done_dt) FROM game_session WHERE EXISTS(SELECT FROM permitted) AND p_id=$2 AND done_dt BETWEEN current_date-29 AND current_date`,me,id).Scan(&allowed,&out.Completed,&out.ActiveDays);if e!=nil{return nil,e};if !allowed{return nil,&errs.Error{Code:errs.PermissionDenied,Message:"僅限已接受邀請的好友"}}
 rows,e:=db.Query(ctx,`WITH days AS (SELECT current_date-i AS day FROM generate_series(0,6) i) SELECT to_char(day,'MM/DD'),count(s.s_id) FROM days LEFT JOIN game_session s ON s.p_id=$2 AND s.done_dt=day WHERE EXISTS (SELECT 1 FROM player_friendship WHERE accepted AND ((sender=$1 AND recipient=$2) OR (sender=$2 AND recipient=$1))) GROUP BY day ORDER BY day`,me,id)
 if e!=nil{return nil,e};defer rows.Close();for rows.Next(){var d FriendDay;if e=rows.Scan(&d.Date,&d.Count);e!=nil{return nil,e};out.Week=append(out.Week,d)};if e=rows.Err();e!=nil{return nil,e};if len(out.Week)!=7{return nil,&errs.Error{Code:errs.PermissionDenied,Message:"好友狀態已變更"}};return &out,nil
}
