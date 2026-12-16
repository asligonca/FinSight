CREATE TABLE cards (
    id                  BIGINT GENERATED ALWAYS AS IDENTITY,
    user_id             BIGINT          NOT NULL,
    type                VARCHAR(10)     NOT NULL,
    name                VARCHAR(50)     NOT NULL,
    bank_name           VARCHAR(50)     NOT NULL,
    last_four           VARCHAR(4),
    color               VARCHAR(7)      NOT NULL,
    balance             NUMERIC(14, 2),
    credit_limit        NUMERIC(14, 2),
    available_limit     NUMERIC(14, 2),
    amounts_updated_at  TIMESTAMPTZ     NOT NULL DEFAULT now(),
    created_at          TIMESTAMPTZ     NOT NULL DEFAULT now(),
    updated_at          TIMESTAMPTZ     NOT NULL DEFAULT now(),

    CONSTRAINT pk_cards PRIMARY KEY (id),
    CONSTRAINT fk_cards_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT uk_cards_id_user UNIQUE (id, user_id),
    CONSTRAINT chk_cards_type
        CHECK (type IN ('DEBIT', 'CREDIT')),
    CONSTRAINT chk_cards_name_trimmed
        CHECK (btrim(name) <> '' AND name = btrim(name)),
    CONSTRAINT chk_cards_bank_name_trimmed
        CHECK (btrim(bank_name) <> '' AND bank_name = btrim(bank_name)),
    CONSTRAINT chk_cards_last_four
        CHECK (last_four ~ '^[0-9]{4}$'),
    CONSTRAINT chk_cards_color
        CHECK (color ~ '^#[0-9A-F]{6}$'),
    CONSTRAINT chk_cards_balance_finite
        CHECK (balance <> 'NaN'::numeric),
    CONSTRAINT chk_cards_credit_limit_finite
        CHECK (credit_limit <> 'NaN'::numeric),
    CONSTRAINT chk_cards_available_limit_finite
        CHECK (available_limit <> 'NaN'::numeric),
    CONSTRAINT chk_cards_type_amounts
        CHECK ((type = 'DEBIT' AND balance IS NOT NULL AND credit_limit IS NULL AND available_limit IS NULL)
            OR (type = 'CREDIT' AND balance IS NULL AND credit_limit IS NOT NULL AND available_limit IS NOT NULL)),
    CONSTRAINT chk_cards_balance_non_negative
        CHECK (balance >= 0),
    CONSTRAINT chk_cards_credit_limit_positive
        CHECK (credit_limit > 0),
    CONSTRAINT chk_cards_available_limit_range
        CHECK (available_limit >= 0 AND available_limit <= credit_limit)
);

CREATE UNIQUE INDEX uk_cards_user_name
    ON cards (user_id, lower(replace(name, 'İ', 'i')));

ALTER TABLE transactions
    ADD COLUMN card_id BIGINT;

ALTER TABLE transactions
    ADD CONSTRAINT fk_transactions_card
        FOREIGN KEY (card_id, user_id) REFERENCES cards (id, user_id)
        ON DELETE SET NULL (card_id);

CREATE INDEX idx_transactions_user_card_occurred_on
    ON transactions (user_id, card_id, occurred_on DESC, id DESC)
    WHERE card_id IS NOT NULL;
