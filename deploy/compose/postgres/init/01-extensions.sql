-- Runs once, when the development data volume is empty.
-- pgvector is built into the image; pgcrypto is part of PostgreSQL contrib.
CREATE EXTENSION IF NOT EXISTS pgcrypto;
CREATE EXTENSION IF NOT EXISTS vector;
