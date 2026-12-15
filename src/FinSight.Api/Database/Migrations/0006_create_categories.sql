CREATE TABLE categories (
    id            BIGINT GENERATED ALWAYS AS IDENTITY,
    user_id       BIGINT,
    category_type VARCHAR(10)  NOT NULL,
    name          VARCHAR(80)  NOT NULL,
    is_active     BOOLEAN      NOT NULL DEFAULT TRUE,
    created_at    TIMESTAMPTZ NOT NULL DEFAULT now(),

    CONSTRAINT pk_categories PRIMARY KEY (id),
    CONSTRAINT fk_categories_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT chk_categories_type
        CHECK (category_type IN ('INCOME', 'EXPENSE')),
    CONSTRAINT chk_categories_name_not_blank
        CHECK (btrim(name) <> '')
);

CREATE UNIQUE INDEX uk_categories_system_name_type
    ON categories (category_type, lower(name))
    WHERE user_id IS NULL;

CREATE UNIQUE INDEX uk_categories_user_name_type
    ON categories (user_id, category_type, lower(name))
    WHERE user_id IS NOT NULL;
