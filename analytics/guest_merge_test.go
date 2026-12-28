package analytics

import (
	"context"
	"testing"
)

func TestMergeGuestPreservesHistoryPetsAndFriends(t *testing.T) {
	ctx := context.Background()
	newPlayer := func() string {
		t.Helper()
		key, err := randomURLToken(24)
		if err != nil {
			t.Fatal(err)
		}
		p, err := GuestSignIn(ctx, &GuestSignInRequest{InstallationUID: key})
		if err != nil {
			t.Fatal(err)
		}
		t.Cleanup(func() { _, _ = db.Exec(ctx, `DELETE FROM player WHERE p_id=$1`, p.PlayerID) })
		return p.PlayerID
	}
	target, guest, friend := newPlayer(), newPlayer(), newPlayer()
	write := func(q string, args ...interface{}) {
		t.Helper()
		if _, err := db.Exec(ctx, q, args...); err != nil {
			t.Fatal(err)
		}
	}
	write(`INSERT INTO game_session(p_id,game_cd,done_dt,dur_ms) VALUES($1,'STP',CURRENT_DATE,1000)`, guest)
	write(`INSERT INTO pet(p_id,i_id) SELECT $1,i_id FROM item WHERE item_cd='P_SHIBA'`, guest)
	write(`INSERT INTO player_friendship(sender,recipient,accepted) VALUES($1,$2,TRUE),($2,$3,FALSE)`, guest, friend, target)
	write(`UPDATE wallet SET bal=50,pet_ticket=1,starter_pet_ticket=TRUE WHERE p_id=$1`, guest)
	write(`INSERT INTO coin_tx (p_id,amt,src_cd,op_id) VALUES($1,1,'DAY','same'),($2,1,'DAY','same')`, guest, target)
	tx, err := db.Begin(ctx)
	if err != nil {
		t.Fatal(err)
	}
	defer tx.Rollback()
	if err = mergeGuestPlayer(ctx, tx, target, guest); err != nil {
		t.Fatal(err)
	}
	if err = tx.Commit(); err != nil {
		t.Fatal(err)
	}
	var sessions, pets, tickets, coins int
	var accepted, guestGone bool
	err = db.QueryRow(ctx, `SELECT
		(SELECT COUNT(*) FROM game_session WHERE p_id=$1),
		(SELECT COUNT(*) FROM pet p JOIN item i USING(i_id) WHERE p.p_id=$1 AND i.item_cd='P_SHIBA'),
		(SELECT pet_ticket FROM wallet WHERE p_id=$1),
		(SELECT COUNT(*) FROM coin_tx WHERE p_id=$1),
		(SELECT accepted FROM player_friendship WHERE (sender=$1 AND recipient=$2) OR (sender=$2 AND recipient=$1)),
		NOT EXISTS(SELECT FROM player WHERE p_id=$3)`, target, friend, guest).Scan(&sessions, &pets, &tickets, &coins, &accepted, &guestGone)
	if err != nil || sessions != 1 || pets != 1 || tickets != 1 || coins != 2 || !accepted || !guestGone {
		t.Fatalf("merge history=%d pets=%d tickets=%d ledger=%d accepted=%t guestGone=%t: %v", sessions, pets, tickets, coins, accepted, guestGone, err)
	}
}
