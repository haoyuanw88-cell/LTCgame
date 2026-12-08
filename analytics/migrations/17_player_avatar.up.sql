ALTER TABLE player ADD COLUMN avatar text CHECK (avatar IN ('cat','rabbit','dog'));
