CREATE TABLE users (
  id          uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  email       text NOT NULL,
  password_hash text NOT NULL,
  is_adult    boolean NOT NULL CHECK (is_adult),
  created_at  timestamptz NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX users_email_uq ON users (lower(email));

CREATE TABLE sessions (
  token_hash  bytea PRIMARY KEY,
  user_id     uuid NOT NULL REFERENCES users ON DELETE CASCADE,
  expires_at  timestamptz NOT NULL
);

CREATE TABLE consents (
  id             uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  user_id        uuid NOT NULL REFERENCES users ON DELETE CASCADE,
  purpose        text NOT NULL CHECK (purpose IN ('trade_analysis','product_email')),
  notice_version text NOT NULL,
  granted_at     timestamptz NOT NULL DEFAULT now(),
  withdrawn_at   timestamptz
);

-- Broker client ID store nahi hota, sirf user ka diya label.
CREATE TABLE accounts (
  id       uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  user_id  uuid NOT NULL REFERENCES users ON DELETE CASCADE,
  broker   text NOT NULL DEFAULT 'zerodha' CHECK (broker = 'zerodha'),
  label    text NOT NULL,
  UNIQUE (id, user_id)
);

CREATE TABLE imports (
  id             uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  user_id        uuid NOT NULL,
  account_id     uuid NOT NULL,
  status         text NOT NULL CHECK (status IN ('previewed','committed','failed')),
  rows_total     int NOT NULL,
  rows_added     int NOT NULL DEFAULT 0,
  rows_duplicate int NOT NULL DEFAULT 0,
  rows_rejected  int NOT NULL DEFAULT 0,
  created_at     timestamptz NOT NULL DEFAULT now(),
  UNIQUE (id, user_id),
  FOREIGN KEY (account_id, user_id) REFERENCES accounts (id, user_id) ON DELETE CASCADE
);

CREATE TABLE fills (
  id          bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  user_id     uuid NOT NULL,
  account_id  uuid NOT NULL,
  import_id   uuid NOT NULL,
  symbol      text NOT NULL,
  isin        text,
  exchange    text NOT NULL,
  segment     text NOT NULL,
  expiry_date date,
  side        text NOT NULL CHECK (side IN ('buy','sell')),
  quantity    numeric(18,4) NOT NULL CHECK (quantity > 0),
  price       numeric(18,4) NOT NULL CHECK (price >= 0),
  trade_date  date NOT NULL,
  executed_at timestamptz NOT NULL,
  trade_id    text NOT NULL,
  order_id    text NOT NULL,
  is_auction  boolean NOT NULL DEFAULT false,
  FOREIGN KEY (account_id, user_id) REFERENCES accounts (id, user_id) ON DELETE CASCADE,
  FOREIGN KEY (import_id, user_id) REFERENCES imports (id, user_id) ON DELETE CASCADE,
  UNIQUE (account_id, exchange, segment, trade_date, symbol, trade_id, order_id, side)
);
CREATE INDEX fills_replay_idx ON fills (account_id, symbol, executed_at);

CREATE TABLE opening_positions (
  account_id uuid NOT NULL,
  user_id    uuid NOT NULL,
  exchange   text NOT NULL,
  segment    text NOT NULL,
  symbol     text NOT NULL,
  signed_qty numeric(18,4) NOT NULL CHECK (signed_qty <> 0),
  avg_price  numeric(18,4) NOT NULL CHECK (avg_price >= 0),
  as_of      date NOT NULL,
  PRIMARY KEY (account_id, exchange, segment, symbol),
  FOREIGN KEY (account_id, user_id) REFERENCES accounts (id, user_id) ON DELETE CASCADE
);

-- Derived: har import ya delete ke baad poora dobara banta hai.
CREATE TABLE analysis_runs (
  id             uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  user_id        uuid NOT NULL,
  account_id     uuid NOT NULL,
  engine_version text NOT NULL,
  params         jsonb NOT NULL,
  created_at     timestamptz NOT NULL DEFAULT now(),
  UNIQUE (id, user_id),
  FOREIGN KEY (account_id, user_id) REFERENCES accounts (id, user_id) ON DELETE CASCADE
);

CREATE TABLE episodes (
  run_id      uuid NOT NULL,
  user_id     uuid NOT NULL,
  episode_key text NOT NULL,          -- opening fill se bana stable hash
  symbol      text NOT NULL,
  bucket      text NOT NULL CHECK (bucket IN ('EQ','FUT','OPT_BUY','OPT_SELL')),
  direction   smallint NOT NULL CHECK (direction IN (1,-1)),
  opened_at   timestamptz NOT NULL,
  closed_at   timestamptz,
  open_value  numeric(20,4) NOT NULL,
  entry_qty   numeric(20,4) NOT NULL,
  avg_price   numeric(20,4) NOT NULL,
  gross_pnl   numeric(20,4),
  carried     boolean NOT NULL DEFAULT false,
  status      text NOT NULL CHECK (status IN ('open','closed','unmatched','expired_unpriced')),
  PRIMARY KEY (run_id, episode_key),
  FOREIGN KEY (run_id, user_id) REFERENCES analysis_runs (id, user_id) ON DELETE CASCADE
);

-- symbol column jaan-boojhkar nahi hai (rule C4).
CREATE TABLE findings (
  run_id       uuid NOT NULL,
  user_id      uuid NOT NULL,
  detector     text NOT NULL,
  scope        text NOT NULL DEFAULT 'all',
  verdict      text NOT NULL CHECK (verdict IN ('pattern','no_pattern','not_enough_data')),
  metrics      jsonb NOT NULL,
  episode_keys text[] NOT NULL DEFAULT '{}',
  PRIMARY KEY (run_id, detector, scope),
  FOREIGN KEY (run_id, user_id) REFERENCES analysis_runs (id, user_id) ON DELETE CASCADE
);

-- run se juda nahi, taaki re-analysis me notes na khoyein.
CREATE TABLE annotations (
  account_id  uuid NOT NULL,
  user_id     uuid NOT NULL,
  episode_key text NOT NULL,
  tags        text[] NOT NULL DEFAULT '{}',
  note        text CHECK (length(note) <= 4000),
  excluded    boolean NOT NULL DEFAULT false,
  final_price numeric(18,4) CHECK (final_price >= 0),   -- expired option ki user-bhari value
  PRIMARY KEY (account_id, episode_key),
  FOREIGN KEY (account_id, user_id) REFERENCES accounts (id, user_id) ON DELETE CASCADE
);

DO $$
DECLARE t text;
BEGIN
  FOREACH t IN ARRAY ARRAY['consents','accounts','imports','fills','opening_positions',
                           'analysis_runs','episodes','findings','annotations'] LOOP
    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
    EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
    EXECUTE format($p$CREATE POLICY own_rows ON %I USING
      (user_id = nullif(current_setting('app.user_id', true), '')::uuid)$p$, t);
  END LOOP;
END $$;
