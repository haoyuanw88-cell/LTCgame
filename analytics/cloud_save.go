package analytics

import (
	"context"
	"strings"
	"time"
)

type CloudInventory struct {
	ItemCode string `json:"itemCode"`
	Quantity int    `json:"quantity"`
}
type CloudPet struct {
	ItemCode string    `json:"itemCode"`
	Food     int       `json:"food"`
	FedAt    time.Time `json:"fedAt"`
}
type CloudPlacement struct {
	ID       string `json:"id"`
	ItemCode string `json:"itemCode"`
	X        int    `json:"x"`
	Y        int    `json:"y"`
	Rotation int    `json:"rotation"`
	Version  int    `json:"version"`
}
type CloudSave struct {
	PlayerID   string           `json:"playerId"`
	PetTickets int              `json:"petTickets"`
	Inventory  []CloudInventory `json:"inventory"`
	Pets       []CloudPet       `json:"pets"`
	Placements []CloudPlacement `json:"placements"`
}

// GetCloudSave reads only the authenticated player's assets. No player id is accepted from the client.
//
//encore:api auth method=GET path=/api/v1/save
func GetCloudSave(ctx context.Context) (*CloudSave, error) {
	playerID, err := currentPlayerID()
	if err != nil {
		return nil, err
	}
	result := &CloudSave{PlayerID: playerID, Inventory: []CloudInventory{}, Pets: []CloudPet{}, Placements: []CloudPlacement{}}
	// Rabbit and cat were the original client defaults. Provision them per account so
	// a new device sees the same starter collection without trusting local PlayerPrefs.
	if _, err = db.Exec(ctx, `INSERT INTO pet(p_id,i_id,food,fed_ts) SELECT $1,i.i_id,$2,NOW() FROM item i WHERE i.item_cd IN ('P_RABBIT','P_CAT') ON CONFLICT(p_id,i_id) DO NOTHING`, playerID, petFullFood); err != nil {
		return nil, err
	}
	if err = db.QueryRow(ctx, `SELECT pet_ticket FROM wallet WHERE p_id=$1`, playerID).Scan(&result.PetTickets); err != nil {
		return nil, err
	}
	rows, err := db.Query(ctx, `SELECT i.item_cd,v.qty FROM inventory v JOIN item i ON i.i_id=v.i_id WHERE v.p_id=$1 ORDER BY i.item_cd`, playerID)
	if err != nil {
		return nil, err
	}
	for rows.Next() {
		var value CloudInventory
		if err = rows.Scan(&value.ItemCode, &value.Quantity); err != nil {
			rows.Close()
			return nil, err
		}
		result.Inventory = append(result.Inventory, value)
	}
	err = rows.Err()
	rows.Close()
	if err != nil {
		return nil, err
	}
	rows, err = db.Query(ctx, `SELECT i.item_cd,GREATEST(0,p.food-EXTRACT(EPOCH FROM (NOW()-p.fed_ts))::integer),NOW() FROM pet p JOIN item i ON i.i_id=p.i_id WHERE p.p_id=$1 ORDER BY i.item_cd`, playerID)
	if err != nil {
		return nil, err
	}
	for rows.Next() {
		var value CloudPet
		if err = rows.Scan(&value.ItemCode, &value.Food, &value.FedAt); err != nil {
			rows.Close()
			return nil, err
		}
		result.Pets = append(result.Pets, value)
	}
	err = rows.Err()
	rows.Close()
	if err != nil {
		return nil, err
	}
	rows, err = db.Query(ctx, `SELECT p.id::text,i.item_cd,p.x,p.y,p.rot,p.ver FROM placement p JOIN item i ON i.i_id=p.i_id WHERE p.p_id=$1 ORDER BY p.id`, playerID)
	if err != nil {
		return nil, err
	}
	for rows.Next() {
		var value CloudPlacement
		if err = rows.Scan(&value.ID, &value.ItemCode, &value.X, &value.Y, &value.Rotation, &value.Version); err != nil {
			rows.Close()
			return nil, err
		}
		result.Placements = append(result.Placements, value)
	}
	err = rows.Err()
	rows.Close()
	return result, err
}

// SavePlacement creates or moves one owned furniture instance. Version 0 means create.
// Grid is constrained by overlap and ownership; map-specific bounds belong to the future map definition.
//
//encore:api auth method=POST path=/api/v1/save/placement
func SavePlacement(ctx context.Context, p *CloudPlacement) (*CloudPlacement, error) {
	playerID, err := currentPlayerID()
	if err != nil {
		return nil, err
	}
	if p == nil || !validPlacementID(p.ID) || p.Version < 0 || p.X < 0 || p.Y < 0 || p.X > 32767 || p.Y > 32767 || p.Rotation < 0 || p.Rotation > 3 {
		return nil, invalidArgument("invalid placement")
	}
	if p.ItemCode == "G_BALL" && (p.X >= 24 || p.Y >= 16) {
		return nil, invalidArgument("placement is outside the garden grid")
	}
	tx, err := db.Begin(ctx)
	if err != nil {
		return nil, err
	}
	defer tx.Rollback()
	var locked string
	if err = tx.QueryRow(ctx, `SELECT p_id FROM player WHERE p_id=$1 FOR UPDATE`, playerID).Scan(&locked); err != nil {
		return nil, err
	}
	var itemID int64
	var width, height, quantity int
	if err = tx.QueryRow(ctx, `SELECT i.i_id,f.w,f.h,v.qty FROM item i JOIN furniture f ON f.i_id=i.i_id JOIN inventory v ON v.i_id=i.i_id WHERE v.p_id=$1 AND i.item_cd=$2`, playerID, p.ItemCode).Scan(&itemID, &width, &height, &quantity); err != nil {
		return nil, invalidArgument("furniture is not owned")
	}
	var exists bool
	if err = tx.QueryRow(ctx, `SELECT EXISTS(SELECT 1 FROM placement WHERE id=$1::uuid)`, p.ID).Scan(&exists); err != nil {
		return nil, err
	}
	if exists {
		var owner string
		var oldItem int64
		var version, x, y, rotation int
		if err = tx.QueryRow(ctx, `SELECT p_id,i_id,ver,x,y,rot FROM placement WHERE id=$1::uuid`, p.ID).Scan(&owner, &oldItem, &version, &x, &y, &rotation); err != nil {
			return nil, err
		}
		if strings.TrimSpace(owner) != playerID || oldItem != itemID {
			return nil, invalidArgument("placement ownership mismatch")
		}
		if version == p.Version+1 && x == p.X && y == p.Y && rotation == p.Rotation {
			p.Version = version
			return p, nil
		}
		if version != p.Version {
			return nil, invalidArgument("placement changed; reload before saving")
		}
	} else if p.Version != 0 {
		return nil, invalidArgument("placement no longer exists")
	}
	var count int
	if err = tx.QueryRow(ctx, `SELECT COUNT(*) FROM placement WHERE p_id=$1 AND i_id=$2 AND id<>$3::uuid`, playerID, itemID, p.ID).Scan(&count); err != nil {
		return nil, err
	}
	if count >= quantity {
		return nil, invalidArgument("all owned furniture is already placed")
	}
	if p.Rotation%2 == 1 {
		width, height = height, width
	}
	var overlap bool
	if err = tx.QueryRow(ctx, `SELECT EXISTS(SELECT 1 FROM placement p JOIN furniture f ON f.i_id=p.i_id WHERE p.p_id=$1 AND p.id<>$2::uuid AND p.x<$3::integer+$5::integer AND p.x+CASE WHEN p.rot%2=1 THEN f.h ELSE f.w END>$3::integer AND p.y<$4::integer+$6::integer AND p.y+CASE WHEN p.rot%2=1 THEN f.w ELSE f.h END>$4::integer)`, playerID, p.ID, p.X, p.Y, width, height).Scan(&overlap); err != nil {
		return nil, err
	}
	if overlap {
		return nil, invalidArgument("furniture overlaps another placement")
	}
	if exists {
		_, err = tx.Exec(ctx, `UPDATE placement SET x=$2,y=$3,rot=$4,ver=ver+1 WHERE id=$1::uuid`, p.ID, p.X, p.Y, p.Rotation)
	} else {
		_, err = tx.Exec(ctx, `INSERT INTO placement(id,p_id,i_id,x,y,rot) VALUES($1::uuid,$2,$3,$4,$5,$6)`, p.ID, playerID, itemID, p.X, p.Y, p.Rotation)
	}
	if err != nil {
		return nil, err
	}
	if err = tx.Commit(); err != nil {
		return nil, err
	}
	p.Version++
	return p, nil
}
func validPlacementID(value string) bool {
	if len(value) != 36 {
		return false
	}
	for i, c := range value {
		if i == 8 || i == 13 || i == 18 || i == 23 {
			if c != '-' {
				return false
			}
		} else if !(c >= '0' && c <= '9' || c >= 'a' && c <= 'f' || c >= 'A' && c <= 'F') {
			return false
		}
	}
	return true
}
