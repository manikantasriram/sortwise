CREATE TABLE IF NOT EXISTS licenses (
  key TEXT PRIMARY KEY,
  email TEXT NOT NULL DEFAULT '',
  status TEXT NOT NULL DEFAULT 'active',      -- 'active' | 'revoked' (set revoked on refund)
  tier TEXT NOT NULL DEFAULT 'pro',           -- 'basic' (sorting) | 'pro' (sorting + Pro tools)
  max_activations INTEGER NOT NULL DEFAULT 2,
  order_id TEXT NOT NULL DEFAULT '',
  created_at TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS licenses_order ON licenses(order_id);

CREATE TABLE IF NOT EXISTS activations (
  key TEXT NOT NULL REFERENCES licenses(key),
  machine_id TEXT NOT NULL,
  machine_name TEXT NOT NULL DEFAULT '',
  activated_at TEXT NOT NULL,
  last_seen TEXT NOT NULL,
  PRIMARY KEY (key, machine_id)
);
