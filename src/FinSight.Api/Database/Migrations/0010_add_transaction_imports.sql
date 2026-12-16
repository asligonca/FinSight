CREATE TABLE transaction_imports (
    id          BIGINT GENERATED ALWAYS AS IDENTITY,
    user_id     BIGINT NOT NULL,
    file_name   VARCHAR(255) NOT NULL,
    row_count   INTEGER NOT NULL,
    created_at  TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at  TIMESTAMPTZ NOT NULL DEFAULT now(),

    CONSTRAINT pk_transaction_imports PRIMARY KEY (id),
    CONSTRAINT fk_transaction_imports_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT uk_transaction_imports_id_user UNIQUE (id, user_id),
    CONSTRAINT chk_transaction_imports_file_name CHECK (file_name ~ '[^[:space:]]'),
    CONSTRAINT chk_transaction_imports_row_count CHECK (row_count > 0)
);

CREATE INDEX idx_transaction_imports_user_created
    ON transaction_imports (user_id, created_at DESC, id DESC);

-- Reuse the generic timestamp assignment introduced by 0008.
CREATE TRIGGER set_transaction_import_updated_at
BEFORE UPDATE ON transaction_imports
FOR EACH ROW EXECUTE FUNCTION touch_transaction_updated_at();

ALTER TABLE transactions
    ADD COLUMN source VARCHAR(10) NOT NULL DEFAULT 'MANUAL',
    ADD COLUMN import_id BIGINT,
    ADD COLUMN import_fingerprint VARCHAR(64),
    ADD CONSTRAINT chk_transactions_source CHECK (source IN ('MANUAL', 'IMPORT')),
    ADD CONSTRAINT chk_transactions_import_origin CHECK (
        (source = 'MANUAL' AND import_id IS NULL AND import_fingerprint IS NULL)
        OR (source = 'IMPORT' AND import_id IS NOT NULL AND import_fingerprint IS NOT NULL)
    ),
    ADD CONSTRAINT chk_transactions_import_fingerprint
        CHECK (import_fingerprint IS NULL OR import_fingerprint COLLATE "C" ~ '^[0-9a-f]{64}$'),
    -- Keep imported rows until the team defines an explicit undo policy.
    ADD CONSTRAINT fk_transactions_import FOREIGN KEY (import_id, user_id)
        REFERENCES transaction_imports (id, user_id) ON DELETE NO ACTION;

CREATE UNIQUE INDEX uk_transactions_user_import_fingerprint
    ON transactions (user_id, import_fingerprint)
    WHERE import_fingerprint IS NOT NULL;

CREATE INDEX idx_transactions_import_id ON transactions (import_id, user_id)
    WHERE import_id IS NOT NULL;

CREATE FUNCTION protect_transaction_origin() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF (NEW.source, NEW.import_id, NEW.import_fingerprint)
        IS DISTINCT FROM (OLD.source, OLD.import_id, OLD.import_fingerprint) THEN
        RAISE EXCEPTION 'Transaction origin cannot be changed'
            USING ERRCODE = '23514', CONSTRAINT = 'immutable_transaction_origin';
    END IF;
    RETURN NEW;
END;
$$;

CREATE TRIGGER protect_transaction_origin
BEFORE UPDATE OF source, import_id, import_fingerprint ON transactions
FOR EACH ROW EXECUTE FUNCTION protect_transaction_origin();
