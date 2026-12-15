-- MigrationRunner executes this entire script in one transaction.
-- PostgreSQL numeric NaN passes a simple amount > 0 check.
ALTER TABLE transactions ADD CONSTRAINT chk_transactions_amount_finite
    CHECK (amount <> 'NaN'::numeric);
ALTER TABLE categories ADD COLUMN has_been_used boolean NOT NULL DEFAULT false;

-- Do not silently reassign historical financial records.
DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM transactions t JOIN categories c ON c.id = t.category_id
        WHERE c.user_id IS NOT NULL AND c.user_id <> t.user_id
    ) THEN
        RAISE EXCEPTION 'Resolve transaction/category ownership conflicts before migration 0008'
            USING ERRCODE = '23514';
    END IF;
END;
$$;

UPDATE categories c SET has_been_used = true
WHERE EXISTS (SELECT 1 FROM transactions t WHERE t.category_id = c.id);

CREATE FUNCTION normalize_financial_category() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    -- The AFTER trigger sees the transaction that caused first use.
    IF TG_OP = 'INSERT' THEN
        IF NEW.has_been_used OR EXISTS (SELECT 1 FROM public.transactions WHERE category_id = NEW.id) THEN
            RAISE EXCEPTION 'Cannot supply category usage or replace a referenced category'
                USING ERRCODE = '23514';
        END IF;
    ELSIF NEW.has_been_used AND NOT OLD.has_been_used THEN
        IF NOT EXISTS (SELECT 1 FROM public.transactions WHERE category_id = NEW.id) THEN
            RAISE EXCEPTION 'Cannot mark an unused category as used' USING ERRCODE = '23514';
        END IF;
    ELSIF OLD.has_been_used AND (
        NOT NEW.has_been_used OR NEW.user_id IS DISTINCT FROM OLD.user_id
        OR NEW.category_type IS DISTINCT FROM OLD.category_type
    ) THEN
        RAISE EXCEPTION 'Cannot change the owner or type of a used category'
            USING ERRCODE = '23514';
    END IF;
    IF TG_OP = 'INSERT' OR NEW.name IS DISTINCT FROM OLD.name THEN
        NEW.name := regexp_replace(NEW.name, '^[[:space:]]+|[[:space:]]+$', '', 'g');
    END IF;
    RETURN NEW;
END;
$$;

CREATE TRIGGER normalize_category
BEFORE INSERT OR UPDATE ON categories
FOR EACH ROW EXECUTE FUNCTION normalize_financial_category();

-- Existing unique indexes and the nonblank check reject ambiguous legacy data.
UPDATE categories SET name = regexp_replace(name, '^[[:space:]]+|[[:space:]]+$', '', 'g')
WHERE name ~ '^[[:space:]]|[[:space:]]$';

CREATE FUNCTION check_transaction_category() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'UPDATE' AND NEW.category_id = OLD.category_id
                        AND NEW.user_id = OLD.user_id THEN
        RETURN NULL;
    END IF;

    -- First use takes a write lock. Later users can share a read lock
    -- until commit, preventing concurrent deactivation during validation.
    UPDATE public.categories SET has_been_used = true
    WHERE id = NEW.category_id AND NOT has_been_used AND is_active
      AND (user_id IS NULL OR user_id = NEW.user_id);
    IF FOUND THEN
        RETURN NULL;
    END IF;

    PERFORM 1 FROM public.categories
    WHERE id = NEW.category_id AND has_been_used AND is_active
      AND (user_id IS NULL OR user_id = NEW.user_id)
    FOR SHARE;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Category unavailable for this transaction'
            USING ERRCODE = '23514';
    END IF;
    RETURN NULL;
END;
$$;

CREATE TRIGGER validate_transaction_category
AFTER INSERT OR UPDATE OF user_id, category_id ON transactions
FOR EACH ROW EXECUTE FUNCTION check_transaction_category();

CREATE FUNCTION touch_transaction_updated_at() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    NEW.updated_at := statement_timestamp();
    RETURN NEW;
END;
$$;

CREATE TRIGGER set_transaction_updated_at
BEFORE UPDATE ON transactions
FOR EACH ROW EXECUTE FUNCTION touch_transaction_updated_at();
