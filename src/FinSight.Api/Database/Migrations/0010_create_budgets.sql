CREATE TABLE budgets (
    id             BIGINT GENERATED ALWAYS AS IDENTITY,
    user_id        BIGINT          NOT NULL,
    category_id    BIGINT          NOT NULL,
    category_type  VARCHAR(10)     NOT NULL DEFAULT 'EXPENSE',
    month          DATE            NOT NULL,
    amount         NUMERIC(14, 2)  NOT NULL,
    created_at     TIMESTAMPTZ     NOT NULL DEFAULT now(),
    updated_at     TIMESTAMPTZ     NOT NULL DEFAULT now(),

    CONSTRAINT pk_budgets PRIMARY KEY (id),
    CONSTRAINT fk_budgets_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT fk_budgets_category
        FOREIGN KEY (category_id, user_id, category_type) REFERENCES categories (id, user_id, type) ON DELETE CASCADE,
    CONSTRAINT uk_budgets_user_month_category UNIQUE (user_id, month, category_id),
    CONSTRAINT chk_budgets_category_type
        CHECK (category_type = 'EXPENSE'),
    CONSTRAINT chk_budgets_month_first_day
        CHECK (EXTRACT(DAY FROM month) = 1),
    CONSTRAINT chk_budgets_amount_positive
        CHECK (amount > 0)
);

CREATE INDEX idx_budgets_category_id ON budgets (category_id);
