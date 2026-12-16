ALTER TABLE budgets
    ADD CONSTRAINT chk_budgets_amount_finite CHECK (amount <> 'NaN'::numeric);

CREATE FUNCTION budget_check_category_active() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    archived TIMESTAMPTZ;
BEGIN
    IF TG_OP = 'INSERT' OR NEW.category_id IS DISTINCT FROM OLD.category_id
        OR NEW.month IS DISTINCT FROM OLD.month THEN
        SELECT archived_at INTO archived
        FROM public.categories
        WHERE id = NEW.category_id AND user_id = NEW.user_id
        FOR SHARE;

        IF FOUND AND archived IS NOT NULL THEN
            RAISE EXCEPTION 'Budget category is archived'
                USING ERRCODE = 'check_violation', CONSTRAINT = 'trg_budgets_category_active';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;

CREATE TRIGGER trg_budgets_category_active
BEFORE INSERT OR UPDATE OF category_id, month ON budgets
FOR EACH ROW EXECUTE FUNCTION budget_check_category_active();
