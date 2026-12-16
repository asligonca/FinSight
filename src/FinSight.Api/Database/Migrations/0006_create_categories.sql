CREATE TABLE categories (
    id           BIGINT GENERATED ALWAYS AS IDENTITY,
    user_id      BIGINT        NOT NULL,
    name         VARCHAR(50)   NOT NULL,
    type         VARCHAR(10)   NOT NULL,
    color        VARCHAR(7)    NOT NULL,
    icon         VARCHAR(30)   NOT NULL,
    archived_at  TIMESTAMPTZ,
    created_at   TIMESTAMPTZ   NOT NULL DEFAULT now(),
    updated_at   TIMESTAMPTZ   NOT NULL DEFAULT now(),

    CONSTRAINT pk_categories PRIMARY KEY (id),
    CONSTRAINT fk_categories_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT uk_categories_id_user_type UNIQUE (id, user_id, type),
    CONSTRAINT chk_categories_type
        CHECK (type IN ('INCOME', 'EXPENSE')),
    CONSTRAINT chk_categories_color
        CHECK (color ~ '^#[0-9A-F]{6}$'),
    CONSTRAINT chk_categories_name_not_blank
        CHECK (btrim(name) <> '')
);

CREATE UNIQUE INDEX uk_categories_user_type_name ON categories (user_id, type, lower(name)) WHERE archived_at IS NULL;
