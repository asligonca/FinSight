ALTER TABLE users
    ADD COLUMN pending_email VARCHAR(255);

ALTER TABLE users
    ADD CONSTRAINT chk_users_pending_email_differs
        CHECK (pending_email IS NULL OR pending_email <> email);
