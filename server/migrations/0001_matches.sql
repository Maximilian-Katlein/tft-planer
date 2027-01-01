CREATE TABLE matches (
  seq INTEGER PRIMARY KEY AUTOINCREMENT,
  match_id TEXT NOT NULL UNIQUE,
  install TEXT NOT NULL,
  received TEXT NOT NULL,
  app TEXT,
  coach TEXT,
  placement INTEGER,
  size INTEGER NOT NULL,
  data BLOB NOT NULL
);

CREATE INDEX matches_install ON matches (install);

CREATE INDEX matches_received ON matches (received);

CREATE TABLE totals (
  id INTEGER PRIMARY KEY CHECK (id = 1),
  row_count INTEGER NOT NULL,
  byte_count INTEGER NOT NULL
);

INSERT INTO totals (id, row_count, byte_count) VALUES (1, 0, 0);

CREATE TRIGGER matches_added AFTER INSERT ON matches
BEGIN
  UPDATE totals SET row_count = row_count + 1, byte_count = byte_count + NEW.size WHERE id = 1;
END;

CREATE TRIGGER matches_removed AFTER DELETE ON matches
BEGIN
  UPDATE totals SET row_count = row_count - 1, byte_count = byte_count - OLD.size WHERE id = 1;
END;
