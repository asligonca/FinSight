CREATE TABLE email_verification_tokens (
    id           BIGINT GENERATED ALWAYS AS IDENTITY,
    user_id      BIGINT        NOT NULL,
    email        VARCHAR(255)  NOT NULL,
    token_hash   VARCHAR(64)   NOT NULL,
    expires_at   TIMESTAMPTZ   NOT NULL,
    used_at      TIMESTAMPTZ,
    created_at   TIMESTAMPTZ   NOT NULL DEFAULT now(),

    CONSTRAINT pk_email_verification_tokens PRIMARY KEY (id),
    CONSTRAINT fk_email_verification_tokens_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT uk_email_verification_tokens_token_hash UNIQUE (token_hash),
    CONSTRAINT chk_email_verification_tokens_expires
        CHECK (expires_at > created_at)
);

CREATE UNIQUE INDEX uk_email_verification_tokens_user_active
    ON email_verification_tokens (user_id)
    WHERE used_at IS NULL;