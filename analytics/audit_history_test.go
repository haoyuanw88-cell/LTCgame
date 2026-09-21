package analytics

import (
	"context"
	"fmt"
	"testing"
	"time"
)

func TestAuditHistoryPagination(t *testing.T) {
	ctx := context.Background()
	actor := fmt.Sprintf("audit-page-%d", time.Now().UnixNano())
	t.Cleanup(func() { db.Exec(ctx, `DELETE FROM admin_audit_log WHERE actor_email=$1`, actor) })
	for n := 0; n < 25; n++ {
		if _, err := db.Exec(ctx, `INSERT INTO admin_audit_log(action_cd,actor_email,target_email) VALUES('test',$1,'test')`, actor); err != nil {
			t.Fatal(err)
		}
	}
	first, err := loadAdminAuditLogs(ctx)
	if err != nil || len(first) != 20 {
		t.Fatalf("first page: %d %v", len(first), err)
	}
	older, err := loadAdminAuditPage(ctx, first[len(first)-1].ID)
	if err != nil {
		t.Fatal(err)
	}
	count := 0
	seen := map[int64]bool{}
	for _, page := range [][]AdminAuditLog{first, older} {
		for _, log := range page {
			if seen[log.ID] {
				t.Fatal("duplicate record across pages")
			}
			seen[log.ID] = true
			if log.ActorEmail == actor {
				count++
			}
		}
	}
	if count != 25 {
		t.Fatalf("missing historical records: %d", count)
	}
}
