package analytics

import (
	"context"
	"fmt"

	"encore.dev/storage/sqldb"
)

func mergeGuestPlayer(ctx context.Context, tx *sqldb.Tx, target, guest string) error {
	// The caller holds both player rows. Copy dependent records before removing the guest.
	steps := []struct {
		name, query string
	}{
		{"profile", `UPDATE player t SET birth_dt=COALESCE(t.birth_dt,g.birth_dt),
			sex_cd=COALESCE(t.sex_cd,g.sex_cd), edu_yrs=COALESCE(t.edu_yrs,g.edu_yrs)
			FROM player g WHERE t.p_id=$1 AND g.p_id=$2`},
		{"inventory", `INSERT INTO inventory (p_id,i_id,qty)
			SELECT $1,i_id,qty FROM inventory WHERE p_id=$2
			ON CONFLICT (p_id,i_id) DO UPDATE SET qty=inventory.qty+EXCLUDED.qty`},
		{"game history", `UPDATE game_session SET p_id=$1 WHERE p_id=$2`},
		{"challenge history", `INSERT INTO challenge_run (p_id,run_id,score,done_dt)
			SELECT $1,run_id,score,done_dt FROM challenge_run WHERE p_id=$2
			ON CONFLICT (p_id,run_id) DO UPDATE SET score=GREATEST(challenge_run.score,EXCLUDED.score)`},
		{"wallet ledger", `UPDATE coin_tx g SET p_id=$1,
			op_id=CASE WHEN EXISTS(SELECT 1 FROM coin_tx t WHERE t.p_id=$1 AND t.op_id=g.op_id)
				THEN 'guest-merge:' || TRIM(g.tx_id) ELSE g.op_id END
			WHERE g.p_id=$2`},
		{"wallet", `UPDATE wallet t SET bal=t.bal+g.bal,
			pet_ticket=t.pet_ticket+g.pet_ticket,
			starter_pet_ticket=t.starter_pet_ticket OR g.starter_pet_ticket
			FROM wallet g WHERE t.p_id=$1 AND g.p_id=$2`},
		{"pets", `INSERT INTO pet (p_id,i_id,food,fed_ts)
			SELECT $1,i_id,food,fed_ts FROM pet WHERE p_id=$2
			ON CONFLICT (p_id,i_id) DO UPDATE SET food=EXCLUDED.food,fed_ts=EXCLUDED.fed_ts
			WHERE EXCLUDED.food+EXTRACT(EPOCH FROM EXCLUDED.fed_ts) >
				pet.food+EXTRACT(EPOCH FROM pet.fed_ts)`},
		{"pet operations", `INSERT INTO pet_op (p_id,op_id,kind,pet_i_id,item_i_id,ticket,create_ts)
			SELECT $1,op_id,kind,pet_i_id,item_i_id,ticket,create_ts FROM pet_op WHERE p_id=$2
			ON CONFLICT (p_id,op_id) DO NOTHING`},
		{"garden placement", `UPDATE placement SET p_id=$1 WHERE p_id=$2`},
		{"friends", `INSERT INTO player_friendship (sender,recipient,accepted)
			SELECT CASE WHEN sender=$2 THEN $1 ELSE sender END,
				CASE WHEN recipient=$2 THEN $1 ELSE recipient END, accepted
			FROM player_friendship WHERE (sender=$2 OR recipient=$2) AND sender<>$1 AND recipient<>$1
			ON CONFLICT (least(sender,recipient),greatest(sender,recipient))
			DO UPDATE SET accepted=player_friendship.accepted OR EXCLUDED.accepted`},
		{"level progress", `INSERT INTO level_progress (p_id,catalog,level_id)
			SELECT $1,catalog,level_id FROM level_progress WHERE p_id=$2 ON CONFLICT DO NOTHING`},
	}
	for _, step := range steps {
		if _, err := tx.Exec(ctx, step.query, target, guest); err != nil {
			return fmt.Errorf("merge guest %s: %w", step.name, err)
		}
	}
	if _, err := tx.Exec(ctx, `DELETE FROM player WHERE p_id=$1`, guest); err != nil {
		return fmt.Errorf("remove merged guest: %w", err)
	}
	return nil
}
