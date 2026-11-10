package analytics

import (
	"context"
	"errors"
	"strings"
	"time"

	"encore.dev/storage/sqldb"
)

const petFullFood = 3 * 24 * 60 * 60
const petFeedFood = 24 * 60 * 60

type PetTicketResponse struct {
	Claimed bool `json:"claimed"`
	Tickets int  `json:"tickets"`
}

type PetDrawRequest struct {
	OperationID string `json:"operationId"`
}
type PetDrawResponse struct {
	ItemCode   string    `json:"itemCode"`
	Food       int       `json:"food"`
	FedAt      time.Time `json:"fedAt"`
	UsedTicket bool      `json:"usedTicket"`
	Tickets    int       `json:"tickets"`
	Balance    int       `json:"balance"`
	Created    bool      `json:"created"`
}

type PetFeedRequest struct {
	OperationID string `json:"operationId"`
	PetCode     string `json:"petCode"`
	FoodCode    string `json:"foodCode"`
}
type PetFeedResponse struct {
	PetCode      string    `json:"petCode"`
	FoodCode     string    `json:"foodCode"`
	Food         int       `json:"food"`
	FedAt        time.Time `json:"fedAt"`
	FoodQuantity int       `json:"foodQuantity"`
	Created      bool      `json:"created"`
}

//encore:api auth method=POST path=/api/v1/pets/starter-ticket
func ClaimStarterPetTicket(ctx context.Context) (*PetTicketResponse, error) {
	playerID, err := currentPlayerID()
	if err != nil {
		return nil, err
	}
	var tickets int
	var claimed bool
	err = db.QueryRow(ctx, `WITH old AS (SELECT starter_pet_ticket FROM wallet WHERE p_id=$1 AND EXISTS(SELECT 1 FROM game_session WHERE p_id=$1 AND state='DONE') FOR UPDATE), updated AS (UPDATE wallet SET pet_ticket=pet_ticket+CASE WHEN (SELECT starter_pet_ticket FROM old) THEN 0 ELSE 1 END,starter_pet_ticket=TRUE WHERE p_id=$1 AND EXISTS(SELECT 1 FROM old) RETURNING pet_ticket) SELECT updated.pet_ticket,NOT old.starter_pet_ticket FROM updated,old`, playerID).Scan(&tickets, &claimed)
	if err != nil {
		if errors.Is(err, sqldb.ErrNoRows) {
			return nil, invalidArgument("complete one game before claiming the pet ticket")
		}
		return nil, err
	}
	return &PetTicketResponse{Claimed: claimed, Tickets: tickets}, nil
}

//encore:api auth method=POST path=/api/v1/pets/draw
func DrawPet(ctx context.Context, p *PetDrawRequest) (*PetDrawResponse, error) {
	playerID, err := currentPlayerID()
	if err != nil {
		return nil, err
	}
	opID := ""
	if p != nil {
		opID = strings.TrimSpace(p.OperationID)
	}
	if !validPetOperationID(opID) {
		return nil, invalidArgument("invalid pet operationId")
	}
	tx, err := db.Begin(ctx)
	if err != nil {
		return nil, err
	}
	defer tx.Rollback()
	var balance, tickets int
	if err = tx.QueryRow(ctx, `SELECT bal,pet_ticket FROM wallet WHERE p_id=$1 FOR UPDATE`, playerID).Scan(&balance, &tickets); err != nil {
		return nil, err
	}
	var code string
	var food int
	var fed time.Time
	var used bool
	err = tx.QueryRow(ctx, `SELECT i.item_cd,p.food,p.fed_ts,o.ticket FROM pet_op o JOIN item i ON i.i_id=o.pet_i_id JOIN pet p ON p.p_id=o.p_id AND p.i_id=o.pet_i_id WHERE o.p_id=$1 AND o.op_id=$2 AND o.kind='DRAW'`, playerID, opID).Scan(&code, &food, &fed, &used)
	if err == nil {
		return &PetDrawResponse{ItemCode: code, Food: food, FedAt: fed, UsedTicket: used, Tickets: tickets, Balance: balance, Created: false}, nil
	}
	if !errors.Is(err, sqldb.ErrNoRows) {
		return nil, err
	}
	var conflicting bool
	if err = tx.QueryRow(ctx, `SELECT EXISTS(SELECT 1 FROM pet_op WHERE p_id=$1 AND op_id=$2)`, playerID, opID).Scan(&conflicting); err != nil {
		return nil, err
	}
	if conflicting {
		return nil, invalidArgument("operationId was already used for another pet action")
	}
	var itemID int64
	var price int
	err = tx.QueryRow(ctx, `SELECT i.i_id,i.item_cd,i.price FROM item i WHERE i.type_cd='PET' AND i.active AND NOT EXISTS(SELECT 1 FROM pet p WHERE p.p_id=$1 AND p.i_id=i.i_id) ORDER BY random() LIMIT 1`, playerID).Scan(&itemID, &code, &price)
	if errors.Is(err, sqldb.ErrNoRows) {
		return nil, invalidArgument("all pets are already owned")
	}
	if err != nil {
		return nil, err
	}
	used = tickets > 0
	if used {
		tickets--
		_, err = tx.Exec(ctx, `UPDATE wallet SET pet_ticket=$2 WHERE p_id=$1`, playerID, tickets)
	} else {
		if price <= 0 || balance < price {
			return nil, invalidArgument("wallet balance is insufficient")
		}
		balance -= price
		_, err = tx.Exec(ctx, `UPDATE wallet SET bal=$2 WHERE p_id=$1`, playerID, balance)
		if err == nil {
			_, err = tx.Exec(ctx, `INSERT INTO coin_tx(p_id,amt,src_cd,op_id) VALUES($1,$2,'PET',$3)`, playerID, -price, opID)
		}
	}
	if err != nil {
		return nil, err
	}
	if err = tx.QueryRow(ctx, `INSERT INTO pet(p_id,i_id,food,fed_ts) VALUES($1,$2,$3,NOW()) RETURNING food,fed_ts`, playerID, itemID, petFullFood).Scan(&food, &fed); err != nil {
		return nil, err
	}
	if _, err = tx.Exec(ctx, `INSERT INTO pet_op(p_id,op_id,kind,pet_i_id,ticket) VALUES($1,$2,'DRAW',$3,$4)`, playerID, opID, itemID, used); err != nil {
		return nil, err
	}
	if err = tx.Commit(); err != nil {
		return nil, err
	}
	return &PetDrawResponse{ItemCode: code, Food: food, FedAt: fed, UsedTicket: used, Tickets: tickets, Balance: balance, Created: true}, nil
}

//encore:api auth method=POST path=/api/v1/pets/feed
func FeedPet(ctx context.Context, p *PetFeedRequest) (*PetFeedResponse, error) {
	playerID, err := currentPlayerID()
	if err != nil {
		return nil, err
	}
	if p == nil || !validPetOperationID(strings.TrimSpace(p.OperationID)) {
		return nil, invalidArgument("invalid pet operationId")
	}
	petCode := strings.ToUpper(strings.TrimSpace(p.PetCode))
	foodCode := strings.ToUpper(strings.TrimSpace(p.FoodCode))
	if petCode == "" || (foodCode != "F_APPLE" && foodCode != "F_BANANA" && foodCode != "F_PINE") {
		return nil, invalidArgument("invalid pet or food")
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
	var savedFood int
	var savedAt time.Time
	var petID int64
	if err = tx.QueryRow(ctx, `SELECT p.i_id,p.food,p.fed_ts FROM pet p JOIN item i ON i.i_id=p.i_id WHERE p.p_id=$1 AND i.item_cd=$2`, playerID, petCode).Scan(&petID, &savedFood, &savedAt); err != nil {
		return nil, invalidArgument("pet is not owned")
	}
	var result PetFeedResponse
	err = tx.QueryRow(ctx, `SELECT pi.item_cd,fi.item_cd,p.food,p.fed_ts,v.qty FROM pet_op o JOIN item pi ON pi.i_id=o.pet_i_id JOIN item fi ON fi.i_id=o.item_i_id JOIN pet p ON p.p_id=o.p_id AND p.i_id=o.pet_i_id JOIN inventory v ON v.p_id=o.p_id AND v.i_id=o.item_i_id WHERE o.p_id=$1 AND o.op_id=$2 AND o.kind='FEED'`, playerID, p.OperationID).Scan(&result.PetCode, &result.FoodCode, &result.Food, &result.FedAt, &result.FoodQuantity)
	if err == nil {
		if result.PetCode != petCode || result.FoodCode != foodCode {
			return nil, invalidArgument("operationId was already used for different feed data")
		}
		result.Created = false
		return &result, nil
	}
	if !errors.Is(err, sqldb.ErrNoRows) {
		return nil, err
	}
	var conflicting bool
	if err = tx.QueryRow(ctx, `SELECT EXISTS(SELECT 1 FROM pet_op WHERE p_id=$1 AND op_id=$2)`, playerID, p.OperationID).Scan(&conflicting); err != nil {
		return nil, err
	}
	if conflicting {
		return nil, invalidArgument("operationId was already used for another pet action")
	}
	elapsed := int(time.Since(savedAt).Seconds())
	if elapsed < 0 {
		elapsed = 0
	}
	remaining := savedFood - elapsed
	if remaining < 0 {
		remaining = 0
	}
	if remaining >= petFullFood-1 {
		return nil, invalidArgument("pet is already full")
	}
	remaining += petFeedFood
	if remaining > petFullFood {
		remaining = petFullFood
	}
	var foodID int64
	var quantity int
	if err = tx.QueryRow(ctx, `UPDATE inventory v SET qty=qty-1 FROM item i WHERE v.p_id=$1 AND v.i_id=i.i_id AND i.item_cd=$2 AND v.qty>0 RETURNING v.i_id,v.qty`, playerID, foodCode).Scan(&foodID, &quantity); err != nil {
		return nil, invalidArgument("food is not owned")
	}
	if err = tx.QueryRow(ctx, `UPDATE pet SET food=$3,fed_ts=NOW() WHERE p_id=$1 AND i_id=$2 RETURNING fed_ts`, playerID, petID, remaining).Scan(&savedAt); err != nil {
		return nil, err
	}
	if _, err = tx.Exec(ctx, `INSERT INTO pet_op(p_id,op_id,kind,pet_i_id,item_i_id) VALUES($1,$2,'FEED',$3,$4)`, playerID, p.OperationID, petID, foodID); err != nil {
		return nil, err
	}
	if err = tx.Commit(); err != nil {
		return nil, err
	}
	return &PetFeedResponse{PetCode: petCode, FoodCode: foodCode, Food: remaining, FedAt: savedAt, FoodQuantity: quantity, Created: true}, nil
}

func validPetOperationID(value string) bool {
	if len(value) != 9 || value[0] != 'P' {
		return false
	}
	for _, c := range value[1:] {
		if c < '0' || c > '9' {
			return false
		}
	}
	return true
}
