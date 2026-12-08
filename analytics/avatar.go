package analytics

import "context"

type AvatarChoice struct { Avatar string; Initialize bool }

//encore:api auth method=GET path=/api/v1/player/avatar
func ReadAvatar(ctx context.Context)(*AvatarChoice,error){
 id,e:=currentPlayerID();if e!=nil{return nil,e};var a AvatarChoice
 e=db.QueryRow(ctx,`SELECT coalesce(avatar,'') FROM player WHERE p_id=$1`,id).Scan(&a.Avatar);return &a,e
}

//encore:api auth method=POST path=/api/v1/player/avatar
func SaveAvatar(ctx context.Context,p *AvatarChoice)(*AvatarChoice,error){
 id,e:=currentPlayerID();if e!=nil{return nil,e}
 switch p.Avatar{case "cat","rabbit","dog":default:return nil,invalidArgument("無效的頭像")}
 var a AvatarChoice
 e=db.QueryRow(ctx,`UPDATE player SET avatar=CASE WHEN $3 THEN coalesce(avatar,$2) ELSE $2 END WHERE p_id=$1 RETURNING avatar`,id,p.Avatar,p.Initialize).Scan(&a.Avatar);return &a,e
}
