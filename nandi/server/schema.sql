-- Har start par chalta hai, isliye sab kuch IF NOT EXISTS.
CREATE TABLE IF NOT EXISTS media (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  owner_id bigint,
  mime text NOT NULL,
  name text NOT NULL DEFAULT '',
  size int NOT NULL,
  data bytea NOT NULL,
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE IF NOT EXISTS users (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  username text NOT NULL UNIQUE,
  name text NOT NULL,
  about text NOT NULL DEFAULT 'Namaste! Main Nandi par hoon.',
  avatar uuid REFERENCES media ON DELETE SET NULL,
  password_hash text NOT NULL,
  last_seen timestamptz NOT NULL DEFAULT now(),
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE IF NOT EXISTS sessions (
  token_hash bytea PRIMARY KEY,
  user_id bigint NOT NULL REFERENCES users ON DELETE CASCADE,
  expires_at timestamptz NOT NULL
);
CREATE TABLE IF NOT EXISTS chats (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  kind text NOT NULL CHECK (kind IN ('direct','group')),
  title text NOT NULL DEFAULT '',
  avatar uuid REFERENCES media ON DELETE SET NULL,
  direct_key text UNIQUE,              -- "chhoti_id:badi_id", do logon ki ek hi chat
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE IF NOT EXISTS members (
  chat_id bigint NOT NULL REFERENCES chats ON DELETE CASCADE,
  user_id bigint NOT NULL REFERENCES users ON DELETE CASCADE,
  is_admin boolean NOT NULL DEFAULT false,
  since_id bigint NOT NULL DEFAULT 0,  -- isse purane message is member ko nahi dikhte
  delivered_id bigint NOT NULL DEFAULT 0,
  read_id bigint NOT NULL DEFAULT 0,
  joined_at timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (chat_id, user_id)
);
CREATE INDEX IF NOT EXISTS members_user ON members (user_id);
CREATE TABLE IF NOT EXISTS messages (
  id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  chat_id bigint NOT NULL REFERENCES chats ON DELETE CASCADE,
  sender_id bigint REFERENCES users ON DELETE SET NULL,
  kind text NOT NULL CHECK (kind IN ('text','image','audio','file','system')),
  body text NOT NULL DEFAULT '',
  media_id uuid UNIQUE REFERENCES media ON DELETE SET NULL,
  meta jsonb NOT NULL DEFAULT '{}',
  reply_to bigint REFERENCES messages ON DELETE SET NULL,
  forwarded boolean NOT NULL DEFAULT false,
  client_id uuid,                      -- retry par message dobara na bane
  created_at timestamptz NOT NULL DEFAULT now(),
  deleted_at timestamptz,
  UNIQUE (sender_id, client_id)
);
CREATE INDEX IF NOT EXISTS messages_chat ON messages (chat_id, id);
CREATE INDEX IF NOT EXISTS messages_reply ON messages (reply_to);
CREATE TABLE IF NOT EXISTS reactions (
  message_id bigint NOT NULL REFERENCES messages ON DELETE CASCADE,
  user_id bigint NOT NULL REFERENCES users ON DELETE CASCADE,
  emoji text NOT NULL,
  PRIMARY KEY (message_id, user_id)
);
CREATE TABLE IF NOT EXISTS blocks (
  user_id bigint NOT NULL REFERENCES users ON DELETE CASCADE,
  blocked_id bigint NOT NULL REFERENCES users ON DELETE CASCADE,
  PRIMARY KEY (user_id, blocked_id)
);
CREATE TABLE IF NOT EXISTS settings (key text PRIMARY KEY, value text NOT NULL);
-- Notification session se juda hai: logout ya account delete hote hi us phone par band.
CREATE TABLE IF NOT EXISTS push_subs (
  endpoint text PRIMARY KEY,
  token_hash bytea NOT NULL REFERENCES sessions ON DELETE CASCADE,
  user_id bigint NOT NULL REFERENCES users ON DELETE CASCADE,
  p256dh text NOT NULL,
  auth text NOT NULL
);
CREATE INDEX IF NOT EXISTS push_subs_user ON push_subs (user_id);
CREATE INDEX IF NOT EXISTS push_subs_token ON push_subs (token_hash);
