CREATE TABLE refresh_tokens (
    id                 BIGINT GENERATED ALWAYS AS IDENTITY,
    user_id            BIGINT        NOT NULL,
    family_id          UUID          NOT NULL,
    token_hash         VARCHAR(64)   NOT NULL,
    expires_at         TIMESTAMPTZ   NOT NULL,
    family_expires_at  TIMESTAMPTZ   NOT NULL,
    used_at            TIMESTAMPTZ,
    revoked_at         TIMESTAMPTZ,
    created_at         TIMESTAMPTZ   NOT NULL DEFAULT now(),

    CONSTRAINT pk_refresh_tokens PRIMARY KEY (id),
    CONSTRAINT fk_refresh_tokens_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT uk_refresh_tokens_token_hash UNIQUE (token_hash),
    CONSTRAINT chk_refresh_tokens_expires
        CHECK (expires_at <= family_expires_at)
);

CREATE INDEX idx_refresh_tokens_user_id ON refresh_tokens (user_id);
CREATE INDEX idx_refresh_tokens_family_id ON refresh_tokens (family_id);
