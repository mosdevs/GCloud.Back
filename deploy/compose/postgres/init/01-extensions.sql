-- Runs once, when the development data volume is empty.
-- pgvector is built into the image; pgcrypto is part of PostgreSQL contrib.
-- Login roles are created by 02-roles.sh in this directory (and again by postgres-bootstrap).
CREATE EXTENSION IF NOT EXISTS pgcrypto;
CREATE EXTENSION IF NOT EXISTS vector;
