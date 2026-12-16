CREATE TABLE transaction_imports (
    id          BIGINT GENERATED ALWAYS AS IDENTITY,
    user_id     BIGINT        NOT NULL,
    file_name   VARCHAR(255)  NOT NULL,
    row_count   INTEGER       NOT NULL,
    created_at  TIMESTAMPTZ   NOT NULL DEFAULT now(),
    updated_at  TIMESTAMPTZ   NOT NULL DEFAULT now(),

    CONSTRAINT pk_transaction_imports PRIMARY KEY (id),
    CONSTRAINT fk_transaction_imports_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT chk_transaction_imports_row_count
        CHECK (row_count > 0)
);

CREATE INDEX idx_transaction_imports_user_id ON transaction_imports (user_id);

ALTER TABLE transactions
    ADD COLUMN source              VARCHAR(10)  NOT NULL DEFAULT 'MANUAL',
    ADD COLUMN import_id           BIGINT,
    ADD COLUMN import_fingerprint  VARCHAR(64);

ALTER TABLE transactions
    ADD CONSTRAINT fk_transactions_import
        FOREIGN KEY (import_id) REFERENCES transaction_imports (id) ON DELETE CASCADE,
    ADD CONSTRAINT chk_transactions_source
        CHECK (source IN ('MANUAL', 'IMPORT')),
    ADD CONSTRAINT chk_transactions_import_origin
        CHECK ((source = 'MANUAL' AND import_id IS NULL AND import_fingerprint IS NULL)
            OR (source = 'IMPORT' AND import_id IS NOT NULL AND import_fingerprint IS NOT NULL));

CREATE UNIQUE INDEX uk_transactions_user_import_fingerprint
    ON transactions (user_id, import_fingerprint)
    WHERE import_fingerprint IS NOT NULL;

CREATE INDEX idx_transactions_import_id ON transactions (import_id);
