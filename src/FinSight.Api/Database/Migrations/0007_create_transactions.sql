CREATE TABLE transactions (
    id           BIGINT GENERATED ALWAYS AS IDENTITY,
    user_id      BIGINT          NOT NULL,
    category_id  BIGINT          NOT NULL,
    type         VARCHAR(10)     NOT NULL,
    amount       NUMERIC(14, 2)  NOT NULL,
    occurred_on  DATE            NOT NULL,
    description  VARCHAR(200),
    created_at   TIMESTAMPTZ     NOT NULL DEFAULT now(),
    updated_at   TIMESTAMPTZ     NOT NULL DEFAULT now(),

    CONSTRAINT pk_transactions PRIMARY KEY (id),
    CONSTRAINT fk_transactions_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT fk_transactions_category
        FOREIGN KEY (category_id, user_id, type) REFERENCES categories (id, user_id, type) ON DELETE NO ACTION,
    CONSTRAINT chk_transactions_type
        CHECK (type IN ('INCOME', 'EXPENSE')),
    CONSTRAINT chk_transactions_amount_positive
        CHECK (amount > 0)
);

CREATE INDEX idx_transactions_user_occurred_on ON transactions (user_id, occurred_on DESC, id DESC);
CREATE INDEX idx_transactions_user_category ON transactions (user_id, category_id);
