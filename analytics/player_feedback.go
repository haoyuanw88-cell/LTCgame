package analytics

import (
	"context"
	"encoding/json"
	"errors"
	"io"
	"net/http"
	"strings"
	"time"
	"unicode/utf8"

	"encore.dev/types/uuid"
)

const feedbackMessageLimit = 1000
const feedbackPageSize = 25

type feedbackSubmission struct {
	RequestID string `json:"requestId"`
	Message   string `json:"message"`
}

// SubmitPlayerFeedback accepts anonymous reports, including reports about login.
//
//encore:api public raw method=POST path=/api/v1/feedback
func SubmitPlayerFeedback(w http.ResponseWriter, req *http.Request) {
	submitPlayerFeedback(w, req)
}

func submitPlayerFeedback(w http.ResponseWriter, req *http.Request) {
	submission, err := readFeedback(http.MaxBytesReader(w, req.Body, 8192))
	if err != nil {
		var tooLarge *http.MaxBytesError
		if errors.As(err, &tooLarge) {
			http.Error(w, "feedback request is too large", http.StatusRequestEntityTooLarge)
		} else {
			http.Error(w, "invalid feedback request", http.StatusBadRequest)
		}
		return
	}

	_, err = db.Exec(req.Context(), `
		INSERT INTO player_feedback (request_id, message) VALUES ($1::uuid, $2)
		ON CONFLICT (request_id) DO NOTHING
	`, submission.RequestID, submission.Message)
	if err != nil {
		http.Error(w, "feedback is temporarily unavailable", http.StatusServiceUnavailable)
		return
	}
	w.WriteHeader(http.StatusNoContent)
}

func readFeedback(body io.Reader) (feedbackSubmission, error) {
	var submission feedbackSubmission
	decoder := json.NewDecoder(body)
	if err := decoder.Decode(&submission); err != nil {
		return submission, err
	}
	if err := decoder.Decode(new(any)); err != io.EOF {
		if err != nil {
			return submission, err
		}
		return submission, invalidArgument("expected one feedback submission")
	}
	id, err := uuid.FromString(submission.RequestID)
	if err != nil || id == uuid.Nil {
		return submission, invalidArgument("invalid feedback request ID")
	}
	submission.RequestID = id.String()
	submission.Message = strings.TrimSpace(submission.Message)
	if submission.Message == "" || strings.ContainsRune(submission.Message, 0) ||
		utf8.RuneCountInString(submission.Message) > feedbackMessageLimit {
		return submission, invalidArgument("feedback must contain 1 to 1000 characters")
	}
	return submission, nil
}

type PlayerFeedbackListParams struct {
	Cookie string `header:"Cookie"`
	Before int64  `query:"before"`
}

type PlayerFeedbackItem struct {
	ID          int64     `json:"id"`
	Message     string    `json:"message"`
	SubmittedAt time.Time `json:"submittedAt"`
}

type PlayerFeedbackList struct {
	Items      []PlayerFeedbackItem `json:"items"`
	NextBefore int64                `json:"nextBefore"`
}

// ListPlayerFeedback returns global, anonymous feedback to admin and operator accounts.
//
//encore:api public method=GET path=/api/v1/admin/feedback
func ListPlayerFeedback(ctx context.Context, p *PlayerFeedbackListParams) (*PlayerFeedbackList, error) {
	if p == nil {
		return nil, unauthenticated("admin login required")
	}
	permissions, err := requireAdminPermissions(ctx, p.Cookie)
	if err != nil {
		return nil, err
	}
	if !permissions.ManageUsers {
		return nil, denied("只有系統管理員或營運管理員可查看玩家意見")
	}
	if p.Before < 0 {
		return nil, invalidArgument("invalid feedback cursor")
	}

	rows, err := db.Query(ctx, `
		SELECT id, message, submitted_at FROM player_feedback
		WHERE $1::bigint = 0 OR id < $1 ORDER BY id DESC LIMIT $2
	`, p.Before, feedbackPageSize+1)
	if err != nil {
		return nil, err
	}
	defer rows.Close()

	result := &PlayerFeedbackList{Items: make([]PlayerFeedbackItem, 0, feedbackPageSize+1)}
	for rows.Next() {
		var item PlayerFeedbackItem
		if err := rows.Scan(&item.ID, &item.Message, &item.SubmittedAt); err != nil {
			return nil, err
		}
		result.Items = append(result.Items, item)
	}
	if err := rows.Err(); err != nil {
		return nil, err
	}
	if len(result.Items) > feedbackPageSize {
		result.Items = result.Items[:feedbackPageSize]
		result.NextBefore = result.Items[feedbackPageSize-1].ID
	}
	return result, nil
}
