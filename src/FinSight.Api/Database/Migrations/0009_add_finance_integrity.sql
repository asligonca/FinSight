ALTER TABLE transactions
    ADD CONSTRAINT chk_transactions_amount_finite CHECK (amount <> 'NaN'::numeric);

ALTER TABLE transaction_imports
    ADD CONSTRAINT chk_transaction_imports_file_name_not_blank CHECK (btrim(file_name) <> ''),
    ADD CONSTRAINT uk_transaction_imports_id_user UNIQUE (id, user_id);

ALTER TABLE transactions
    DROP CONSTRAINT fk_transactions_import,
    ADD CONSTRAINT fk_transactions_import FOREIGN KEY (import_id, user_id)
        REFERENCES transaction_imports (id, user_id) ON DELETE CASCADE;

ALTER TABLE categories
    ADD CONSTRAINT chk_categories_name_trimmed CHECK (name = btrim(name));

DROP INDEX uk_categories_user_type_name;
CREATE UNIQUE INDEX uk_categories_user_type_name
    ON categories (user_id, type, lower(replace(name, 'İ', 'i')))
    WHERE archived_at IS NULL;

CREATE FUNCTION finance_check_category_active() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    archived TIMESTAMPTZ;
BEGIN
    IF TG_OP = 'INSERT' OR NEW.category_id IS DISTINCT FROM OLD.category_id THEN
        SELECT archived_at INTO archived
        FROM public.categories
        WHERE id = NEW.category_id AND user_id = NEW.user_id
        FOR SHARE;

        IF FOUND AND archived IS NOT NULL THEN
            RAISE EXCEPTION 'Category is archived'
                USING ERRCODE = 'check_violation', CONSTRAINT = 'trg_transactions_category_active';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;

CREATE TRIGGER trg_transactions_category_active
BEFORE INSERT OR UPDATE OF category_id ON transactions
FOR EACH ROW EXECUTE FUNCTION finance_check_category_active();

CREATE FUNCTION finance_check_origin_immutable() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.source IS DISTINCT FROM OLD.source
        OR NEW.import_id IS DISTINCT FROM OLD.import_id
        OR NEW.import_fingerprint IS DISTINCT FROM OLD.import_fingerprint THEN
        RAISE EXCEPTION 'Transaction origin cannot be changed'
            USING ERRCODE = 'check_violation', CONSTRAINT = 'trg_transactions_origin_immutable';
    END IF;
    RETURN NEW;
END;
$$;

CREATE TRIGGER trg_transactions_origin_immutable
BEFORE UPDATE ON transactions
FOR EACH ROW EXECUTE FUNCTION finance_check_origin_immutable();
