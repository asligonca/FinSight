-- Email değişikliği: yeni adres doğrulanana kadar pending_email'de bekler, email (giriş adresi) değişmez.
-- Yanlış yazılmış adres hesabı kilitlemez; doğrulama linkine tıklanınca email = pending_email olur.
ALTER TABLE users
    ADD COLUMN pending_email VARCHAR(255);

ALTER TABLE users
    ADD CONSTRAINT chk_users_pending_email_differs
        CHECK (pending_email IS NULL OR pending_email <> email);
