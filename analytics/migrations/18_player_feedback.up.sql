CREATE TABLE player_feedback (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    request_id uuid NOT NULL UNIQUE,
    message text NOT NULL CHECK (char_length(message) BETWEEN 1 AND 1000),
    submitted_at timestamptz NOT NULL DEFAULT now()
);
