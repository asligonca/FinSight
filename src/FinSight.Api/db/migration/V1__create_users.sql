CREATE TABLE users (
    id              BIGINT GENERATED ALWAYS AS IDENTITY,
    first_name      VARCHAR(100)  NOT NULL,
    last_name       VARCHAR(100),
    email           VARCHAR(255)  NOT NULL,
    phone           VARCHAR(20),
    birthday        DATE,
    email_verified  BOOLEAN       NOT NULL DEFAULT FALSE,
    deleted_at      TIMESTAMPTZ,
    created_at      TIMESTAMPTZ   NOT NULL DEFAULT now(),
    updated_at      TIMESTAMPTZ   NOT NULL DEFAULT now(),

    CONSTRAINT pk_users PRIMARY KEY (id),
    CONSTRAINT uk_users_email UNIQUE (email),
    CONSTRAINT uk_users_phone UNIQUE (phone)
);