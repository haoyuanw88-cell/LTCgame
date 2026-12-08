CREATE TABLE player_friendship (
  sender char(7) NOT NULL REFERENCES player(p_id) ON DELETE CASCADE,
  recipient char(7) NOT NULL REFERENCES player(p_id) ON DELETE CASCADE,
  accepted boolean NOT NULL DEFAULT false,
  CHECK (sender <> recipient)
);
CREATE UNIQUE INDEX friendship_pair ON player_friendship (least(sender,recipient), greatest(sender,recipient));
