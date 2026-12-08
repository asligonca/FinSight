CREATE TABLE user_identities (
    id                BIGINT GENERATED ALWAYS AS IDENTITY,
    user_id           BIGINT        NOT NULL,
    provider          VARCHAR(20)   NOT NULL,
    provider_user_id  VARCHAR(255),
    password_hash     VARCHAR(255),
    last_login_at     TIMESTAMPTZ,
    created_at        TIMESTAMPTZ   NOT NULL DEFAULT now(),

    CONSTRAINT pk_user_identities PRIMARY KEY (id),
    CONSTRAINT fk_user_identities_user
        FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE,
    CONSTRAINT uk_user_identities_provider_puid UNIQUE (provider, provider_user_id),
    CONSTRAINT uk_user_identities_user_provider UNIQUE (user_id, provider),
    CONSTRAINT chk_user_identities_provider
        CHECK (provider IN ('LOCAL', 'GOOGLE', 'APPLE')),
    CONSTRAINT chk_user_identities_local_password
        CHECK (provider <> 'LOCAL' OR password_hash IS NOT NULL),
    CONSTRAINT chk_user_identities_external_puid
        CHECK (provider = 'LOCAL' OR provider_user_id IS NOT NULL)
);