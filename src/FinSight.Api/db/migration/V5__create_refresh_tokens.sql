-- Refresh token: ham değer cookie'de, DB'de sadece SHA-256 hash'i (email doğrulama token'ı gibi).
-- family_id: bir girişten türeyen tüm rotation zincirini bağlar. Eski token tekrar gelirse aile topluca iptal edilir.
-- expires_at: bu token'ın (kayan) süresi. family_expires_at: ilk girişten itibaren mutlak üst sınır.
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
