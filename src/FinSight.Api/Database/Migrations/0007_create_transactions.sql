CREATE TABLE transactions (
    id               BIGINT GENERATED ALWAYS AS IDENTITY,
    user_id          BIGINT         NOT NULL,
    category_id      BIGINT         NOT NULL,
    amount           NUMERIC(14, 2) NOT NULL,
    description      VARCHAR(500),
    transaction_date DATE           NOT NULL,
    created_at       TIMESTAMPTZ    NOT NULL DEFAULT now(),
    updated_at       TIMESTAMPTZ    NOT NULL DEFAULT now(),

    CONSTRAINT pk_transactions PRIMARY KEY (id),
    CONSTRAINT fk_transactions_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT fk_transactions_category
        FOREIGN KEY (category_id) REFERENCES categories (id)
        DEFERRABLE INITIALLY DEFERRED,
    CONSTRAINT chk_transactions_amount_positive
        CHECK (amount > 0)
);

CREATE INDEX idx_transactions_user_date
    ON transactions (user_id, transaction_date DESC);

CREATE INDEX idx_transactions_category_id
    ON transactions (category_id);
